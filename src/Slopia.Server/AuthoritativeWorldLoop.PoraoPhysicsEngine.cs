using Slopia.Content;
using Slopia.Contracts;
using Slopia.Simulation;

namespace Slopia.Server;

public sealed class SimulatedPoraoProjectile
{
    public required uint ProjId { get; init; }
    public required ulong OwnerEntityId { get; init; }
    public required PoraoPhysicsVisualKind VisualKind { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public sbyte Z { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Speed { get; set; }
    public float Scale { get; set; } = 1.0f;
    public float HitRadiusTiles { get; set; } = 0.58f;
    public float DistanceTraveled { get; set; }
    public float MaxRangeTiles { get; set; } = 7.5f;
    public ulong SpawnTick { get; init; }
    public ulong ExpiresAtTick { get; set; }
    public int BaseDamage { get; set; }
    public DamageElement Element { get; set; } = DamageElement.Astral;
    public uint ColorRgba { get; set; } = 0x60C8FFFFu;
    public string ColorHex { get; set; } = "#60C8FF";

    // Comportamentos físicos reais (The Binding of Isaac)
    public bool IsPrimaryTear { get; init; }
    public bool HasHitAnything { get; set; }
    public byte SplitGeneration { get; init; }
    public bool Homing { get; set; }
    public float HomingTurnRate { get; set; } = 4.2f;
    public bool Piercing { get; set; }
    public bool Spectral { get; set; }
    public int BouncesRemaining { get; set; }
    public bool IsBoomerang { get; set; }
    public bool IsReturning { get; set; }
    public bool IsOrbitalTear { get; set; }
    public float OrbitAngleRad { get; set; }
    public float OrbitRadiusTiles { get; set; } = 1.5f;
    public bool IsCSectionFetus { get; set; }
    public bool FetusHasBrimstone { get; set; }
    public bool FetusHasKnife { get; set; }
    public bool FetusHasSpiritSword { get; set; }
    public bool FetusHasTech { get; set; }
    public ulong NextFetusSpecialTick { get; set; }
    public bool IsLudovico { get; set; }
    public bool IsTechXRing { get; set; }
    public bool IsDrFetusBomb { get; set; }
    public bool IsEpicFetusReticle { get; set; }
    public bool IsPopEyeball { get; set; }
    public bool IsLachryphagy { get; set; }
    public int LachryphagyStacks { get; set; }
    public bool IsFlatStone { get; set; }
    public ulong NextFlatStoneBounceTick { get; set; }
    public bool IsMawRing { get; set; }
    public bool HasGodheadAura { get; set; }
    public bool HasTechZeroLink { get; set; }
    public bool HasProptosis { get; set; }
    public bool HasLumpOfCoal { get; set; }
    public bool HasPolyphemusCarryOver { get; set; }
    public int RemainingCarryOverDamage { get; set; }

    // Sinergias herdadas on-hit
    public int SplitCount { get; set; }
    public byte SplitPattern { get; set; } // 0=radial(Haemo), 1=diag4(Cricket), 2=perp2(Parasite), 3=bone3
    public int ExplosiveRadiusSqm { get; set; }
    public PoraoBombSynergy BombSynergy { get; set; }
    public PoraoCreepKind CreepOnHit { get; set; }
    public bool ChainLightning { get; set; }
    public double HolyLightChance { get; set; }
    public bool PoisonOnHit { get; set; }
    public bool BurnOnHit { get; set; }
    public bool FreezeOnHit { get; set; }
    public bool FearOnHit { get; set; }
    public bool MidasOnHit { get; set; }
    public bool BlueFliesOnHit { get; set; }
    public bool SpidersOnHit { get; set; }
    public bool HasTmTrainerGlitch { get; set; }
    public int GlitchSeed { get; set; }
    public ulong NextPeriodicTick { get; set; }
    public Dictionary<ulong, ulong> LastHitTickByTarget { get; } = [];
}

public sealed class PoraoSwarmMinion
{
    public required uint ProjId { get; init; }
    public required ulong OwnerEntityId { get; init; }
    public required bool IsSpider { get; init; } // false = Guppy Blue Fly, true = Blue Spider
    public float X { get; set; }
    public float Y { get; set; }
    public sbyte Z { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float OrbitAngle { get; set; }
    public int Damage { get; set; }
    public float Scale { get; set; } = 1.0f;
    public ulong ExpiresAtTick { get; init; }
}

public sealed class PoraoGroundCreep
{
    public required ulong OwnerEntityId { get; init; }
    public required TileCoord Tile { get; init; }
    public required PoraoCreepKind Kind { get; init; }
    public required int PerTickDamage { get; init; }
    public required ulong SpawnTick { get; init; }
    public required ulong ExpiresAtTick { get; init; }
    public ulong NextDamageTick { get; set; }
}

public sealed partial class AuthoritativeWorldLoop
{
    public const int MaxPhysicsProjectilesPerPlayer = 1000;
    public const int MaxSwarmMinionsPerPlayer = 64;
    public const int MaxGroundCreepsPerPlayer = 64;

    private readonly List<SimulatedPoraoProjectile> _poraoProjectiles = [];
    private readonly List<PoraoSwarmMinion> _poraoSwarm = [];
    private readonly List<PoraoGroundCreep> _poraoCreeps = [];
    private readonly Dictionary<ulong, PoraoTearSynergyProfile> _tickPoraoProfileCache = [];
    private readonly Dictionary<ulong, int> _tickPoraoImpactVfxBudget = [];
    private readonly List<int> _lachryphagyIndicesBuffer = [];
    private readonly List<int> _techZeroIndicesBuffer = [];
    private uint _nextPhysicsProjId = 1;

    private PoraoTearSynergyProfile GetTickCachedPoraoProfile(LiveActorState actor, ImmutableWorldContent content)
    {
        if (_tickPoraoProfileCache.TryGetValue(actor.EntityId, out var cached))
            return cached;
        var prof = ComputePoraoSynergyProfile(actor, content);
        _tickPoraoProfileCache[actor.EntityId] = prof;
        return prof;
    }

    private bool TryConsumeTickPoraoImpactVfxBudget(ulong ownerEntityId, int maxPerTick = 16)
    {
        var used = _tickPoraoImpactVfxBudget.GetValueOrDefault(ownerEntityId);
        if (used >= maxPerTick)
            return false;
        _tickPoraoImpactVfxBudget[ownerEntityId] = used + 1;
        return true;
    }

    public IReadOnlyList<SimulatedPoraoProjectile> DebugPoraoProjectiles => _poraoProjectiles;
    public IReadOnlyList<PoraoSwarmMinion> DebugPoraoSwarm => _poraoSwarm;
    public IReadOnlyList<PoraoGroundCreep> DebugPoraoCreeps => _poraoCreeps;

    public static uint ParseHexToRgba(string? hex, uint fallback = 0x60C8FFFFu)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;
        var s = hex.Trim().TrimStart('#');
        if (s.Length == 6 && uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var rgb))
            return (rgb << 8) | 0xFFu;
        return fallback;
    }

    private void AddPoraoProjectileWithCap(SimulatedPoraoProjectile proj)
    {
        var count = 0;
        var oldestIdx = -1;
        for (var i = 0; i < _poraoProjectiles.Count; i++)
        {
            if (_poraoProjectiles[i].OwnerEntityId != proj.OwnerEntityId)
                continue;
            if (oldestIdx < 0) oldestIdx = i;
            count++;
        }

        if (count >= MaxPhysicsProjectilesPerPlayer && oldestIdx >= 0)
            _poraoProjectiles.RemoveAt(oldestIdx);

        _poraoProjectiles.Add(proj);
    }

    public void SpawnPoraoSwarmMinion(LiveActorState owner, TileCoord origin, bool isSpider, int baseTearDmg, bool hiveMind)
    {
        var count = 0;
        var oldestIdx = -1;
        for (var i = 0; i < _poraoSwarm.Count; i++)
        {
            if (_poraoSwarm[i].OwnerEntityId != owner.EntityId) continue;
            if (oldestIdx < 0) oldestIdx = i;
            count++;
        }
        if (count >= MaxSwarmMinionsPerPlayer && oldestIdx >= 0)
            _poraoSwarm.RemoveAt(oldestIdx);

        var mult = (isSpider ? 1.85 : 1.55) * (hiveMind ? 2.0 : 1.0);
        var ang = (float)(_rng.NextDouble01() * Math.PI * 2.0);
        _poraoSwarm.Add(new PoraoSwarmMinion
        {
            ProjId = _nextPhysicsProjId++,
            OwnerEntityId = owner.EntityId,
            IsSpider = isSpider,
            X = origin.X + (MathF.Cos(ang) * 0.45f),
            Y = origin.Y + (MathF.Sin(ang) * 0.45f),
            Z = origin.Z,
            OrbitAngle = ang,
            Damage = Math.Max(8, (int)Math.Round(baseTearDmg * mult)),
            Scale = hiveMind ? 1.55f : 1.0f,
            ExpiresAtTick = CurrentTick + 360UL // 18 segundos vivos orbitando ou caçando!
        });
    }

    public void SpawnPoraoGroundCreep(LiveActorState owner, TileCoord tile, PoraoCreepKind kind, int perTickDmg, ulong durationTicks = 80UL)
    {
        if (kind == PoraoCreepKind.None || _grid.IsProtectionZone(tile))
            return;

        // Atualiza se já existe poça no mesmo tile
        for (var i = 0; i < _poraoCreeps.Count; i++)
        {
            var c = _poraoCreeps[i];
            if (c.OwnerEntityId == owner.EntityId && c.Tile == tile)
            {
                _poraoCreeps[i] = new PoraoGroundCreep
                {
                    OwnerEntityId = owner.EntityId,
                    Tile = tile,
                    Kind = kind,
                    PerTickDamage = Math.Max(c.PerTickDamage, perTickDmg),
                    SpawnTick = CurrentTick,
                    ExpiresAtTick = CurrentTick + durationTicks,
                    NextDamageTick = CurrentTick + 4UL
                };
                return;
            }
        }

        var count = 0;
        var oldestIdx = -1;
        for (var i = 0; i < _poraoCreeps.Count; i++)
        {
            if (_poraoCreeps[i].OwnerEntityId != owner.EntityId) continue;
            if (oldestIdx < 0) oldestIdx = i;
            count++;
        }
        if (count >= MaxGroundCreepsPerPlayer && oldestIdx >= 0)
            _poraoCreeps.RemoveAt(oldestIdx);

        _poraoCreeps.Add(new PoraoGroundCreep
        {
            OwnerEntityId = owner.EntityId,
            Tile = tile,
            Kind = kind,
            PerTickDamage = Math.Max(5, perTickDmg),
            SpawnTick = CurrentTick,
            ExpiresAtTick = CurrentTick + durationTicks,
            NextDamageTick = CurrentTick + 4UL
        });
    }

    /// <summary>
    /// Calcula o alcance euclidiano real (em SQMs) em que o ataque atual da classe do Porão (Isaac)
    /// consegue atingir efetivamente o alvo considerando substituições de arma (Tiny Planet, Dr. Fetus,
    /// Mom's Knife, Spirit Sword, C Section, Tech X, Brimstone, Ludovico, Epic Fetus) e RangeBonusSqm.
    /// Usado de forma unificada por StepPlayerChaseMovement, StepAutoAttacks e RecalculateCharacterTreeStats.
    /// </summary>
    public static float ComputeEffectivePoraoReachTiles(PoraoTearSynergyProfile prof)
    {
        if (!prof.HasTearsPassive)
            return 1.0f;

        var isCSection = prof.HasCSection || prof.TearMode == PoraoTearModeOverride.CSection;
        if (isCSection || prof.HasLudovico || prof.HasEpicFetus)
            return Math.Clamp(7.5f + (prof.RangeBonusSqm * 0.85f), 6.0f, 11.5f);

        var isTechX = prof.HasTechX || prof.TearMode == PoraoTearModeOverride.TechX;
        if (isTechX)
            return Math.Clamp(7.0f + (prof.RangeBonusSqm * 0.85f), 5.5f, 11.0f);

        if (!prof.HasHaemolacria && prof.TearMode is PoraoTearModeOverride.Brimstone or PoraoTearModeOverride.Revelation or PoraoTearModeOverride.Technology)
        {
            if (prof.HasMomsKnife)
                return Math.Clamp(4.5f + (prof.RangeBonusSqm * 0.55f), 3.5f, 7.5f);
            return Math.Clamp(6.5f + prof.RangeBonusSqm, 6.0f, 11.0f);
        }

        // Tiny Planet / Saturnus: lágrimas orbitam em raio máximo ~3.4 SQMs ao redor do jogador -> precisa se aproximar!
        if (prof.OrbitalTears)
            return 2.9f;

        // Dr. Fetus: bombas deslizam com atrito até ~4.2 SQMs antes do pavio detonar!
        if (prof.HasDrFetus || prof.TearMode == PoraoTearModeOverride.DrFetus)
            return Math.Clamp(4.0f + (prof.RangeBonusSqm * 0.35f), 3.5f, 6.0f);

        // Mom's Knife / My Reflection: bumerangue desacelera e retorna na metade do alcance!
        if (prof.HasMomsKnife || prof.TearMode == PoraoTearModeOverride.MomsKnife || prof.Boomerang)
            return Math.Clamp(4.2f + (prof.RangeBonusSqm * 0.55f), 3.4f, 7.5f);

        // Spirit Sword: ataque corpo a corpo luminoso!
        if (prof.HasSpiritSword)
            return 2.8f;

        // Lágrimas normais, Ipecac, Haemolacria, Pop!, etc.: alcance euclidiano garantido dentro do voo físico real!
        return Math.Clamp(6.0f + (prof.RangeBonusSqm * 0.90f), 4.8f, 11.5f);
    }

    private SimulatedPoraoProjectile CreatePoraoProjectileFromProfile(
        LiveActorState attacker,
        PoraoTearSynergyProfile prof,
        float startX,
        float startY,
        sbyte z,
        float dirX,
        float dirY,
        int tearDmg,
        DamageElement elem,
        string tearColor,
        bool isPrimaryTear,
        byte splitGen = 0)
    {
        var len = MathF.Sqrt((dirX * dirX) + (dirY * dirY));
        if (len < 0.001f) { dirX = 0f; dirY = 1f; }
        else { dirX /= len; dirY /= len; }

        var isCSection = prof.HasCSection || prof.TearMode == PoraoTearModeOverride.CSection;
        var isTechX = !isCSection && (prof.HasTechX || prof.TearMode == PoraoTearModeOverride.TechX);
        var isKnife = !isCSection && !isTechX && (prof.HasMomsKnife || prof.TearMode == PoraoTearModeOverride.MomsKnife);
        var isDrFetus = !isCSection && !isTechX && !isKnife && (prof.HasDrFetus || prof.TearMode == PoraoTearModeOverride.DrFetus);
        var isIpecac = !isCSection && !isTechX && !isKnife && !isDrFetus && (prof.HasIpecac || prof.TearMode == PoraoTearModeOverride.Ipecac);
        var isHaemo = !isCSection && !isTechX && !isKnife && !isDrFetus && (prof.HasHaemolacria || prof.TearMode == PoraoTearModeOverride.HaemoBurst);
        var isPop = !isCSection && !isTechX && !isKnife && !isDrFetus && (prof.HasPopEyeball || prof.TearMode == PoraoTearModeOverride.PopEyeball);
        var isLach = !isCSection && !isTechX && !isKnife && !isDrFetus && (prof.HasLachryphagy || prof.TearMode == PoraoTearModeOverride.Lachryphagy);
        var isFlatStone = !isCSection && !isTechX && !isKnife && !isDrFetus && (prof.HasFlatStone || prof.TearMode == PoraoTearModeOverride.FlatStone);

        var crownActive = prof.HasCrownOfLight && attacker.MaxHp > 0 && attacker.Hp >= (int)(attacker.MaxHp * 0.90);
        var visKind = isCSection
            ? (prof.HasMomsKnife ? PoraoPhysicsVisualKind.CSectionKnife
                : prof.HasBrimstone ? PoraoPhysicsVisualKind.CSectionBrimstone
                : prof.HasSpiritSword ? PoraoPhysicsVisualKind.CSectionSword
                : PoraoPhysicsVisualKind.CSectionFetus)
            : isTechX
                ? (prof.HasBrimstone ? PoraoPhysicsVisualKind.BrimstoneRing : PoraoPhysicsVisualKind.TechXRing)
            : isKnife ? PoraoPhysicsVisualKind.MomsKnife
            : isDrFetus ? PoraoPhysicsVisualKind.DrFetusBomb
            : isIpecac ? PoraoPhysicsVisualKind.IpecacGlob
            : isHaemo ? PoraoPhysicsVisualKind.HaemoBlob
            : isPop ? PoraoPhysicsVisualKind.PopEyeball
            : prof.TearMode == PoraoTearModeOverride.DeathsTouchScythe ? PoraoPhysicsVisualKind.Scythe
            : prof.TearMode == PoraoTearModeOverride.BoneFracture ? PoraoPhysicsVisualKind.BoneShard
            : crownActive ? PoraoPhysicsVisualKind.DiamondTear
            : prof.Spectral ? PoraoPhysicsVisualKind.SpectralOrb
            : PoraoPhysicsVisualKind.Tear;

        // C Section é propositalmente mais lento (~4.8 SQMs/s) perseguindo no ar; Tech X ~6.2 SQMs/s; lágrimas normais ~10.8 SQMs/s!
        var baseSpeed = isCSection ? 4.8f
            : isTechX ? 6.2f
            : isDrFetus ? 7.0f
            : isPop ? 6.4f
            : isKnife ? 12.2f
            : 10.8f;
        var speed = Math.Clamp(baseSpeed * (float)prof.ShotSpeedMultiplier, 3.2f, 18.0f);
        if (splitGen > 0) speed *= 0.86f;

        var effectiveReach = ComputeEffectivePoraoReachTiles(prof);
        var minFlightForReach = (prof.HasMomsKnife || prof.Boomerang)
            ? (effectiveReach / 0.56f) + 1.2f
            : effectiveReach + 1.6f;
        var rangeTiles = Math.Clamp(
            Math.Max(minFlightForReach, 6.8f + (prof.RangeBonusSqm * 1.15f) + (isCSection ? 5.0f : 0f) + (isTechX ? 4.0f : 0f)),
            5.5f,
            17.5f);
        var lifeTicks = isCSection ? 85UL
            : isDrFetus ? 24UL // pavio de 1.2s
            : isPop ? 56UL
            : isTechX ? 56UL
            : (prof.OrbitalTears ? 56UL : (ulong)Math.Clamp((rangeTiles / Math.Max(2.5f, speed)) * 20f + 12f, 16f, 80f));

        byte splitPat = isHaemo ? (byte)0
            : prof.TearMode == PoraoTearModeOverride.BoneFracture ? (byte)3
            : prof.SplitCount == 4 ? (byte)1
            : (byte)2;

        // Almond Milk: cada lágrima sorteia efeitos caóticos distintos!
        var effPoison = prof.PoisonOnHit;
        var effBurn = prof.BurnOnHit;
        var effFreeze = prof.FreezeOnHit;
        var effFear = prof.FearOnHit;
        var effHoming = prof.Homing || isCSection;
        var effColor = crownActive ? "#38BDF8" : tearColor;
        if (prof.HasAlmondMilk)
        {
            var r = _rng.NextInt(0, 6);
            if (r == 0) { effBurn = true; effColor = "#FB923C"; }
            else if (r == 1) { effPoison = true; effColor = "#84CC16"; }
            else if (r == 2) { effFreeze = true; effColor = "#67E8F9"; }
            else if (r == 3) { effHoming = true; effColor = "#C084FC"; }
            else if (r == 4) { effFear = true; effColor = "#A855F7"; }
        }

        var effScale = Math.Clamp((float)prof.TearSizeMultiplier * (splitGen > 0 ? 0.72f : 1.0f), 0.65f, 2.3f);
        if (isTechX) effScale = Math.Clamp(effScale * 1.45f, 1.3f, 2.8f);
        if (isCSection) effScale = Math.Clamp(effScale * 1.15f, 1.05f, 2.1f);

        var finalDmg = tearDmg;
        if (crownActive) finalDmg = (int)Math.Round(finalDmg * 1.65);
        if (prof.HasDeadEye && attacker.PoraoDeadEyeStreak > 0)
            finalDmg = (int)Math.Round(finalDmg * (1.0 + Math.Min(1.0, attacker.PoraoDeadEyeStreak * 0.12)));
        if (CurrentTick < attacker.PoraoDamageBoostUntilTick && attacker.PoraoDamageBoostMult > 1.0)
            finalDmg = (int)Math.Round(finalDmg * attacker.PoraoDamageBoostMult);

        var p = new SimulatedPoraoProjectile
        {
            ProjId = _nextPhysicsProjId++,
            OwnerEntityId = attacker.EntityId,
            VisualKind = visKind,
            X = startX,
            Y = startY,
            Z = z,
            Vx = dirX * speed,
            Vy = dirY * speed,
            Speed = speed,
            Scale = effScale,
            HitRadiusTiles = isTechX ? Math.Clamp(0.85f * effScale, 0.9f, 2.2f) : Math.Clamp(0.48f * effScale, 0.45f, 1.3f),
            MaxRangeTiles = rangeTiles,
            SpawnTick = CurrentTick,
            ExpiresAtTick = CurrentTick + lifeTicks,
            BaseDamage = Math.Max(6, finalDmg),
            Element = elem,
            ColorHex = effColor,
            ColorRgba = ParseHexToRgba(effColor),
            IsPrimaryTear = isPrimaryTear,
            SplitGeneration = splitGen,
            Homing = effHoming || (isDrFetus && prof.BombSynergy == PoraoBombSynergy.BobbyHoming),
            HomingTurnRate = isCSection ? 5.6f : 4.6f,
            Piercing = prof.Piercing || isCSection || isTechX || isKnife,
            Spectral = prof.Spectral || isCSection || isTechX || prof.OrbitalTears,
            BouncesRemaining = isDrFetus ? 3 : (prof.Bouncing ? 3 : (isPop ? 2 : 0)),
            IsBoomerang = prof.Boomerang || isKnife,
            IsOrbitalTear = prof.OrbitalTears && !isCSection && !isDrFetus && !isKnife,
            OrbitAngleRad = MathF.Atan2(dirY, dirX),
            OrbitRadiusTiles = 1.45f + (float)(_rng.NextDouble01() * 0.65),
            IsCSectionFetus = isCSection,
            FetusHasBrimstone = isCSection && (prof.HasBrimstone || prof.TearMode == PoraoTearModeOverride.Revelation),
            FetusHasKnife = isCSection && prof.HasMomsKnife,
            FetusHasSpiritSword = isCSection && prof.HasSpiritSword,
            FetusHasTech = isCSection && (prof.HasTechnology || prof.HasTechX),
            NextFetusSpecialTick = CurrentTick + 5UL,
            IsTechXRing = isTechX,
            IsDrFetusBomb = isDrFetus,
            IsPopEyeball = isPop,
            IsLachryphagy = isLach,
            IsFlatStone = isFlatStone,
            NextFlatStoneBounceTick = CurrentTick + 5UL,
            HasGodheadAura = prof.GodheadAura,
            HasTechZeroLink = prof.TechZeroLinks,
            HasProptosis = prof.HasProptosis,
            HasLumpOfCoal = prof.HasLumpOfCoal,
            HasPolyphemusCarryOver = prof.HasPolyphemusCarryOver,
            RemainingCarryOverDamage = prof.HasPolyphemusCarryOver ? Math.Max(10, finalDmg) : 0,
            SplitCount = splitGen == 0 ? Math.Max(prof.SplitCount, isHaemo ? 6 : 0) : 0,
            SplitPattern = splitPat,
            ExplosiveRadiusSqm = isDrFetus ? Math.Max(2, prof.ExplosiveRadiusSqm) : prof.ExplosiveRadiusSqm,
            BombSynergy = prof.BombSynergy,
            CreepOnHit = isIpecac ? PoraoCreepKind.AcidGreen : prof.CreepKind,
            ChainLightning = prof.ChainLightning,
            HolyLightChance = prof.HolyLightChance,
            PoisonOnHit = effPoison,
            BurnOnHit = effBurn,
            FreezeOnHit = effFreeze,
            FearOnHit = effFear,
            MidasOnHit = prof.HasMidasTouch,
            BlueFliesOnHit = prof.HasBlueFlies,
            SpidersOnHit = prof.HasSpiders,
            HasTmTrainerGlitch = prof.HasTmTrainer || prof.GlitchRelicCount > 0,
            GlitchSeed = prof.GlitchRelicCount > 0 ? _rng.NextInt(1, 999_999) : 0,
            NextPeriodicTick = CurrentTick + 3UL
        };

        return p;
    }

    /// <summary>
    /// Simulação física autoritativa a 20 Hz:
    /// - Projéteis sub-tile (C Section lento perseguidor + sinergias no feto, Tech X, Mom's Knife bumerangue,
    ///   Ludovico controlável, Dr. Fetus bombas com pavio, Epic Fetus mira + míssil, Rubber Cement quicando,
    ///   Tiny Planet orbitando, Pop! pairando, Lachryphagy fundindo, Godhead halo em voo, Tech Zero arcos entre lágrimas);
    /// - Moscas Azuis e Aranhas persistentes (até 30/jogador);
    /// - Poças de Creep persistentes no chão;
    /// - Dano de contato real dos Orbitais + Gnawed Leaf + Maw of the Void + Itens Ativos Periódicos;
    /// - Sincronização 20 Hz via PhysicsWorldEntitiesSyncPacket (0xAA).
    /// </summary>
    private void StepPoraoPhysicsAndEntities(ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        const float dt = 0.05f; // 20 Hz
        _tickPoraoProfileCache.Clear();
        _tickPoraoImpactVfxBudget.Clear();

        // 1. Sub-sistemas passivos/periódicos por jogador (Orbitais de contato, Creep ao andar, Maw of the Void, Ativos Periódicos, Vidas Extras)
        for (var pi = 0; pi < _humanPlayerActors.Count; pi++)
        {
            var actor = _humanPlayerActors[pi];
            if (actor.Hp <= 0 || (!HasPoraoTearsPassive(actor) && actor.PoraoRelics.Count == 0))
                continue;
            if (_grid.GetEntity(actor.EntityId) is not { } aBody)
                continue;

            var prof = GetTickCachedPoraoProfile(actor, content);
            SyncPoraoExtraLivesFromRelics(actor, content);

            // Creep ao caminhar (Aquarius / Ball of Tar / Headless Baby — somente enquanto o jogador está se movendo; Ipecac só deixa creep no impacto!)
            if (prof.CreepKind != PoraoCreepKind.None &&
                !prof.HasIpecac &&
                CurrentTick <= actor.PoraoLastActionTick + 12UL &&
                CurrentTick >= actor.NextPoraoCreepStepTick &&
                !_grid.IsProtectionZone(aBody.Position))
            {
                actor.NextPoraoCreepStepTick = CurrentTick + 12UL;
                var creepDmg = Math.Max(6, (int)Math.Round((actor.BaseAttackPower + prof.DamageFlat) * 0.25));
                SpawnPoraoGroundCreep(actor, aBody.Position, prof.CreepKind, creepDmg, 70UL);
            }

            // Dano real de contato dos Orbitais (Sacrificial Dagger, Cube of Meat, Ball of Bandages, Big Fan, Distant Admiration, Aries)
            if ((prof.OrbitalContactDamage > 0 || prof.HasAries) && (CurrentTick % 6UL == 0) && !_grid.IsProtectionZone(aBody.Position))
            {
                var orbDmg = Math.Max(8, prof.OrbitalContactDamage + (prof.HasAries ? 14 : 0) + (int)(actor.BaseAttackPower * 0.22));
                var nearby = _aoi.QueryViewport(aBody.Position, 2, 2);
                foreach (var tid in nearby)
                {
                    if (tid == actor.EntityId) continue;
                    if (!_actors.TryGetValue(tid, out var tgt) || tgt.Hp <= 0 || !CanActorOffensivelyTarget(actor, tgt)) continue;
                    if (_grid.GetEntity(tid) is not { } tb || !tb.Position.IsSameFloor(aBody.Position) || _grid.IsProtectionZone(tb.Position)) continue;
                    if (tb.Position.ChebyshevDistance2D(aBody.Position) <= 1)
                    {
                        ApplyDamage(actor, tgt, orbDmg, DamageElement.Physical, outbox, allowParry: false);
                        BroadcastToAoiPlayers(
                            tb.Position,
                            new SkillCinematicVfxPacket("porao_familiares", "vfx_porao_moms_knife", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, aBody.Position, tb.Position, 0, 1.05f, 5),
                            outbox);
                    }
                }
            }

            // Ludovico Technique: mantém 1 orbe gigante persistente voando no mapa guiado ao alvo!
            if (prof.HasLudovico && !_grid.IsProtectionZone(aBody.Position))
            {
                var hasLudo = _poraoProjectiles.Any(p => p.OwnerEntityId == actor.EntityId && p.IsLudovico);
                if (!hasLudo && actor.LockedTargetEntityId != 0)
                {
                    var ludoDmg = Math.Max(10, (int)Math.Round((actor.BaseAttackPower + prof.DamageFlat) * prof.DamageMultiplier * 0.65));
                    var ludoProj = CreatePoraoProjectileFromProfile(actor, prof, aBody.Position.X, aBody.Position.Y, aBody.Position.Z, 1f, 0f, ludoDmg, DamageElement.Astral, prof.TearColorHex, isPrimaryTear: true);
                    ludoProj.IsLudovico = true;
                    ludoProj.VisualKind = prof.HasBrimstone ? PoraoPhysicsVisualKind.BrimstoneRing : PoraoPhysicsVisualKind.LudovicoOrb;
                    ludoProj.Piercing = true;
                    ludoProj.Spectral = true;
                    ludoProj.Scale = Math.Clamp(ludoProj.Scale * 1.55f, 1.4f, 2.6f);
                    ludoProj.HitRadiusTiles = Math.Clamp(0.85f * ludoProj.Scale, 0.9f, 2.0f);
                    ludoProj.ExpiresAtTick = CurrentTick + 200UL;
                    AddPoraoProjectileWithCap(ludoProj);
                }
            }

            // Itens Ativos Icônicos (Tammy's Head, Book of Shadows, Mega Blast, Crack the Sky, Guppy's Head, Yum Heart, etc.)
            // Disparam automaticamente em cadência de combate enquanto o jogador está lutando!
            if (prof.PeriodicActivesSafe.Count > 0 && CurrentTick >= actor.NextPoraoPeriodicActiveTick && !_grid.IsProtectionZone(aBody.Position))
            {
                var inCombat = actor.LockedTargetEntityId != 0 && _actors.TryGetValue(actor.LockedTargetEntityId, out var lt) && lt.Hp > 0;
                if (inCombat || actor.Hp < (int)(actor.MaxHp * 0.80))
                {
                    TriggerPeriodicPoraoActives(actor, aBody, prof, content, outbox);
                    actor.NextPoraoPeriodicActiveTick = CurrentTick + 120UL; // a cada 6s em combate
                }
            }
        }

        // 2. Simulação Física 20 Hz dos Projéteis Sub-Tile!
        for (var i = _poraoProjectiles.Count - 1; i >= 0; i--)
        {
            var p = _poraoProjectiles[i];
            if (!_actors.TryGetValue(p.OwnerEntityId, out var owner) || owner.Hp <= 0)
            {
                _poraoProjectiles.RemoveAt(i);
                continue;
            }
            var ownerBody = _grid.GetEntity(owner.EntityId);
            if (ownerBody is null || ownerBody.Position.Z != p.Z)
            {
                _poraoProjectiles.RemoveAt(i);
                continue;
            }

            if (CurrentTick >= p.ExpiresAtTick || (!p.IsLudovico && !p.IsDrFetusBomb && !p.IsEpicFetusReticle && !p.IsBoomerang && !p.IsCSectionFetus && p.DistanceTraveled >= p.MaxRangeTiles))
            {
                OnPoraoProjectileExpired(owner, p, outbox);
                _poraoProjectiles.RemoveAt(i);
                continue;
            }

            // 2A. Epic Fetus Reticle: persegue o alvo e detona míssil no fim!
            if (p.IsEpicFetusReticle)
            {
                var tgtPos = FindNearestHostileWorldPos(owner, p.X, p.Y, p.Z, 7.0f, preferLocked: true);
                if (tgtPos is { } tp)
                {
                    var dx = tp.X - p.X;
                    var dy = tp.Y - p.Y;
                    p.X += dx * 0.22f;
                    p.Y += dy * 0.22f;
                    p.Vx = dx;
                    p.Vy = dy;
                }
                continue;
            }

            // 2B. Ludovico Technique: orbe gigante guiado continuamente até o alvo travado!
            if (p.IsLudovico)
            {
                var tgtPos = FindNearestHostileWorldPos(owner, p.X, p.Y, p.Z, 9.5f, preferLocked: true);
                var goalX = tgtPos?.X ?? (ownerBody.Position.X + MathF.Cos((float)CurrentTick * 0.14f) * 1.6f);
                var goalY = tgtPos?.Y ?? (ownerBody.Position.Y + MathF.Sin((float)CurrentTick * 0.14f) * 1.6f);
                var dx = goalX - p.X;
                var dy = goalY - p.Y;
                var dist = MathF.Sqrt((dx * dx) + (dy * dy));
                if (dist > 0.12f)
                {
                    var desiredSpeed = Math.Min(7.2f, dist * 5.5f);
                    p.Vx = (dx / dist) * desiredSpeed;
                    p.Vy = (dy / dist) * desiredSpeed;
                    p.X += p.Vx * dt;
                    p.Y += p.Vy * dt;
                }
                if (owner.LockedTargetEntityId != 0)
                    p.ExpiresAtTick = Math.Max(p.ExpiresAtTick, CurrentTick + 40UL);
            }
            // 2C. Tiny Planet / Saturnus: órbita física em espiral ao redor do jogador!
            else if (p.IsOrbitalTear)
            {
                p.OrbitAngleRad += 5.4f * dt;
                p.OrbitRadiusTiles = Math.Min(3.4f, p.OrbitRadiusTiles + (0.65f * dt));
                var nx = ownerBody.Position.X + (MathF.Cos(p.OrbitAngleRad) * p.OrbitRadiusTiles);
                var ny = ownerBody.Position.Y + (MathF.Sin(p.OrbitAngleRad) * p.OrbitRadiusTiles);
                p.Vx = (nx - p.X) / dt;
                p.Vy = (ny - p.Y) / dt;
                p.X = nx;
                p.Y = ny;
                p.DistanceTraveled += 0.28f;
            }
            // 2D. Mom's Knife / My Reflection: bumerangue ida e volta!
            else if (p.IsBoomerang)
            {
                if (!p.IsReturning)
                {
                    p.Vx *= 0.91f;
                    p.Vy *= 0.91f;
                    var spd = MathF.Sqrt((p.Vx * p.Vx) + (p.Vy * p.Vy));
                    if (spd < 1.6f || p.DistanceTraveled >= p.MaxRangeTiles * 0.58f)
                        p.IsReturning = true;
                }
                else
                {
                    var dx = ownerBody.Position.X - p.X;
                    var dy = ownerBody.Position.Y - p.Y;
                    var dist = MathF.Sqrt((dx * dx) + (dy * dy));
                    if (dist < 0.70f)
                    {
                        _poraoProjectiles.RemoveAt(i);
                        continue;
                    }
                    var retSpeed = Math.Max(8.5f, p.Speed * 0.95f);
                    p.Vx = (dx / dist) * retSpeed;
                    p.Vy = (dy / dist) * retSpeed;
                }
                StepLinearProjectileWithWalls(owner, p, dt, out var hitWallDestroy, outbox);
                if (hitWallDestroy)
                {
                    _poraoProjectiles.RemoveAt(i);
                    continue;
                }
            }
            // 2E. Movimento padrão / Homing / C Section / Dr. Fetus / Pop! / Lachryphagy / Flat Stone
            else
            {
                if (p.IsDrFetusBomb)
                {
                    p.Vx *= 0.87f;
                    p.Vy *= 0.87f;
                }
                else if (p.IsPopEyeball)
                {
                    p.Vx *= 0.83f;
                    p.Vy *= 0.83f;
                }
                else if (p.IsLachryphagy)
                {
                    p.Vx *= 0.94f;
                    p.Vy *= 0.94f;
                }

                // Curvatura física real de Homing (C Section, Spoon Bender, Sacred Heart, Godhead, Bobby-Bomb)!
                if (p.Homing)
                {
                    var seekRadius = p.IsCSectionFetus ? 8.5f : 5.5f;
                    var tgtPos = FindNearestHostileWorldPos(owner, p.X, p.Y, p.Z, seekRadius, preferLocked: p.IsCSectionFetus && !p.HasHitAnything);
                    if (tgtPos is { } tp)
                    {
                        var dx = tp.X - p.X;
                        var dy = tp.Y - p.Y;
                        var d = MathF.Sqrt((dx * dx) + (dy * dy));
                        if (d > 0.12f)
                        {
                            var curSpd = Math.Max(p.IsCSectionFetus ? 3.4f : 4.2f, MathF.Sqrt((p.Vx * p.Vx) + (p.Vy * p.Vy)));
                            var desiredVx = (dx / d) * curSpd;
                            var desiredVy = (dy / d) * curSpd;
                            var blend = Math.Clamp(p.HomingTurnRate * dt, 0.12f, 0.52f);
                            p.Vx = p.Vx + ((desiredVx - p.Vx) * blend);
                            p.Vy = p.Vy + ((desiredVy - p.Vy) * blend);
                            // Feto do C Section desacelera um pouco enquanto sobreposto ao inimigo para morder várias vezes!
                            if (p.IsCSectionFetus && d < 0.72f)
                            {
                                p.Vx *= 0.55f;
                                p.Vy *= 0.55f;
                            }
                        }
                    }
                }

                StepLinearProjectileWithWalls(owner, p, dt, out var hitWallDestroy, outbox);
                if (hitWallDestroy)
                {
                    OnPoraoProjectileImpactPoint(owner, p, new TileCoord((int)MathF.Round(p.X), (int)MathF.Round(p.Y), p.Z), null, outbox);
                    _poraoProjectiles.RemoveAt(i);
                    continue;
                }
            }

            // Flat Stone: quica no ar gerando onda de impacto a cada 5 ticks!
            if (p.IsFlatStone && CurrentTick >= p.NextFlatStoneBounceTick)
            {
                p.NextFlatStoneBounceTick = CurrentTick + 5UL;
                var bt = new TileCoord((int)MathF.Round(p.X), (int)MathF.Round(p.Y), p.Z);
                if (!_grid.IsProtectionZone(bt))
                {
                    BroadcastToAoiPlayers(
                        bt,
                        new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_tear_splash", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, bt, bt, 0, 1.5f, 6, 0f, p.ColorHex),
                        outbox);
                    ApplyRadialSplashDamage(owner, bt, 1, Math.Max(5, (int)Math.Round(p.BaseDamage * 0.45)), p.Element, outbox);
                }
            }

            // Godhead Aura em Voo: halo dourado causa dano contínuo em inimigos próximos enquanto a lágrima voa!
            if (p.HasGodheadAura && CurrentTick >= p.NextPeriodicTick)
            {
                p.NextPeriodicTick = CurrentTick + 3UL;
                var gt = new TileCoord((int)MathF.Round(p.X), (int)MathF.Round(p.Y), p.Z);
                if (!_grid.IsProtectionZone(gt))
                {
                    var auraDmg = Math.Max(4, (int)Math.Round(p.BaseDamage * 0.28));
                    ApplyRadialSplashDamage(owner, gt, 1, auraDmg, DamageElement.Astral, outbox);
                }
            }

            // C Section Sinergias Especiais Disparadas PELO PRÓPRIO FETO em voo (Brimstone, Spirit Sword, Tech)!
            if (p.IsCSectionFetus && CurrentTick >= p.NextFetusSpecialTick)
            {
                if (p.FetusHasBrimstone || p.FetusHasSpiritSword || p.FetusHasTech)
                {
                    var nearTgt = FindNearestHostileActor(owner, p.X, p.Y, p.Z, 3.8f);
                    if (nearTgt is { } nt)
                    {
                        p.NextFetusSpecialTick = CurrentTick + 8UL;
                        var fTile = new TileCoord((int)MathF.Round(p.X), (int)MathF.Round(p.Y), p.Z);
                        var rot = MathF.Atan2(nt.Body.Position.Y - p.Y, nt.Body.Position.X - p.X);
                        if (p.FetusHasBrimstone)
                        {
                            BroadcastToAoiPlayers(
                                fTile,
                                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_brimstone_beam", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, fTile, nt.Body.Position, 0, 1.1f, 7, rot, "#E11D48"),
                                outbox);
                            ApplyDamage(owner, nt.Actor, Math.Max(6, (int)Math.Round(p.BaseDamage * 0.65)), DamageElement.Thermal, outbox, allowParry: false);
                        }
                        else if (p.FetusHasSpiritSword)
                        {
                            BroadcastToAoiPlayers(
                                nt.Body.Position,
                                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_moms_knife", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, fTile, nt.Body.Position, 0, 1.55f, 6, rot, "#67E8F9"),
                                outbox);
                            ApplyDamage(owner, nt.Actor, Math.Max(6, (int)Math.Round(p.BaseDamage * 0.60)), DamageElement.Astral, outbox, allowParry: false);
                        }
                        else if (p.FetusHasTech)
                        {
                            BroadcastToAoiPlayers(
                                fTile,
                                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_jacobs_lightning", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, fTile, nt.Body.Position, 0, 1.05f, 6, rot, "#38BDF8"),
                                outbox);
                            ApplyDamage(owner, nt.Actor, Math.Max(5, (int)Math.Round(p.BaseDamage * 0.50)), DamageElement.Voltaic, outbox, allowParry: false);
                        }
                    }
                }
            }

            // Bombas Dr. Fetus não colidem para sumir — rolam até o fim do pavio!
            if (p.IsDrFetusBomb)
                continue;

            // 2F. Colisão Real com Inimigos!
            var pTile = new TileCoord((int)MathF.Round(p.X), (int)MathF.Round(p.Y), p.Z);
            if (_grid.IsProtectionZone(pTile))
                continue;

            var hitDestroyed = false;
            var scanR = (int)MathF.Ceiling(p.HitRadiusTiles + 1.2f);
            var candidates = _aoi.QueryViewport(pTile, scanR, scanR);
            foreach (var cid in candidates)
            {
                if (cid == owner.EntityId) continue;
                if (!_actors.TryGetValue(cid, out var tgt) || tgt.Hp <= 0 || !CanActorOffensivelyTarget(owner, tgt)) continue;
                if (_grid.GetEntity(cid) is not { } tb || !tb.Position.IsSameFloor(pTile) || _grid.IsProtectionZone(tb.Position)) continue;

                var dx = tb.Position.X - p.X;
                var dy = tb.Position.Y - p.Y;
                var dist = MathF.Sqrt((dx * dx) + (dy * dy));
                if (dist > p.HitRadiusTiles + 0.58f)
                    continue;

                // Perfurantes / C Section / Tech X / Ludovico / Faca dão multi-ticks cadenciados no mesmo alvo!
                var repeatCooldownTicks = p.IsCSectionFetus ? 4UL
                    : p.IsLudovico ? 4UL
                    : p.IsTechXRing ? 5UL
                    : p.IsBoomerang ? 6UL
                    : 8UL;
                if (p.LastHitTickByTarget.TryGetValue(cid, out var lastHit) && CurrentTick - lastHit < repeatCooldownTicks)
                    continue;

                p.LastHitTickByTarget[cid] = CurrentTick;
                p.HasHitAnything = true;
                if (p.IsPrimaryTear && owner.PoraoDeadEyeStreak < 10)
                    owner.PoraoDeadEyeStreak++;

                // Escala real por distância (Proptosis / A Lump of Coal)!
                var hitDmg = p.BaseDamage;
                if (p.HasProptosis)
                {
                    var propMult = Math.Clamp(1.85f - (p.DistanceTraveled * 0.18f), 0.55f, 1.85f);
                    hitDmg = (int)Math.Round(hitDmg * propMult);
                    p.Scale = Math.Clamp(p.Scale * 0.96f, 0.65f, 2.2f);
                }
                if (p.HasLumpOfCoal)
                {
                    var coalMult = Math.Clamp(1.0f + (p.DistanceTraveled * 0.16f), 1.0f, 2.25f);
                    hitDmg = (int)Math.Round(hitDmg * coalMult);
                    p.Scale = Math.Clamp(p.Scale + 0.08f, 0.8f, 2.4f);
                }
                if (p.IsCSectionFetus)
                {
                    hitDmg = (int)Math.Round(hitDmg * (p.FetusHasKnife ? 0.82 : 0.55));
                }
                else if (p.IsTechXRing || p.IsLudovico)
                {
                    hitDmg = (int)Math.Round(hitDmg * 0.52);
                }
                hitDmg = Math.Max(5, hitDmg);

                var hpBefore = tgt.Hp;
                ApplyDamage(owner, tgt, hitDmg, p.Element, outbox, allowParry: false);

                // VFX compacto e limpo no impacto (com orçamento por tick evitando tempestade TCP/VFX sob dezenas de projéteis!)
                if (TryConsumeTickPoraoImpactVfxBudget(owner.EntityId))
                {
                    var impactAsset = (p.FetusHasKnife || p.VisualKind == PoraoPhysicsVisualKind.MomsKnife)
                        ? "vfx_porao_moms_knife"
                        : "vfx_porao_tear_splash";
                    var impactScale = Math.Clamp(p.Scale * 0.92f, 0.80f, 1.35f);
                    BroadcastToAoiPlayers(
                        tb.Position,
                        new SkillCinematicVfxPacket("porao_lagrimas_base", impactAsset, null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, pTile, tb.Position, 0, impactScale, 4, 0f, p.ColorHex),
                        outbox);
                }

                OnPoraoProjectileImpactPoint(owner, p, tb.Position, tgt, outbox);

                // Polyphemus Carry-Over: se abateu o alvo com dano excedente, continua voando com o restante!
                if (p.HasPolyphemusCarryOver && tgt.Hp <= 0 && hitDmg > hpBefore)
                {
                    p.BaseDamage = Math.Max(6, hitDmg - hpBefore);
                    continue;
                }

                // Rubber Cement: ricocheteia no inimigo em direção a outro inimigo!
                if (!p.Piercing && p.BouncesRemaining > 0)
                {
                    p.BouncesRemaining--;
                    p.Vx = -p.Vx;
                    p.Vy = -p.Vy;
                    break;
                }

                if (!p.Piercing)
                {
                    hitDestroyed = true;
                    break;
                }
            }

            if (hitDestroyed)
                _poraoProjectiles.RemoveAt(i);
        }

        // 2G. Interações entre projéteis em voo: Lachryphagy e Technology Zero (filtrados em O(N) + limite seguro sem O(N²)!)
        if (_poraoProjectiles.Count >= 2)
        {
            _lachryphagyIndicesBuffer.Clear();
            _techZeroIndicesBuffer.Clear();
            for (var i = 0; i < _poraoProjectiles.Count; i++)
            {
                var pr = _poraoProjectiles[i];
                if (pr.IsLachryphagy) _lachryphagyIndicesBuffer.Add(i);
                if (pr.HasTechZeroLink && _techZeroIndicesBuffer.Count < 40) _techZeroIndicesBuffer.Add(i);
            }

            if (_techZeroIndicesBuffer.Count >= 2 && (CurrentTick % 4UL == 0))
            {
                var zapsEmitted = 0;
                for (var ii = 0; ii < _techZeroIndicesBuffer.Count && zapsEmitted < 16; ii++)
                {
                    var a = _poraoProjectiles[_techZeroIndicesBuffer[ii]];
                    for (var jj = ii + 1; jj < _techZeroIndicesBuffer.Count && zapsEmitted < 16; jj++)
                    {
                        var b = _poraoProjectiles[_techZeroIndicesBuffer[jj]];
                        if (a.OwnerEntityId != b.OwnerEntityId || a.Z != b.Z) continue;
                        var dx = a.X - b.X;
                        var dy = a.Y - b.Y;
                        var d2 = (dx * dx) + (dy * dy);
                        if (d2 > 0.35f && d2 <= 13.0f && _actors.TryGetValue(a.OwnerEntityId, out var tzOwner))
                        {
                            var mid = new TileCoord((int)MathF.Round((a.X + b.X) * 0.5f), (int)MathF.Round((a.Y + b.Y) * 0.5f), a.Z);
                            if (!_grid.IsProtectionZone(mid))
                            {
                                var zapDmg = Math.Max(4, (int)Math.Round(a.BaseDamage * 0.32));
                                ApplyRadialSplashDamage(tzOwner, mid, 1, zapDmg, DamageElement.Voltaic, outbox);
                                zapsEmitted++;
                            }
                        }
                    }
                }
            }

            if (_lachryphagyIndicesBuffer.Count >= 2)
            {
                var lachBursts = new List<(LiveActorState Owner, SimulatedPoraoProjectile Source)>();
                var toRemove = new HashSet<int>();
                var maxChecks = Math.Min(_lachryphagyIndicesBuffer.Count, 48);
                for (var ii = maxChecks - 1; ii >= 0; ii--)
                {
                    var idxA = _lachryphagyIndicesBuffer[ii];
                    if (toRemove.Contains(idxA)) continue;
                    var a = _poraoProjectiles[idxA];
                    for (var jj = ii - 1; jj >= 0; jj--)
                    {
                        var idxB = _lachryphagyIndicesBuffer[jj];
                        if (toRemove.Contains(idxB)) continue;
                        var b = _poraoProjectiles[idxB];
                        if (a.OwnerEntityId != b.OwnerEntityId || a.Z != b.Z) continue;
                        var dx = a.X - b.X;
                        var dy = a.Y - b.Y;
                        if ((dx * dx) + (dy * dy) < 0.55f)
                        {
                            b.BaseDamage += (int)(a.BaseDamage * 0.65);
                            b.Scale = Math.Min(2.3f, b.Scale + 0.30f);
                            b.LachryphagyStacks += 1 + a.LachryphagyStacks;
                            toRemove.Add(idxA);
                            if (b.LachryphagyStacks >= 2 && _actors.TryGetValue(b.OwnerEntityId, out var lOwner))
                            {
                                lachBursts.Add((lOwner, b));
                                toRemove.Add(idxB);
                            }
                            break;
                        }
                    }
                }

                if (toRemove.Count > 0)
                {
                    for (var i = _poraoProjectiles.Count - 1; i >= 0; i--)
                    {
                        if (toRemove.Contains(i))
                            _poraoProjectiles.RemoveAt(i);
                    }
                }
                foreach (var (lOwner, src) in lachBursts)
                    SpawnRadialSplitProjectiles(lOwner, src, new TileCoord((int)MathF.Round(src.X), (int)MathF.Round(src.Y), src.Z), 8, 0, outbox);
            }
        }

        // 3. Simulação 20 Hz das Moscas Azuis (Guppy) e Aranhas Azuis (até 30 por jogador!)
        for (var i = _poraoSwarm.Count - 1; i >= 0; i--)
        {
            var m = _poraoSwarm[i];
            if (CurrentTick >= m.ExpiresAtTick || !_actors.TryGetValue(m.OwnerEntityId, out var owner) || owner.Hp <= 0)
            {
                _poraoSwarm.RemoveAt(i);
                continue;
            }
            if (_grid.GetEntity(owner.EntityId) is not { } ob || ob.Position.Z != m.Z)
            {
                _poraoSwarm.RemoveAt(i);
                continue;
            }

            var target = FindNearestHostileActor(owner, m.X, m.Y, m.Z, m.IsSpider ? 5.8f : 6.8f);
            if (target is { } tgt)
            {
                var dx = tgt.Body.Position.X - m.X;
                var dy = tgt.Body.Position.Y - m.Y;
                var dist = MathF.Sqrt((dx * dx) + (dy * dy));
                if (dist <= 0.65f)
                {
                    if (!_grid.IsProtectionZone(tgt.Body.Position))
                    {
                        ApplyDamage(owner, tgt.Actor, m.Damage, DamageElement.Astral, outbox, allowParry: false);
                        BroadcastToAoiPlayers(
                            tgt.Body.Position,
                            new SkillCinematicVfxPacket("porao_lagrimas_base", m.IsSpider ? "vfx_porao_spider_swarm" : "vfx_porao_guppy_fly", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, tgt.Body.Position, tgt.Body.Position, 0, 1.3f * m.Scale, 6),
                            outbox);
                    }
                    _poraoSwarm.RemoveAt(i);
                    continue;
                }
                var spd = m.IsSpider ? 7.6f : 8.4f;
                var jitter = m.IsSpider ? (float)((_rng.NextDouble01() - 0.5) * 1.4) : 0f;
                m.Vx = ((dx / dist) * spd) + jitter;
                m.Vy = ((dy / dist) * spd) - jitter;
                m.X += m.Vx * dt;
                m.Y += m.Vy * dt;
            }
            else
            {
                // Sem inimigo por perto: moscas orbitam o jogador suavemente; aranhas rondam perto dele!
                m.OrbitAngle += (m.IsSpider ? 2.1f : 4.2f) * dt;
                var rad = m.IsSpider ? 1.25f : 1.05f;
                var gx = ob.Position.X + (MathF.Cos(m.OrbitAngle) * rad);
                var gy = ob.Position.Y + (MathF.Sin(m.OrbitAngle) * rad);
                m.Vx = (gx - m.X) * 5.0f;
                m.Vy = (gy - m.Y) * 5.0f;
                m.X += m.Vx * dt;
                m.Y += m.Vy * dt;
            }
        }

        // 4. Simulação 20 Hz das Poças de Creep no Chão!
        for (var i = _poraoCreeps.Count - 1; i >= 0; i--)
        {
            var cr = _poraoCreeps[i];
            if (CurrentTick >= cr.ExpiresAtTick || !_actors.TryGetValue(cr.OwnerEntityId, out var owner) || owner.Hp <= 0)
            {
                _poraoCreeps.RemoveAt(i);
                continue;
            }
            if (CurrentTick < cr.NextDamageTick)
                continue;

            cr.NextDamageTick = CurrentTick + 8UL; // a cada 400ms
            if (_grid.IsProtectionZone(cr.Tile))
                continue;

            var victims = new List<LiveActorState>();
            CollectTargetsInTiles(owner, [cr.Tile], isOffensive: true, victims);
            foreach (var v in victims.Where(v => v.EntityId != owner.EntityId && v.Hp > 0))
            {
                var elem = cr.Kind switch
                {
                    PoraoCreepKind.AcidGreen or PoraoCreepKind.LemonYellow => DamageElement.Corrosive,
                    PoraoCreepKind.IceFreeze => DamageElement.Cryo,
                    PoraoCreepKind.HolyLight => DamageElement.Astral,
                    _ => DamageElement.Physical
                };
                ApplyDamage(owner, v, cr.PerTickDamage, elem, outbox, allowParry: false);
                if (cr.Kind is PoraoCreepKind.TarSlow or PoraoCreepKind.IceFreeze)
                {
                    v.ActiveSpeedEffectMultiplier = Math.Min(v.ActiveSpeedEffectMultiplier, 0.55);
                    v.ActiveSpeedEffectUntilTick = Math.Max(v.ActiveSpeedEffectUntilTick, CurrentTick + 20UL);
                }
            }
        }

        // 5. Broadcast 20 Hz via PhysicsWorldEntitiesSyncPacket (0xAA) para jogadores humanos no AOI!
        BroadcastPhysicsEntitiesSnapshot(outbox);
    }

    private void StepLinearProjectileWithWalls(
        LiveActorState owner,
        SimulatedPoraoProjectile p,
        float dt,
        out bool destroyOnWall,
        List<OutboundEnvelope> outbox)
    {
        destroyOnWall = false;
        var nextX = p.X + (p.Vx * dt);
        var nextY = p.Y + (p.Vy * dt);
        var stepDist = MathF.Sqrt(((nextX - p.X) * (nextX - p.X)) + ((nextY - p.Y) * (nextY - p.Y)));

        if (!p.Spectral)
        {
            var nextTile = new TileCoord((int)MathF.Round(nextX), (int)MathF.Round(nextY), p.Z);
            if (_grid.BlocksProjectiles(nextTile))
            {
                if (p.BouncesRemaining > 0)
                {
                    p.BouncesRemaining--;
                    var testX = new TileCoord((int)MathF.Round(nextX), (int)MathF.Round(p.Y), p.Z);
                    var testY = new TileCoord((int)MathF.Round(p.X), (int)MathF.Round(nextY), p.Z);
                    if (_grid.BlocksProjectiles(testX)) p.Vx = -p.Vx;
                    if (_grid.BlocksProjectiles(testY)) p.Vy = -p.Vy;
                    if (!_grid.BlocksProjectiles(testX) && !_grid.BlocksProjectiles(testY)) { p.Vx = -p.Vx; p.Vy = -p.Vy; }
                    return;
                }
                destroyOnWall = true;
                return;
            }
        }

        p.X = nextX;
        p.Y = nextY;
        p.DistanceTraveled += stepDist;
    }

    private void OnPoraoProjectileExpired(LiveActorState owner, SimulatedPoraoProjectile p, List<OutboundEnvelope> outbox)
    {
        var tile = new TileCoord((int)MathF.Round(p.X), (int)MathF.Round(p.Y), p.Z);

        // Dead Eye: reseta streak se uma lágrima principal expirou sem acertar nada!
        if (p.IsPrimaryTear && !p.HasHitAnything)
            owner.PoraoDeadEyeStreak = 0;

        if (p.IsDrFetusBomb)
        {
            DetonatePoraoBomb(owner, tile, p.BaseDamage, Math.Max(2, p.ExplosiveRadiusSqm), p.BombSynergy, outbox);
            return;
        }

        if (p.IsEpicFetusReticle)
        {
            BroadcastToAoiPlayers(
                tile,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_holy_light_beam", null, VfxAnchorMode.SkyToGround, VfxBlendMode.Additive, tile, tile, 0, 2.5f, 10, 0f, "#F97316"),
                outbox);
            DetonatePoraoBomb(owner, tile, (int)Math.Round(p.BaseDamage * 1.65), Math.Max(2, p.ExplosiveRadiusSqm), p.BombSynergy, outbox);
            return;
        }

        // Haemolacria / Ipecac / Lachryphagy estouram no fim do arco mesmo sem acertar diretamente!
        if (p.SplitCount > 0 && p.SplitGeneration == 0 && (p.VisualKind == PoraoPhysicsVisualKind.HaemoBlob || p.IsLachryphagy))
            SpawnRadialSplitProjectiles(owner, p, tile, p.SplitCount, p.SplitPattern, outbox);
        if (p.VisualKind == PoraoPhysicsVisualKind.IpecacGlob)
            DetonatePoraoBomb(owner, tile, p.BaseDamage, Math.Max(2, p.ExplosiveRadiusSqm), p.BombSynergy, outbox);
    }

    private void OnPoraoProjectileImpactPoint(
        LiveActorState owner,
        SimulatedPoraoProjectile p,
        TileCoord tile,
        LiveActorState? hitTarget,
        List<OutboundEnvelope> outbox)
    {
        var content = _contentStore.Current;
        var prof = GetTickCachedPoraoProfile(owner, content);

        // 1. Creep no impacto (Mysterious Liquid, Ipecac, Holy Water, etc.)
        if (p.CreepOnHit != PoraoCreepKind.None)
            SpawnPoraoGroundCreep(owner, tile, p.CreepOnHit, Math.Max(5, (int)Math.Round(p.BaseDamage * 0.25)), 75UL);

        // 2. Divisão física em sub-projéteis reais (Haemolacria, Cricket's Body, The Parasite, Compound Fracture)!
        if (p.SplitCount > 0 && p.SplitGeneration == 0)
        {
            // Sinergia icônica: Haemolacria + Brimstone estoura em 4 feixes carmesim radiais!
            if (p.VisualKind == PoraoPhysicsVisualKind.HaemoBlob && prof.HasBrimstone)
            {
                FireCardinalBrimstoneCross(owner, tile, Math.Max(8, (int)Math.Round(p.BaseDamage * 0.65)), outbox);
            }
            else
            {
                SpawnRadialSplitProjectiles(owner, p, tile, p.SplitCount, p.SplitPattern, outbox);
            }
            p.SplitCount = 0; // estoura 1 vez por projétil
        }

        // 3. Explosão (Ipecac / Fire Mind / Explosivo / Mucormycosis) + sinergias de bomba!
        // Somente projéteis primários (SplitGeneration == 0) detonam e limpam ExplosiveRadius/BombSynergy
        // após a explosão, impedindo reação em cadeia exponencial com Piercing + SadBombs!
        if (p.ExplosiveRadiusSqm > 0 && p.SplitGeneration == 0 && !p.IsDrFetusBomb)
        {
            var bombRadius = p.ExplosiveRadiusSqm;
            var bombSynergy = p.BombSynergy;
            p.ExplosiveRadiusSqm = 0;
            p.BombSynergy = PoraoBombSynergy.None;
            DetonatePoraoBomb(owner, tile, Math.Max(8, (int)Math.Round(p.BaseDamage * 0.60)), bombRadius, bombSynergy, outbox);
        }

        // 4. Sinergias on-hit (Jacob's Ladder, Holy Light, Freeze/Poison/Burn/Fear/Midas, Guppy Flies & Spiders REAIS, TMTRAINER Procedural)!
        if (hitTarget is not null && _grid.GetEntity(hitTarget.EntityId) is { } tb)
        {
            if (p.MidasOnHit && _rng.NextDouble01() < 0.22)
            {
                ApplyAnimeStun(hitTarget, 1200, owner);
                BroadcastToAoiPlayers(tb.Position, new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_godhead_aura", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, tb.Position, tb.Position, 0, 1.5f, 8, 0f, "#FACC15"), outbox);
            }

            // Moscas Azuis Guppy & Aranhas REAIS (em vez de dano invisível instantâneo!)
            if (p.BlueFliesOnHit && _rng.NextDouble01() < 0.42)
                SpawnPoraoSwarmMinion(owner, tile, isSpider: false, p.BaseDamage, prof.HasHiveMind);
            if (p.SpidersOnHit && _rng.NextDouble01() < 0.36)
                SpawnPoraoSwarmMinion(owner, tile, isSpider: true, p.BaseDamage, prof.HasHiveMind);

            ApplyPoraoOnHitSynergies(
                owner, hitTarget, tb, p.BaseDamage,
                explosiveRadiusSqm: 0, // já tratado acima via DetonatePoraoBomb!
                p.ChainLightning, p.HolyLightChance, p.PoisonOnHit, p.BurnOnHit, p.FreezeOnHit, p.FearOnHit,
                blueFlies: false, spiders: false, // agora são moscas/aranhas físicas vivas acima!
                p.SplitGeneration == 0 && p.HasTmTrainerGlitch, outbox);
        }
    }

    private void SpawnRadialSplitProjectiles(
        LiveActorState owner,
        SimulatedPoraoProjectile parent,
        TileCoord origin,
        int count,
        byte pattern,
        List<OutboundEnvelope> outbox)
    {
        var content = _contentStore.Current;
        var prof = GetTickCachedPoraoProfile(owner, content);
        var baseAng = MathF.Atan2(parent.Vy, parent.Vx);
        var subDmg = Math.Max(5, (int)Math.Round(parent.BaseDamage * 0.52));

        var angles = new List<float>(count);
        if (pattern == 2) // The Parasite: 2 perpendiculares
        {
            angles.Add(baseAng + (MathF.PI * 0.5f));
            angles.Add(baseAng - (MathF.PI * 0.5f));
        }
        else if (pattern == 1) // Cricket's Body: 4 diagonais
        {
            for (var k = 0; k < 4; k++)
                angles.Add((MathF.PI * 0.25f) + (k * MathF.PI * 0.5f));
        }
        else
        {
            var n = Math.Clamp(count, 2, 8);
            for (var k = 0; k < n; k++)
                angles.Add(baseAng + (k * (MathF.PI * 2f / n)));
        }

        foreach (var ang in angles)
        {
            var child = CreatePoraoProjectileFromProfile(owner, prof, origin.X, origin.Y, origin.Z, MathF.Cos(ang), MathF.Sin(ang), subDmg, parent.Element, parent.ColorHex, isPrimaryTear: false, splitGen: 1);
            child.IsCSectionFetus = false;
            child.IsDrFetusBomb = false;
            child.IsTechXRing = false;
            child.ExplosiveRadiusSqm = 0;
            child.BombSynergy = PoraoBombSynergy.None;
            child.SplitCount = 0;
            child.VisualKind = pattern == 3 ? PoraoPhysicsVisualKind.BoneShard : PoraoPhysicsVisualKind.Tear;
            child.MaxRangeTiles = 4.2f;
            child.ExpiresAtTick = CurrentTick + 14UL;
            AddPoraoProjectileWithCap(child);
        }
    }

    private void DetonatePoraoBomb(
        LiveActorState owner,
        TileCoord center,
        int blastDmg,
        int radiusSqm,
        PoraoBombSynergy synergy,
        List<OutboundEnvelope> outbox)
    {
        if (_grid.IsProtectionZone(center))
            return;

        var content = _contentStore.Current;
        var prof = GetTickCachedPoraoProfile(owner, content);
        var r = ScaleAreaRadius(owner, radiusSqm, maxRadius: 4);
        var tiles = ActiveSpatialDomain.GetCircularAreaTiles(center, r);

        if (TryConsumeTickPoraoImpactVfxBudget(owner.EntityId, maxPerTick: 20))
        {
            BroadcastToAoiPlayers(
                center,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_ipecac_explosion", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, center, center, 0, Math.Clamp((r * 2.2f) + 0.8f, 2.4f, 6.2f), 10),
                outbox);
        }

        var victims = new List<LiveActorState>();
        CollectTargetsInTiles(owner, tiles, isOffensive: true, victims);
        foreach (var v in victims.Where(v => v.EntityId != owner.EntityId && v.Hp > 0))
        {
            ApplyDamage(owner, v, blastDmg, DamageElement.Thermal, outbox, allowParry: false);
            if (synergy == PoraoBombSynergy.ButtBombs)
                ApplyAnimeStun(v, 1000, owner);
            else if (synergy == PoraoBombSynergy.HotBombs)
                v.ActiveDots.Add(new PeriodicDotInstance(owner.EntityId, Math.Max(6, blastDmg / 4), DamageElement.Thermal, 20, CurrentTick + 20UL, CurrentTick + 60UL));
            else if (synergy == PoraoBombSynergy.PoisonBombs)
                v.ActiveDots.Add(new PeriodicDotInstance(owner.EntityId, Math.Max(6, blastDmg / 4), DamageElement.Corrosive, 20, CurrentTick + 20UL, CurrentTick + 60UL));
        }

        // Pyromaniac: explosões curam o jogador!
        if (prof.HasPyromaniac && _grid.GetEntity(owner.EntityId) is { } ob)
        {
            var heal = Math.Max(12, (int)Math.Round(owner.MaxHp * 0.03));
            owner.Hp = Math.Min(owner.MaxHp, owner.Hp + heal);
            BroadcastToAoiPlayers(ob.Position, new CombatHitEventPacket(owner.EntityId, owner.EntityId, ob.Position, heal, IsHeal: true, IsCritical: false, (byte)DamageElement.Thermal, owner.Hp, owner.MaxHp), outbox);
        }

        // Sinergias icônicas de bombas! (Filhos SEMPRE limpam ExplosiveRadius/BombSynergy/SplitCount para evitar reação exponencial!)
        if (synergy == PoraoBombSynergy.SadBombs)
        {
            for (var k = 0; k < 8; k++)
            {
                var ang = k * (MathF.PI * 0.25f);
                var tear = CreatePoraoProjectileFromProfile(owner, prof, center.X, center.Y, center.Z, MathF.Cos(ang), MathF.Sin(ang), Math.Max(6, (int)(blastDmg * 0.55)), DamageElement.Astral, prof.TearColorHex, isPrimaryTear: false, splitGen: 1);
                tear.IsDrFetusBomb = false;
                tear.IsCSectionFetus = false;
                tear.IsTechXRing = false;
                tear.ExplosiveRadiusSqm = 0;
                tear.BombSynergy = PoraoBombSynergy.None;
                tear.SplitCount = 0;
                tear.VisualKind = PoraoPhysicsVisualKind.Tear;
                tear.MaxRangeTiles = 4.5f;
                tear.ExpiresAtTick = CurrentTick + 14UL;
                AddPoraoProjectileWithCap(tear);
            }
        }
        else if (synergy == PoraoBombSynergy.BrimstoneBombs)
        {
            FireCardinalBrimstoneCross(owner, center, Math.Max(10, (int)(blastDmg * 0.85)), outbox);
        }
        else if (synergy == PoraoBombSynergy.ScatterBombs)
        {
            for (var k = 0; k < 3; k++)
            {
                var ang = (float)(_rng.NextDouble01() * Math.PI * 2.0);
                var mini = CreatePoraoProjectileFromProfile(owner, prof, center.X, center.Y, center.Z, MathF.Cos(ang), MathF.Sin(ang), Math.Max(8, (int)(blastDmg * 0.48)), DamageElement.Thermal, "#475569", isPrimaryTear: false, splitGen: 1);
                mini.IsDrFetusBomb = true;
                mini.VisualKind = PoraoPhysicsVisualKind.DrFetusBomb;
                mini.BombSynergy = PoraoBombSynergy.None; // evita loop infinito
                mini.SplitCount = 0;
                mini.Scale = 0.78f;
                mini.ExpiresAtTick = CurrentTick + 14UL;
                AddPoraoProjectileWithCap(mini);
            }
        }
        else if (synergy == PoraoBombSynergy.PoisonBombs)
        {
            SpawnPoraoGroundCreep(owner, center, PoraoCreepKind.AcidGreen, Math.Max(6, blastDmg / 5), 80UL);
        }
        else if (synergy == PoraoBombSynergy.GlitterBombs && _rng.NextDouble01() < 0.35)
        {
            var heal = Math.Max(10, (int)(owner.MaxHp * 0.03));
            owner.Hp = Math.Min(owner.MaxHp, owner.Hp + heal);
        }
    }

    private void FireCardinalBrimstoneCross(LiveActorState owner, TileCoord center, int beamDmg, List<OutboundEnvelope> outbox)
    {
        (int Dx, int Dy)[] dirs = [(1, 0), (-1, 0), (0, 1), (0, -1)];
        foreach (var (dx, dy) in dirs)
        {
            var tiles = new List<TileCoord>(6);
            var end = center;
            for (var s = 1; s <= 5; s++)
            {
                end = new TileCoord(center.X + (dx * s), center.Y + (dy * s), center.Z);
                tiles.Add(end);
            }
            var rot = MathF.Atan2(dy, dx);
            BroadcastToAoiPlayers(
                center,
                new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_brimstone_beam", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, center, end, 0, 1.35f, 9, rot, "#E11D48"),
                outbox);
            var victims = new List<LiveActorState>();
            CollectTargetsInTiles(owner, tiles, isOffensive: true, victims);
            foreach (var v in victims.Where(v => v.EntityId != owner.EntityId && v.Hp > 0))
                ApplyDamage(owner, v, beamDmg, DamageElement.Thermal, outbox, allowParry: false);
        }
    }

    private void TriggerPeriodicPoraoActives(
        LiveActorState actor,
        SpatialEntityBody aBody,
        PoraoTearSynergyProfile prof,
        ImmutableWorldContent content,
        List<OutboundEnvelope> outbox)
    {
        var baseDmg = Math.Max(12, (int)Math.Round((actor.BaseAttackPower + prof.DamageFlat) * prof.DamageMultiplier));
        foreach (var act in prof.PeriodicActivesSafe.Take(3))
        {
            switch (act)
            {
                case PoraoPeriodicActiveKind.TammysHead:
                {
                    // Dispara 10 lágrimas radiais copiando TODAS as sinergias (C Section, Tech X, Brimstone, etc.)!
                    if (prof.HasBrimstone && !prof.HasCSection && !prof.HasTechX)
                    {
                        FireCardinalBrimstoneCross(actor, aBody.Position, (int)(baseDmg * 1.15), outbox);
                    }
                    else
                    {
                        for (var k = 0; k < 10; k++)
                        {
                            var ang = k * (MathF.PI * 2f / 10f);
                            var p = CreatePoraoProjectileFromProfile(actor, prof, aBody.Position.X, aBody.Position.Y, aBody.Position.Z, MathF.Cos(ang), MathF.Sin(ang), (int)(baseDmg * 0.85), DamageElement.Astral, prof.TearColorHex, isPrimaryTear: false, splitGen: 0);
                            AddPoraoProjectileWithCap(p);
                        }
                    }
                    break;
                }
                case PoraoPeriodicActiveKind.GuppysHead:
                    for (var f = 0; f < 3; f++)
                        SpawnPoraoSwarmMinion(actor, aBody.Position, isSpider: false, baseDmg, prof.HasHiveMind);
                    break;
                case PoraoPeriodicActiveKind.BoxOfSpiders:
                    for (var f = 0; f < 3; f++)
                        SpawnPoraoSwarmMinion(actor, aBody.Position, isSpider: true, baseDmg, prof.HasHiveMind);
                    break;
                case PoraoPeriodicActiveKind.BookOfBelial:
                    actor.PoraoDamageBoostMult = Math.Max(actor.PoraoDamageBoostMult, 1.30);
                    actor.PoraoDamageBoostUntilTick = Math.Max(actor.PoraoDamageBoostUntilTick, CurrentTick + 100UL);
                    BroadcastToAoiPlayers(aBody.Position, new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_brimstone_beam", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, aBody.Position, aBody.Position, actor.EntityId, 1.6f, 8, 0f, "#DC2626"), outbox);
                    break;
                case PoraoPeriodicActiveKind.MegaMush:
                    actor.PoraoDamageBoostMult = Math.Max(actor.PoraoDamageBoostMult, 1.48);
                    actor.PoraoDamageBoostUntilTick = Math.Max(actor.PoraoDamageBoostUntilTick, CurrentTick + 100UL);
                    BroadcastToAoiPlayers(aBody.Position, new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_godhead_aura", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, aBody.Position, aBody.Position, actor.EntityId, 2.3f, 10, 0f, "#FB7185"), outbox);
                    break;
                case PoraoPeriodicActiveKind.BookOfShadows:
                    actor.PoraoInvulnerableUntilTick = Math.Max(actor.PoraoInvulnerableUntilTick, CurrentTick + 60UL);
                    BroadcastToAoiPlayers(aBody.Position, new SkillCinematicVfxPacket("porao_manto_transformacoes", "vfx_porao_holy_mantle", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, aBody.Position, aBody.Position, actor.EntityId, 2.1f, 12), outbox);
                    break;
                case PoraoPeriodicActiveKind.MegaBlast:
                case PoraoPeriodicActiveKind.ShoopDaWhoop:
                {
                    var tgt = FindNearestHostileActor(actor, aBody.Position.X, aBody.Position.Y, aBody.Position.Z, 8.0f);
                    if (tgt is { } nt)
                    {
                        var rot = MathF.Atan2(nt.Body.Position.Y - aBody.Position.Y, nt.Body.Position.X - aBody.Position.X);
                        var isMega = act == PoraoPeriodicActiveKind.MegaBlast;
                        BroadcastToAoiPlayers(aBody.Position, new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_brimstone_beam", null, VfxAnchorMode.DirectionalBeam, VfxBlendMode.Additive, aBody.Position, nt.Body.Position, 0, isMega ? 2.4f : 1.5f, 12, rot, "#E11D48"), outbox);
                        ApplyDamage(actor, nt.Actor, (int)(baseDmg * (isMega ? 1.85 : 1.25)), DamageElement.Thermal, outbox, allowParry: false);
                    }
                    break;
                }
                case PoraoPeriodicActiveKind.CrackTheSky:
                {
                    var enemies = _aoi.QueryViewport(aBody.Position, 6, 6)
                        .Select(id => _actors.GetValueOrDefault(id))
                        .Where(a => a is not null && a.Hp > 0 && CanActorOffensivelyTarget(actor, a))
                        .Take(4)
                        .ToList();
                    foreach (var e in enemies)
                    {
                        if (_grid.GetEntity(e!.EntityId) is { } eb && !_grid.IsProtectionZone(eb.Position))
                        {
                            BroadcastToAoiPlayers(eb.Position, new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_holy_light_beam", null, VfxAnchorMode.SkyToGround, VfxBlendMode.Additive, eb.Position, eb.Position, 0, 2.2f, 10), outbox);
                            ApplyDamage(actor, e, (int)(baseDmg * 1.1), DamageElement.Astral, outbox, allowParry: false);
                        }
                    }
                    break;
                }
                case PoraoPeriodicActiveKind.YumHeart:
                case PoraoPeriodicActiveKind.BookOfRevelations:
                {
                    if (actor.Hp < actor.MaxHp)
                    {
                        var heal = Math.Max(18, (int)Math.Round(actor.MaxHp * 0.08));
                        actor.Hp = Math.Min(actor.MaxHp, actor.Hp + heal);
                        BroadcastToAoiPlayers(aBody.Position, new CombatHitEventPacket(actor.EntityId, actor.EntityId, aBody.Position, heal, IsHeal: true, IsCritical: false, (byte)DamageElement.Astral, actor.Hp, actor.MaxHp), outbox);
                    }
                    break;
                }
                case PoraoPeriodicActiveKind.Necronomicon:
                    BroadcastToAoiPlayers(aBody.Position, new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_techx_ring", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, aBody.Position, aBody.Position, 0, 5.2f, 10, 0f, "#581C87"), outbox);
                    ApplyRadialSplashDamage(actor, aBody.Position, 4, (int)(baseDmg * 1.15), DamageElement.Astral, outbox);
                    break;
                case PoraoPeriodicActiveKind.LemonMishap:
                    foreach (var t in ActiveSpatialDomain.GetCircularAreaTiles(aBody.Position, 2))
                        SpawnPoraoGroundCreep(actor, t, PoraoCreepKind.LemonYellow, Math.Max(8, (int)(baseDmg * 0.45)), 80UL);
                    break;
                case PoraoPeriodicActiveKind.FartCloud:
                    BroadcastToAoiPlayers(aBody.Position, new SkillCinematicVfxPacket("porao_lagrimas_base", "vfx_porao_ipecac_explosion", null, VfxAnchorMode.CenterpieceWorld, VfxBlendMode.Additive, aBody.Position, aBody.Position, 0, 3.2f, 8), outbox);
                    ApplyRadialSplashDamage(actor, aBody.Position, 2, (int)(baseDmg * 0.85), DamageElement.Corrosive, outbox);
                    break;
                case PoraoPeriodicActiveKind.BobRottenHead:
                case PoraoPeriodicActiveKind.GlassCannon:
                case PoraoPeriodicActiveKind.MonstrosTooth:
                {
                    var tgt = FindNearestHostileActor(actor, aBody.Position.X, aBody.Position.Y, aBody.Position.Z, 7.0f);
                    if (tgt is { } nt)
                    {
                        var dx = nt.Body.Position.X - aBody.Position.X;
                        var dy = nt.Body.Position.Y - aBody.Position.Y;
                        var p = CreatePoraoProjectileFromProfile(actor, prof, aBody.Position.X, aBody.Position.Y, aBody.Position.Z, dx, dy, (int)(baseDmg * 1.65), DamageElement.Corrosive, "#84CC16", isPrimaryTear: false);
                        if (act == PoraoPeriodicActiveKind.BobRottenHead) { p.VisualKind = PoraoPhysicsVisualKind.IpecacGlob; p.ExplosiveRadiusSqm = 2; }
                        else { p.Scale = 2.0f; p.Piercing = true; }
                        AddPoraoProjectileWithCap(p);
                    }
                    break;
                }
            }
        }
    }

    private void SyncPoraoExtraLivesFromRelics(LiveActorState actor, ImmutableWorldContent content)
    {
        var totalFromRelics = 0;
        foreach (var sl in actor.PoraoRelics)
        {
            if (!content.PoraoRelics.TryGetValue(sl.RelicId, out var r)) continue;
            if (r.SpecialRule == PoraoSpecialRule.ExtraLifeDeadCat) totalFromRelics += 9;
            else if (r.SpecialRule == PoraoSpecialRule.ExtraLife1Up) totalFromRelics += 1;
        }
        if (totalFromRelics > actor.PoraoLastTrackedExtraLifeItems)
            actor.PoraoExtraLivesRemaining += (totalFromRelics - actor.PoraoLastTrackedExtraLifeItems);
        actor.PoraoLastTrackedExtraLifeItems = totalFromRelics;
    }

    /// <summary>
    /// Vidas Extras de Isaac (Dead Cat 9 vidas, 1Up!, Lazarus' Rags, Inner Child, Guppy's Collar 50%):
    /// intercepta golpe letal salvando o personagem sem morrer e sem roletar as 20 relíquias!
    /// </summary>
    public bool TryConsumePoraoExtraLifeOnLethal(LiveActorState victim, ImmutableWorldContent content, List<OutboundEnvelope> outbox)
    {
        if (!IsHumanPlayer(victim))
            return false;

        SyncPoraoExtraLivesFromRelics(victim, content);
        var prof = ComputePoraoSynergyProfile(victim, content);

        var saved = false;
        var reason = string.Empty;
        if (victim.PoraoExtraLivesRemaining > 0)
        {
            victim.PoraoExtraLivesRemaining--;
            saved = true;
            reason = $"Vida Extra ativada ({victim.PoraoExtraLivesRemaining} restante(s))! Suas reliquias foram preservadas!";
        }
        else if (prof.HasGuppysCollar && _rng.NextDouble01() < 0.50)
        {
            saved = true;
            reason = "Coleira Felina (50%): voce desafiou a morte e sobreviveu mantendo todas as reliquias!";
        }

        if (!saved)
            return false;

        victim.Hp = Math.Max(1, (int)Math.Round(victim.MaxHp * 0.65));
        victim.PoraoInvulnerableUntilTick = CurrentTick + 40UL; // 2s de invulnerabilidade!
        if (_grid.GetEntity(victim.EntityId) is { } vb)
        {
            BroadcastToAoiPlayers(
                vb.Position,
                new SkillCinematicVfxPacket("porao_manto_transformacoes", "vfx_porao_holy_mantle", null, VfxAnchorMode.AttachedToActor, VfxBlendMode.Additive, vb.Position, vb.Position, victim.EntityId, 2.5f, 14),
                outbox);
            BroadcastToAoiPlayers(
                vb.Position,
                new CombatHitEventPacket(victim.EntityId, victim.EntityId, vb.Position, victim.Hp, IsHeal: true, IsCritical: false, (byte)DamageElement.Astral, victim.Hp, victim.MaxHp),
                outbox);
        }
        outbox.Add(new OutboundEnvelope(victim.EntityId, new SystemLogMessagePacket(0, reason)));
        return true;
    }

    private void ApplyRadialSplashDamage(LiveActorState owner, TileCoord center, int radiusSqm, int dmg, DamageElement elem, List<OutboundEnvelope> outbox)
    {
        var tiles = ActiveSpatialDomain.GetCircularAreaTiles(center, radiusSqm);
        var victims = new List<LiveActorState>();
        CollectTargetsInTiles(owner, tiles, isOffensive: true, victims);
        foreach (var v in victims.Where(v => v.EntityId != owner.EntityId && v.Hp > 0))
            ApplyDamage(owner, v, dmg, elem, outbox, allowParry: false);
    }

    private (float X, float Y)? FindNearestHostileWorldPos(LiveActorState owner, float x, float y, sbyte z, float radiusTiles, bool preferLocked)
    {
        if (preferLocked && owner.LockedTargetEntityId != 0 &&
            _actors.TryGetValue(owner.LockedTargetEntityId, out var lt) && lt.Hp > 0 &&
            CanActorOffensivelyTarget(owner, lt) &&
            _grid.GetEntity(lt.EntityId) is { } ltb && ltb.Position.Z == z && !_grid.IsProtectionZone(ltb.Position))
        {
            var dx = ltb.Position.X - x;
            var dy = ltb.Position.Y - y;
            if ((dx * dx) + (dy * dy) <= (radiusTiles + 2.0f) * (radiusTiles + 2.0f))
                return (ltb.Position.X, ltb.Position.Y);
        }

        var nearest = FindNearestHostileActor(owner, x, y, z, radiusTiles);
        return nearest is { } n ? (n.Body.Position.X, n.Body.Position.Y) : null;
    }

    private (LiveActorState Actor, SpatialEntityBody Body)? FindNearestHostileActor(LiveActorState owner, float x, float y, sbyte z, float radiusTiles)
    {
        var cTile = new TileCoord((int)MathF.Round(x), (int)MathF.Round(y), z);
        var scan = (int)MathF.Ceiling(radiusTiles);
        LiveActorState? bestA = null;
        SpatialEntityBody? bestB = null;
        var bestD2 = radiusTiles * radiusTiles;
        foreach (var id in _aoi.QueryViewport(cTile, scan, scan))
        {
            if (id == owner.EntityId) continue;
            if (!_actors.TryGetValue(id, out var a) || a.Hp <= 0 || !CanActorOffensivelyTarget(owner, a)) continue;
            if (_grid.GetEntity(id) is not { } b || b.Position.Z != z || _grid.IsProtectionZone(b.Position)) continue;
            var dx = b.Position.X - x;
            var dy = b.Position.Y - y;
            var d2 = (dx * dx) + (dy * dy);
            if (d2 <= bestD2)
            {
                bestD2 = d2;
                bestA = a;
                bestB = b;
            }
        }
        return bestA is not null && bestB is not null ? (bestA, bestB) : null;
    }

    private void BroadcastPhysicsEntitiesSnapshot(List<OutboundEnvelope> outbox)
    {
        var anyWorldEntities = _poraoProjectiles.Count > 0 || _poraoSwarm.Count > 0 || _poraoCreeps.Count > 0;
        for (var vi = 0; vi < _humanPlayerActors.Count; vi++)
        {
            var viewer = _humanPlayerActors[vi];
            if (_grid.GetEntity(viewer.EntityId) is not { } vb)
                continue;

            if (!anyWorldEntities)
            {
                if (viewer.HadPhysicsEntitiesSyncedLastTick)
                {
                    viewer.HadPhysicsEntitiesSyncedLastTick = false;
                    outbox.Add(new OutboundEnvelope(viewer.EntityId, new PhysicsWorldEntitiesSyncPacket([], [])));
                }
                continue;
            }

            var projEntries = new List<PhysicsProjectileWireEntry>(64);
            for (var i = 0; i < _poraoProjectiles.Count && projEntries.Count < 1100; i++)
            {
                var p = _poraoProjectiles[i];
                if (p.Z != vb.Position.Z) continue;
                if (MathF.Abs(p.X - vb.Position.X) > 14f || MathF.Abs(p.Y - vb.Position.Y) > 11f) continue;

                var flags = PoraoPhysicsVisualFlags.None;
                if (p.HasGodheadAura) flags |= PoraoPhysicsVisualFlags.HasGodheadHalo;
                if (p.HasTechZeroLink) flags |= PoraoPhysicsVisualFlags.HasTechZeroLink;
                if (p.Homing) flags |= PoraoPhysicsVisualFlags.IsHoming;
                if (p.HasTmTrainerGlitch) flags |= PoraoPhysicsVisualFlags.IsGlitched;
                if (p.IsDrFetusBomb && p.ExpiresAtTick > CurrentTick && (p.ExpiresAtTick - CurrentTick) <= 8UL)
                    flags |= PoraoPhysicsVisualFlags.IsFlashingFuse;
                if (p.Spectral) flags |= PoraoPhysicsVisualFlags.IsSpectral;

                projEntries.Add(new PhysicsProjectileWireEntry(
                    p.ProjId, (byte)p.VisualKind, p.X, p.Y, (sbyte)p.Z, p.Vx, p.Vy, p.Scale, p.ColorRgba, (byte)flags));
            }

            for (var i = 0; i < _poraoSwarm.Count && projEntries.Count < 1200; i++)
            {
                var m = _poraoSwarm[i];
                if (m.Z != vb.Position.Z) continue;
                if (MathF.Abs(m.X - vb.Position.X) > 14f || MathF.Abs(m.Y - vb.Position.Y) > 11f) continue;
                projEntries.Add(new PhysicsProjectileWireEntry(
                    m.ProjId,
                    (byte)(m.IsSpider ? PoraoPhysicsVisualKind.BlueSpider : PoraoPhysicsVisualKind.BlueFly),
                    m.X, m.Y, (sbyte)m.Z, m.Vx, m.Vy, m.Scale,
                    m.IsSpider ? 0x60A5FAFFu : 0x38BDF8FFu,
                    0));
            }

            var creepEntries = new List<GroundCreepWireEntry>(32);
            for (var i = 0; i < _poraoCreeps.Count && creepEntries.Count < 256; i++)
            {
                var c = _poraoCreeps[i];
                if (c.Tile.Z != vb.Position.Z) continue;
                if (Math.Abs(c.Tile.X - vb.Position.X) > 14 || Math.Abs(c.Tile.Y - vb.Position.Y) > 11) continue;
                var total = Math.Max(1UL, c.ExpiresAtTick - c.SpawnTick);
                var rem = c.ExpiresAtTick > CurrentTick ? (float)(c.ExpiresAtTick - CurrentTick) / total : 0f;
                creepEntries.Add(new GroundCreepWireEntry(c.Tile.X, c.Tile.Y, (sbyte)c.Tile.Z, (byte)c.Kind, Math.Clamp(rem, 0f, 1f)));
            }

            if (projEntries.Count > 0 || creepEntries.Count > 0)
            {
                viewer.HadPhysicsEntitiesSyncedLastTick = true;
                outbox.Add(new OutboundEnvelope(viewer.EntityId, new PhysicsWorldEntitiesSyncPacket(projEntries, creepEntries)));
            }
            else if (viewer.HadPhysicsEntitiesSyncedLastTick)
            {
                viewer.HadPhysicsEntitiesSyncedLastTick = false;
                outbox.Add(new OutboundEnvelope(viewer.EntityId, new PhysicsWorldEntitiesSyncPacket([], [])));
            }
        }
    }
}
