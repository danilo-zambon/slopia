namespace Slopia.Core.Models;

public enum BattleActionType : byte
{
    None = 0,
    Attack = 1,
    Defend = 2,
    Flee = 3
}

public enum CombatantSide : byte
{
    Allies = 0,
    Enemies = 1
}

public enum BattleOutcome : byte
{
    Ongoing = 0,
    AlliesWon = 1,
    EnemiesWon = 2,
    Fled = 3
}

public sealed class CombatantState
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public char Glyph { get; init; } = '@';
    public bool IsPlayer { get; init; }
    public CombatantSide Side { get; init; }
    public int Level { get; init; } = 1;
    public required PrimaryStats Stats { get; init; }
    public required DerivedStats Derived { get; init; }

    public int Hp { get; set; }
    public int MaxHp { get; set; }
    public int Mp { get; set; }
    public int MaxMp { get; set; }

    /// <summary>
    /// Barra BTA de 0 a 1000.
    /// </summary>
    public double Atb { get; set; }
    public bool IsDefending { get; set; }
    public int AfkTicksAtFullAtb { get; set; }

    public BattleActionType QueuedAction { get; set; } = BattleActionType.None;
    public string? QueuedTargetId { get; set; }

    public bool IsAlive => Hp > 0;
}

public sealed class BattleState
{
    public required string BattleId { get; init; }
    public int OriginX { get; init; }
    public int OriginY { get; init; }
    public bool IsPvp { get; init; }
    public long Tick { get; set; }
    public BattleOutcome Outcome { get; set; } = BattleOutcome.Ongoing;
    public List<CombatantState> Combatants { get; } = [];
    public Queue<string> RecentLog { get; } = new();

    public void AddLog(string line)
    {
        RecentLog.Enqueue(line);
        while (RecentLog.Count > 12)
        {
            RecentLog.Dequeue();
        }
    }

    public BattleSnapshotDto ToSnapshot()
    {
        var list = Combatants.Select(c => new CombatantSnapshotDto(
            c.Id,
            c.Name,
            c.Glyph,
            c.IsPlayer,
            c.Side,
            c.Level,
            c.Hp,
            c.MaxHp,
            c.Mp,
            c.MaxMp,
            (int)Math.Round(c.Atb),
            StatsCalculator.AtbMax,
            c.IsDefending,
            c.QueuedAction,
            c.QueuedTargetId,
            c.IsAlive)).ToList();

        return new BattleSnapshotDto(
            BattleId,
            OriginX,
            OriginY,
            IsPvp,
            Outcome,
            Tick,
            list,
            RecentLog.ToList());
    }
}

public sealed record CombatantSnapshotDto(
    string Id,
    string Name,
    char Glyph,
    bool IsPlayer,
    CombatantSide Side,
    int Level,
    int Hp,
    int MaxHp,
    int Mp,
    int MaxMp,
    int Atb,
    int AtbMax,
    bool IsDefending,
    BattleActionType QueuedAction,
    string? QueuedTargetId,
    bool IsAlive);

public sealed record BattleSnapshotDto(
    string BattleId,
    int OriginX,
    int OriginY,
    bool IsPvp,
    BattleOutcome Outcome,
    long Tick,
    List<CombatantSnapshotDto> Combatants,
    List<string> RecentLog);
