using System.Security.Cryptography;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using Slopia.Contracts;

namespace Slopia.Server;

public sealed record CharacterRecord(
    string CharacterId,
    string AccountId,
    string Name,
    int Level,
    long Xp,
    string PrimarySourceId,
    string SecondarySourceId,
    TileCoord Position,
    int Hp,
    int MaxHp);

/// <summary>
/// Persistência relacional limpa (Accounts 1:N Characters) com migração incremental não-destrutiva
/// (ZERO DROP TABLE) e canal Write-Behind assíncrono para nunca executar I/O de disco no tick de 20 Hz.
/// </summary>
public sealed class RelationalAccountStore : IAsyncDisposable
{
    private const int Pbkdf2Iterations = 210_000;
    private const int CurrentSchemaVersion = 1;

    private readonly string _connectionString;
    private readonly Channel<Func<CancellationToken, ValueTask>> _writeBehindQueue;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _writerTask;

    public RelationalAccountStore(string sqlitePath)
    {
        var full = Path.GetFullPath(sqlitePath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = full,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();

        InitializeSchema();

        _writeBehindQueue = Channel.CreateUnbounded<Func<CancellationToken, ValueTask>>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
        _writerTask = Task.Run(() => DrainWriteBehindAsync(_cts.Token));
    }

    private void InitializeSchema()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA foreign_keys=ON;";
            pragma.ExecuteNonQuery();
        }

        int version;
        using (var uv = conn.CreateCommand())
        {
            uv.CommandText = "PRAGMA user_version;";
            version = Convert.ToInt32(uv.ExecuteScalar());
        }

        if (version < 1)
        {
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"""
                CREATE TABLE IF NOT EXISTS accounts (
                    account_id TEXT PRIMARY KEY,
                    login TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    password_hash TEXT NOT NULL,
                    password_salt TEXT NOT NULL,
                    created_at_utc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS characters (
                    character_id TEXT PRIMARY KEY,
                    account_id TEXT NOT NULL REFERENCES accounts(account_id) ON DELETE CASCADE,
                    name TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    level INTEGER NOT NULL DEFAULT 1,
                    xp INTEGER NOT NULL DEFAULT 0,
                    primary_source_id TEXT NOT NULL,
                    secondary_source_id TEXT NOT NULL,
                    x INTEGER NOT NULL DEFAULT 0,
                    y INTEGER NOT NULL DEFAULT 0,
                    z INTEGER NOT NULL DEFAULT 0,
                    hp INTEGER NOT NULL DEFAULT 100,
                    max_hp INTEGER NOT NULL DEFAULT 100,
                    updated_at_utc TEXT NOT NULL
                );

                CREATE INDEX IF NOT EXISTS ix_characters_account ON characters(account_id);
                PRAGMA user_version = {CurrentSchemaVersion};
                """;
            cmd.ExecuteNonQuery();
            tx.Commit();
        }
    }

    public async Task<string> RegisterAccountAsync(string login, string password, CancellationToken ct = default)
    {
        var normalizedLogin = login.Trim();
        if (normalizedLogin.Length < 3 || password.Length < 6)
            throw new ArgumentException("Login (mín. 3) ou senha (mín. 6) inválidos.");

        var accountId = $"acc_{Guid.NewGuid():N}"[..20];
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Pbkdf2Iterations, HashAlgorithmName.SHA512, 32);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO accounts (account_id, login, password_hash, password_salt, created_at_utc)
            VALUES ($id, $login, $hash, $salt, $now);
            """;
        cmd.Parameters.AddWithValue("$id", accountId);
        cmd.Parameters.AddWithValue("$login", normalizedLogin);
        cmd.Parameters.AddWithValue("$hash", Convert.ToBase64String(hash));
        cmd.Parameters.AddWithValue("$salt", Convert.ToBase64String(salt));
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);

        return accountId;
    }

    public async Task<string?> TryAuthenticateAsync(string login, string password, CancellationToken ct = default)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT account_id, password_hash, password_salt FROM accounts WHERE login = $login;";
        cmd.Parameters.AddWithValue("$login", login.Trim());

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        var accountId = reader.GetString(0);
        var expectedHash = Convert.FromBase64String(reader.GetString(1));
        var salt = Convert.FromBase64String(reader.GetString(2));
        var actualHash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Pbkdf2Iterations, HashAlgorithmName.SHA512, 32);

        return CryptographicOperations.FixedTimeEquals(expectedHash, actualHash) ? accountId : null;
    }

    public async Task<CharacterRecord> CreateCharacterAsync(
        string accountId,
        string name,
        string primarySourceId,
        string secondarySourceId,
        TileCoord spawn,
        CancellationToken ct = default)
    {
        if (string.Equals(primarySourceId, secondarySourceId, StringComparison.Ordinal))
            throw new ArgumentException("As duas Fontes de Poder do personagem devem ser distintas.");

        var charId = $"chr_{Guid.NewGuid():N}"[..20];
        var record = new CharacterRecord(charId, accountId, name.Trim(), 1, 0, primarySourceId, secondarySourceId, spawn, 150, 150);

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO characters (
                character_id, account_id, name, level, xp,
                primary_source_id, secondary_source_id, x, y, z, hp, max_hp, updated_at_utc
            ) VALUES (
                $id, $acc, $name, $lvl, $xp,
                $src1, $src2, $x, $y, $z, $hp, $maxHp, $now
            );
            """;
        cmd.Parameters.AddWithValue("$id", record.CharacterId);
        cmd.Parameters.AddWithValue("$acc", record.AccountId);
        cmd.Parameters.AddWithValue("$name", record.Name);
        cmd.Parameters.AddWithValue("$lvl", record.Level);
        cmd.Parameters.AddWithValue("$xp", record.Xp);
        cmd.Parameters.AddWithValue("$src1", record.PrimarySourceId);
        cmd.Parameters.AddWithValue("$src2", record.SecondarySourceId);
        cmd.Parameters.AddWithValue("$x", record.Position.X);
        cmd.Parameters.AddWithValue("$y", record.Position.Y);
        cmd.Parameters.AddWithValue("$z", (int)record.Position.Z);
        cmd.Parameters.AddWithValue("$hp", record.Hp);
        cmd.Parameters.AddWithValue("$maxHp", record.MaxHp);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);

        return record;
    }

    public async Task<IReadOnlyList<CharacterRecord>> ListAccountCharactersAsync(string accountId, CancellationToken ct = default)
    {
        var list = new List<CharacterRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT character_id, account_id, name, level, xp, primary_source_id, secondary_source_id, x, y, z, hp, max_hp
            FROM characters WHERE account_id = $acc ORDER BY name;
            """;
        cmd.Parameters.AddWithValue("$acc", accountId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new CharacterRecord(
                r.GetString(0),
                r.GetString(1),
                r.GetString(2),
                r.GetInt32(3),
                r.GetInt64(4),
                r.GetString(5),
                r.GetString(6),
                new TileCoord(r.GetInt32(7), r.GetInt32(8), (sbyte)r.GetInt32(9)),
                r.GetInt32(10),
                r.GetInt32(11)));
        }

        return list;
    }

    /// <summary>
    /// Enfileira checkpoint de posição/vitais em memória em O(1) (zero bloqueio para o tick loop de 20 Hz).
    /// </summary>
    public void EnqueueCheckpoint(string characterId, TileCoord pos, int hp, long xp)
    {
        _writeBehindQueue.Writer.TryWrite(async ct =>
        {
            await using var conn = new SqliteConnection(_connectionString);
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE characters
                SET x = $x, y = $y, z = $z, hp = $hp, xp = $xp, updated_at_utc = $now
                WHERE character_id = $id;
                """;
            cmd.Parameters.AddWithValue("$x", pos.X);
            cmd.Parameters.AddWithValue("$y", pos.Y);
            cmd.Parameters.AddWithValue("$z", (int)pos.Z);
            cmd.Parameters.AddWithValue("$hp", hp);
            cmd.Parameters.AddWithValue("$xp", xp);
            cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$id", characterId);
            await cmd.ExecuteNonQueryAsync(ct);
        });
    }

    public async Task FlushPendingWritesAsync(CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_writeBehindQueue.Writer.TryWrite(_ =>
        {
            tcs.TrySetResult();
            return ValueTask.CompletedTask;
        }))
        {
            await tcs.Task.WaitAsync(ct);
        }
    }

    private async Task DrainWriteBehindAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var work in _writeBehindQueue.Reader.ReadAllAsync(ct))
            {
                try
                {
                    await work(ct);
                }
                catch
                {
                    // Falhas individuais de checkpoint não derrubam o worker
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        _writeBehindQueue.Writer.TryComplete();
        try
        {
            await _writerTask.WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch
        {
        }
        _cts.Cancel();
        _cts.Dispose();
    }
}
