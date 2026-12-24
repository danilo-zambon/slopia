using System.Security.Cryptography;
using System.Text;
using ApprovalStudio.Web.Models;
using Microsoft.Data.Sqlite;

namespace ApprovalStudio.Web.Security;

/// <summary>
/// Serviço privado de autenticação do ApprovalStudio.Web:
/// - Senhas protegidas com PBKDF2-SHA256 (100k iterações + salt aleatório por usuário);
/// - Sessões armazenadas apenas por hash SHA-256 no SQLite privado;
/// - Token CSRF por sessão exigido em todas as operações mutáveis.
/// </summary>
public sealed class StudioAuthService
{
    public const string SessionCookieName = "slopia_studio_session";
    public const string CsrfHeaderName = "X-Studio-Csrf";

    private const int Pbkdf2Iterations = 100_000;
    private readonly string _connectionString;
    private readonly TimeSpan _sessionLifetime = TimeSpan.FromHours(12);

    public StudioAuthService(string dbPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dbPath))!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();
    }

    public void EnsureBootstrapAdmin(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("Credenciais de administrador do Studio não podem ser vazias.");

        using var conn = OpenConnection();
        using var check = conn.CreateCommand();
        check.CommandText = "SELECT COUNT(1) FROM studio_users WHERE username = $u;";
        check.Parameters.AddWithValue("$u", username.Trim());
        var exists = Convert.ToInt64(check.ExecuteScalar()) > 0;
        if (exists)
            return;

        var (hash, salt) = HashPassword(password);
        using var insert = conn.CreateCommand();
        insert.CommandText = """
            INSERT INTO studio_users (username, password_hash, password_salt, role, created_at_utc)
            VALUES ($u, $h, $s, 'Admin', $now);
            """;
        insert.Parameters.AddWithValue("$u", username.Trim());
        insert.Parameters.AddWithValue("$h", hash);
        insert.Parameters.AddWithValue("$s", salt);
        insert.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        insert.ExecuteNonQuery();
    }

    public (bool Success, string? RawToken, StudioSessionInfo? Session) TryLogin(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            return (false, null, null);

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT user_id, username, password_hash, password_salt, role FROM studio_users WHERE username = $u;";
        cmd.Parameters.AddWithValue("$u", username.Trim());

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return (false, null, null);

        var userId = reader.GetInt64(0);
        var dbUsername = reader.GetString(1);
        var storedHash = reader.GetString(2);
        var storedSalt = reader.GetString(3);
        var role = reader.GetString(4);
        reader.Close();

        if (!VerifyPassword(password, storedHash, storedSalt))
            return (false, null, null);

        var rawToken = GenerateUrlSafeToken(32);
        var tokenHash = ComputeSha256Hex(rawToken);
        var csrfToken = GenerateUrlSafeToken(24);
        var expiresAt = DateTimeOffset.UtcNow.Add(_sessionLifetime);

        using var ins = conn.CreateCommand();
        ins.CommandText = """
            INSERT INTO studio_sessions (token_hash, user_id, csrf_token, expires_at_utc, created_at_utc)
            VALUES ($th, $uid, $csrf, $exp, $now);
            """;
        ins.Parameters.AddWithValue("$th", tokenHash);
        ins.Parameters.AddWithValue("$uid", userId);
        ins.Parameters.AddWithValue("$csrf", csrfToken);
        ins.Parameters.AddWithValue("$exp", expiresAt.ToString("O"));
        ins.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        ins.ExecuteNonQuery();

        return (true, rawToken, new StudioSessionInfo(userId, dbUsername, role, csrfToken, expiresAt));
    }

    public StudioSessionInfo? ValidateSessionToken(string? rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
            return null;

        var tokenHash = ComputeSha256Hex(rawToken);
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT s.user_id, u.username, u.role, s.csrf_token, s.expires_at_utc
            FROM studio_sessions s
            INNER JOIN studio_users u ON u.user_id = s.user_id
            WHERE s.token_hash = $th;
            """;
        cmd.Parameters.AddWithValue("$th", tokenHash);

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return null;

        var userId = reader.GetInt64(0);
        var username = reader.GetString(1);
        var role = reader.GetString(2);
        var csrf = reader.GetString(3);
        var exp = DateTimeOffset.Parse(reader.GetString(4));
        reader.Close();

        if (exp <= DateTimeOffset.UtcNow)
        {
            RevokeSessionToken(rawToken);
            return null;
        }

        return new StudioSessionInfo(userId, username, role, csrf, exp);
    }

    public void RevokeSessionToken(string? rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
            return;

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM studio_sessions WHERE token_hash = $th;";
        cmd.Parameters.AddWithValue("$th", ComputeSha256Hex(rawToken));
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private static (string HashBase64, string SaltBase64) HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            Pbkdf2Iterations,
            HashAlgorithmName.SHA256,
            32);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    private static bool VerifyPassword(string password, string storedHashBase64, string storedSaltBase64)
    {
        var salt = Convert.FromBase64String(storedSaltBase64);
        var expected = Convert.FromBase64String(storedHashBase64);
        var actual = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            Pbkdf2Iterations,
            HashAlgorithmName.SHA256,
            32);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    private static string GenerateUrlSafeToken(int byteCount) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(byteCount))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    private static string ComputeSha256Hex(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
