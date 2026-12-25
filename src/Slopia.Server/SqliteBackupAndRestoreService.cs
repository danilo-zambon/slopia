using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace Slopia.Server;

public sealed record SqliteBackupManifest(
    string BackupFilePath,
    string Sha256Hex,
    long SizeBytes,
    bool IntegrityCheckPassed,
    DateTimeOffset CreatedAtUtc);

/// <summary>
/// Serviço operacional de Backup Online consistente (SQLite WAL via BackupDatabase) e Restauração Verificada:
/// - Nunca copia arquivos brutos .db/.wal enquanto o servidor escreve;
/// - Gera manifesto SHA-256 e executa PRAGMA integrity_check em cada backup;
/// - Valida checksum e integridade ANTES de restaurar o banco de produção.
/// </summary>
public static class SqliteBackupAndRestoreService
{
    public static SqliteBackupManifest CreateOnlineBackup(string sourceDbPath, string backupDirectory, string? label = null)
    {
        var fullSource = Path.GetFullPath(sourceDbPath);
        if (!File.Exists(fullSource))
            throw new FileNotFoundException($"Banco SQLite de origem não encontrado: {fullSource}", fullSource);

        Directory.CreateDirectory(backupDirectory);
        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd_HHmmss");
        var suffix = string.IsNullOrWhiteSpace(label) ? stamp : $"{stamp}_{label}";
        var backupFile = Path.Combine(Path.GetFullPath(backupDirectory), $"slopia_backup_{suffix}.db");

        using (var srcConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = fullSource, Mode = SqliteOpenMode.ReadOnly }.ToString()))
        using (var dstConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backupFile, Mode = SqliteOpenMode.ReadWriteCreate }.ToString()))
        {
            srcConn.Open();
            dstConn.Open();
            srcConn.BackupDatabase(dstConn);
        }

        SqliteConnection.ClearAllPools();

        var integrityOk = RunIntegrityCheck(backupFile);
        if (!integrityOk)
            throw new InvalidDataException($"PRAGMA integrity_check falhou no backup gerado: {backupFile}");

        var bytes = File.ReadAllBytes(backupFile);
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        File.WriteAllText(backupFile + ".sha256", sha256);

        return new SqliteBackupManifest(backupFile, sha256, bytes.LongLength, integrityOk, DateTimeOffset.UtcNow);
    }

    public static bool VerifyBackup(string backupFilePath, string expectedSha256Hex)
    {
        if (!File.Exists(backupFilePath))
            return false;

        var actualHash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(backupFilePath)));
        if (!string.Equals(actualHash, expectedSha256Hex, StringComparison.OrdinalIgnoreCase))
            return false;

        return RunIntegrityCheck(backupFilePath);
    }

    public static void RestoreFromBackup(string backupFilePath, string expectedSha256Hex, string targetDbPath)
    {
        if (!VerifyBackup(backupFilePath, expectedSha256Hex))
            throw new InvalidDataException("Restauração abortada: checksum SHA-256 ou PRAGMA integrity_check do backup falhou.");

        var fullTarget = Path.GetFullPath(targetDbPath);
        var dir = Path.GetDirectoryName(fullTarget);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        SqliteConnection.ClearAllPools();

        // Remove arquivos WAL/SHM antigos antes da substituição atômica
        var wal = fullTarget + "-wal";
        var shm = fullTarget + "-shm";
        if (File.Exists(wal)) File.Delete(wal);
        if (File.Exists(shm)) File.Delete(shm);

        var tempCopy = fullTarget + ".restoring";
        File.Copy(backupFilePath, tempCopy, overwrite: true);
        File.Move(tempCopy, fullTarget, overwrite: true);

        if (!RunIntegrityCheck(fullTarget))
            throw new InvalidDataException("Banco restaurado falhou na verificação pós-restauração.");
    }

    private static bool RunIntegrityCheck(string dbPath)
    {
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Mode = SqliteOpenMode.ReadOnly }.ToString());
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA integrity_check;";
        var result = Convert.ToString(cmd.ExecuteScalar());
        return string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase);
    }
}
