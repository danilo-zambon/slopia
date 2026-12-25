using System.Collections.Concurrent;
using System.Text.Json;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed record SecurityCheckResult(bool Allowed, bool FlaggedAsBot, string? Reason);

/// <summary>
/// Guarda de Segurança e Anti-Bot determinístico no servidor:
/// - Rate limiting por sessão em janela deslizante de 1 segundo;
/// - Bloqueio por excesso de pacotes inválidos/malformados;
/// - Detecção estatística de cadência robótica (desvio-padrão quase zero em rajadas repetidas),
///   preservando 0 falsos positivos para jogadores humanos com variação natural.
/// </summary>
public sealed class ServerSecurityAndAntiBotGuard
{
    private sealed class SessionGuardState
    {
        public readonly Queue<long> RecentIntentTimestampsMs = new();
        public readonly List<long> RecentInterArrivalDeltasMs = [];
        public long LastIntentTimestampMs = -1;
        public int InvalidPacketCount;
        public bool FlaggedBot;
    }

    private readonly ConcurrentDictionary<string, SessionGuardState> _sessions = new(StringComparer.Ordinal);
    public int MaxIntentsPerSecond { get; }
    public int MaxInvalidPackets { get; }

    public ServerSecurityAndAntiBotGuard(int maxIntentsPerSecond = 25, int maxInvalidPackets = 20)
    {
        MaxIntentsPerSecond = Math.Max(5, maxIntentsPerSecond);
        MaxInvalidPackets = Math.Max(3, maxInvalidPackets);
    }

    public SecurityCheckResult EvaluateIntent(string sessionKey, long timestampMs)
    {
        var state = _sessions.GetOrAdd(sessionKey, _ => new SessionGuardState());
        lock (state)
        {
            if (state.InvalidPacketCount >= MaxInvalidPackets)
                return new SecurityCheckResult(false, state.FlaggedBot, "Sessão bloqueada por excesso de pacotes inválidos.");

            while (state.RecentIntentTimestampsMs.Count > 0 && timestampMs - state.RecentIntentTimestampsMs.Peek() > 1000)
                state.RecentIntentTimestampsMs.Dequeue();

            if (state.RecentIntentTimestampsMs.Count >= MaxIntentsPerSecond)
                return new SecurityCheckResult(false, state.FlaggedBot, "Rate limit de intenções excedido.");

            state.RecentIntentTimestampsMs.Enqueue(timestampMs);

            if (state.LastIntentTimestampMs >= 0)
            {
                var delta = Math.Max(0L, timestampMs - state.LastIntentTimestampMs);
                state.RecentInterArrivalDeltasMs.Add(delta);
                if (state.RecentInterArrivalDeltasMs.Count > 20)
                    state.RecentInterArrivalDeltasMs.RemoveAt(0);

                if (state.RecentInterArrivalDeltasMs.Count >= 16)
                {
                    var mean = state.RecentInterArrivalDeltasMs.Average();
                    var variance = state.RecentInterArrivalDeltasMs.Average(d => Math.Pow(d - mean, 2));
                    var stdDev = Math.Sqrt(variance);
                    if (mean <= 250.0 && stdDev < 1.5)
                    {
                        state.FlaggedBot = true;
                        return new SecurityCheckResult(false, true, $"Padrão robótico detectado (mean={mean:F1}ms, stdDev={stdDev:F2}ms).");
                    }
                }
            }

            state.LastIntentTimestampMs = timestampMs;
            return new SecurityCheckResult(true, state.FlaggedBot, null);
        }
    }

    public void RecordInvalidPacket(string sessionKey)
    {
        var state = _sessions.GetOrAdd(sessionKey, _ => new SessionGuardState());
        lock (state)
        {
            state.InvalidPacketCount++;
        }
    }

    public bool IsFlaggedBot(string sessionKey) =>
        _sessions.TryGetValue(sessionKey, out var st) && st.FlaggedBot;

    public void RemoveSession(string sessionKey) =>
        _sessions.TryRemove(sessionKey, out _);
}

/// <summary>
/// Ledger autoritativo anti-duplicação de instâncias de itens no mundo vivo:
/// garante que um mesmo InstanceId JAMAIS coexista em dois inventários, corpos ou depósitos.
/// </summary>
public sealed class ItemOwnershipLedger
{
    private readonly Dictionary<string, string> _ownerByInstanceId = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();
    public int DuplicateAttemptsBlocked { get; private set; }

    public bool TryRegister(string instanceId, string ownerKey)
    {
        if (string.IsNullOrWhiteSpace(instanceId) || string.IsNullOrWhiteSpace(ownerKey))
            return false;

        lock (_lock)
        {
            if (_ownerByInstanceId.TryGetValue(instanceId, out var existing))
            {
                if (string.Equals(existing, ownerKey, StringComparison.Ordinal))
                    return true;
                DuplicateAttemptsBlocked++;
                return false;
            }
            _ownerByInstanceId[instanceId] = ownerKey;
            return true;
        }
    }

    public bool TryTransfer(string instanceId, string expectedFromOwner, string toOwner)
    {
        lock (_lock)
        {
            if (!_ownerByInstanceId.TryGetValue(instanceId, out var current) ||
                !string.Equals(current, expectedFromOwner, StringComparison.Ordinal))
            {
                DuplicateAttemptsBlocked++;
                return false;
            }
            _ownerByInstanceId[instanceId] = toOwner;
            return true;
        }
    }

    public bool Release(string instanceId, string expectedOwner)
    {
        lock (_lock)
        {
            if (_ownerByInstanceId.TryGetValue(instanceId, out var current) &&
                string.Equals(current, expectedOwner, StringComparison.Ordinal))
            {
                return _ownerByInstanceId.Remove(instanceId);
            }
            return false;
        }
    }

    public static IReadOnlyList<string> FindDuplicateItemInstancesInWorld(
        IEnumerable<LiveActorState> actors,
        IEnumerable<WorldCorpseContainer> corpses)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var dupes = new List<string>();
        foreach (var a in actors)
        {
            foreach (var it in a.CarriedItems)
                if (!seen.Add(it.InstanceId)) dupes.Add(it.InstanceId);
        }
        foreach (var c in corpses)
        {
            foreach (var it in c.DroppedItems)
                if (!seen.Add(it.InstanceId)) dupes.Add(it.InstanceId);
        }
        return dupes;
    }
}

public sealed record TelemetrySnapshot(
    DateTimeOffset CapturedAtUtc,
    IReadOnlyDictionary<string, long> SkillUsageCounts,
    IReadOnlyDictionary<string, long> ItemUsageCounts,
    IReadOnlyDictionary<string, long> MissionAbandonments,
    IReadOnlyDictionary<string, long> RaidOrExamAbandonments,
    long SessionsStarted,
    long SessionsEndedAfterDeath,
    double AbandonAfterDeathRate);

/// <summary>
/// Coletor de telemetria operacional de uso e abandono (skills, itens, missões, raids/exames e sessões).
/// Thread-safe e zero alocação no caminho crítico do tick de 20 Hz.
/// </summary>
public sealed class RuntimeTelemetryCollector
{
    private readonly ConcurrentDictionary<string, long> _skillUses = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> _itemUses = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> _missionAbandons = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> _veilAbandons = new(StringComparer.Ordinal);
    private long _sessionsStarted;
    private long _sessionsEndedAfterDeath;

    public void RecordSkillUse(string skillId) => _skillUses.AddOrUpdate(skillId, 1, (_, v) => v + 1);
    public void RecordItemUse(string itemTemplateId) => _itemUses.AddOrUpdate(itemTemplateId, 1, (_, v) => v + 1);
    public void RecordMissionAbandoned(string missionId) => _missionAbandons.AddOrUpdate(missionId, 1, (_, v) => v + 1);
    public void RecordVeilAbandoned(string veilOrRaidId) => _veilAbandons.AddOrUpdate(veilOrRaidId, 1, (_, v) => v + 1);
    public void RecordSessionStart() => Interlocked.Increment(ref _sessionsStarted);
    public void RecordSessionDisconnect(bool recentlyDied)
    {
        if (recentlyDied)
            Interlocked.Increment(ref _sessionsEndedAfterDeath);
    }

    public TelemetrySnapshot ExportSnapshot()
    {
        var starts = Math.Max(1L, Interlocked.Read(ref _sessionsStarted));
        var deathDisc = Interlocked.Read(ref _sessionsEndedAfterDeath);
        return new TelemetrySnapshot(
            DateTimeOffset.UtcNow,
            new Dictionary<string, long>(_skillUses, StringComparer.Ordinal),
            new Dictionary<string, long>(_itemUses, StringComparer.Ordinal),
            new Dictionary<string, long>(_missionAbandons, StringComparer.Ordinal),
            new Dictionary<string, long>(_veilAbandons, StringComparer.Ordinal),
            Interlocked.Read(ref _sessionsStarted),
            deathDisc,
            Math.Round((double)deathDisc / starts, 4));
    }
}

public sealed record DisabledSkillEntry(string SkillId, string Reason, DateTimeOffset DisabledAtUtc);

/// <summary>
/// Kill-Switch live para desligar/religar qualquer skill problemática SEM deploy e SEM reiniciar o servidor:
/// - Lê data/balance/disabled_skills.json com FileSystemWatcher opcional;
/// - Também aceita comando operacional direto em memória (DisableSkill / EnableSkill).
/// </summary>
public sealed class LiveSkillKillSwitch : IDisposable
{
    private readonly ConcurrentDictionary<string, DisabledSkillEntry> _disabled = new(StringComparer.Ordinal);
    private readonly string? _configFilePath;
    private readonly FileSystemWatcher? _watcher;

    public LiveSkillKillSwitch(string? configFilePath = null, bool enableFileWatcher = false)
    {
        _configFilePath = configFilePath;
        if (!string.IsNullOrWhiteSpace(configFilePath) && File.Exists(configFilePath))
            ReloadFromFile();

        if (enableFileWatcher && !string.IsNullOrWhiteSpace(configFilePath))
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(configFilePath));
            var file = Path.GetFileName(configFilePath);
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
            {
                _watcher = new FileSystemWatcher(dir, file) { EnableRaisingEvents = true };
                _watcher.Changed += (_, _) => ReloadFromFile();
                _watcher.Created += (_, _) => ReloadFromFile();
            }
        }
    }

    public bool IsSkillDisabled(string skillId) => _disabled.ContainsKey(skillId);
    public IReadOnlyCollection<DisabledSkillEntry> DisabledSkills => _disabled.Values.ToList();

    public void DisableSkill(string skillId, string reason = "Desativada operacionalmente")
    {
        _disabled[skillId] = new DisabledSkillEntry(skillId, reason, DateTimeOffset.UtcNow);
    }

    public bool EnableSkill(string skillId) => _disabled.TryRemove(skillId, out _);

    public void ReloadFromFile()
    {
        if (string.IsNullOrWhiteSpace(_configFilePath) || !File.Exists(_configFilePath))
            return;

        try
        {
            var json = File.ReadAllText(_configFilePath);
            var entries = JsonSerializer.Deserialize<List<DisabledSkillEntry>>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            if (entries is null) return;

            var nextIds = entries.Select(e => e.SkillId).ToHashSet(StringComparer.Ordinal);
            foreach (var old in _disabled.Keys.ToList())
                if (!nextIds.Contains(old)) _disabled.TryRemove(old, out _);
            foreach (var entry in entries)
                _disabled[entry.SkillId] = entry;
        }
        catch
        {
            // Arquivo em escrita parcial: mantém estado anterior seguro
        }
    }

    public void Dispose() => _watcher?.Dispose();
}
