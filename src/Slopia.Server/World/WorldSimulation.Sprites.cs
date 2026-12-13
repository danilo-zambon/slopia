using System.Text.Json;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Core.Sprites;
using Slopia.Server.AI;

namespace Slopia.Server.World;

/// <summary>
/// Integração central da IA de Coerência de Sprites no servidor autoritativo:
/// - Toda nova sprite gerada (Habilidades, Itens, NPCs, Inimigos e Elementos do Mundo) passa
///   imediatamente pela análise de coerência + enfileiramento assíncrono para auditoria via LLM local
///   (Ollama / llama.cpp) sem bloquear o tick loop de 20 Hz.
/// - Quando a IA detecta incoerência, a sprite é regenerada automaticamente, reanalisada e aplicada
///   em tempo real nas entidades do mundo, inventários e árvores de habilidades.
/// </summary>
public sealed partial class WorldSimulation
{
    private readonly Dictionary<string, GameSpriteBlueprint> _auditedSpriteCache = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, GameSpriteBlueprint> AuditedWorldSprites => _auditedSpriteCache;

    private void InitializeWorldAndNpcSpritesLocked()
    {
        // 1. Audita todos os NPCs do mundo
        foreach (var npc in _npcs.Values)
            EnsureNpcSpriteLocked(npc);

        // 2. Audita todos os elementos principais do mundo (biomas × árvores/props + outfits das 36 classes!)
        BiomeType[] showcaseBiomes =
        [
            BiomeType.Town, BiomeType.Plains, BiomeType.Forest, BiomeType.CherryBlossom,
            BiomeType.MushroomGrove, BiomeType.Desert, BiomeType.Tundra, BiomeType.Volcano,
            BiomeType.CrystalCavern, BiomeType.CursedGraveyard, BiomeType.CorruptedAbyss
        ];

        foreach (var biome in showcaseBiomes)
        {
            EnsureWorldElementSpriteLocked(
                elementKey: $"tree:{biome}",
                displayName: $"Arvore ({biome})",
                description: $"Vegetacao natural do bioma {biome}.",
                tile: TileType.Tree,
                biome: biome);
        }

        (TileType Tile, string Label, string Desc)[] coreProps =
        [
            (TileType.Campfire, "Fogueira", "Fogueira flamejante de descanso e iluminacao."),
            (TileType.Waystone, "Waystone", "Pedra runica de teleporte rapido entre regioes."),
            (TileType.DungeonPortal, "Portal de Masmorra", "Portal arcano de entrada para masmorras."),
            (TileType.TreasureChest, "Bau de Tesouro", "Cofre dourado contendo recompensas raras."),
            (TileType.Crystal, "Cristal Arcano", "Cristal luminescente de energia magica."),
            (TileType.Altar, "Altar Sagrado", "Altar antigo de bencaos e rituais."),
            (TileType.Fountain, "Fonte da Praca", "Fonte de agua cristalina da cidade."),
            (TileType.EnemyBanner, "Estandarte Inimigo", "Bandeira de guerra de aldeia inimiga.")
        ];

        foreach (var (tile, label, desc) in coreProps)
        {
            EnsureWorldElementSpriteLocked(
                elementKey: $"prop:{tile}",
                displayName: label,
                description: desc,
                tile: tile,
                biome: BiomeType.Town);
        }

        // 3. Audita os outfits de herói para todas as 36 classes
        foreach (var cls in _classes.All)
        {
            EnsureWorldElementSpriteLocked(
                elementKey: $"hero_class:{cls.Id}",
                displayName: $"Traje da Classe {cls.Name}",
                description: $"{cls.Archetype}: {cls.Lore}",
                tile: null,
                biome: BiomeType.Town,
                heroClassId: cls.Id);
        }
    }

    private void EnsureNpcSpriteLocked(WorldNpc npc)
    {
        var subject = GameSpriteGenerator.BuildNpcSubject(npc.Id, npc.Name, npc.Role, npc.RoleLabel, npc.Personality, npc.IsHostile);
        if (_auditedSpriteCache.TryGetValue(subject.SubjectKey, out var cached))
        {
            npc.Sprite = cached;
            return;
        }

        var loaded = _database.LoadAuditedSpriteBlueprint(subject.SubjectKey);
        if (loaded is not null && SemanticSpriteCoherenceEvaluator.Default.EvaluateSync(subject, loaded).IsCoherent)
        {
            npc.Sprite = loaded;
            _auditedSpriteCache[subject.SubjectKey] = loaded;
            return;
        }

        var bp = npc.Sprite ?? GameSpriteGenerator.GenerateAndVerifyNpcSprite(npc.Id, npc.Name, npc.Role, npc.RoleLabel, npc.Personality, npc.IsHostile);
        npc.Sprite = bp;
        _auditedSpriteCache[subject.SubjectKey] = bp;

        _database.SaveSpriteAudit(subject.SubjectKey, SpriteDomain.Npc, npc.Name, JsonSerializer.Serialize(bp),
            bp.VerifiedByAi, evaluatedByLlm: false, Math.Max(0, bp.GenerationAttempt - 1), bp.GenerationAttempt, bp.CoherenceScore, bp.AuditSummary ?? string.Empty);

        _aiDispatcher?.TryEnqueue(new AuditSpriteCoherenceJob(
            Subject: subject,
            InitialBlueprint: bp,
            TargetEntityId: npc.Id,
            SourceNpcRole: npc.Role,
            SourceNpcRoleLabel: npc.RoleLabel,
            SourceNpcHostile: npc.IsHostile), $"sprite:{subject.SubjectKey}");
    }

    private void EnsureMonsterSpriteLocked(WorldMonster monster, BiomeType biome)
    {
        var isTrueRaidBoss = monster.IsRaidBoss && (monster.TileFootprint >= 3 || !string.IsNullOrWhiteSpace(monster.RaidId) || monster.Glyph == 'Ω');
        var primaryElem = monster.Skills.FirstOrDefault()?.Element;
        var skillSummary = monster.Skills.Count > 0 ? string.Join(", ", monster.Skills.Select(s => s.Name)) : null;

        // Garante que toda skill ativa do monstro também tenha sprite coerente!
        foreach (var sk in monster.Skills)
        {
            if (sk.Kind == SkillKind.Active && sk.Visual is null)
                sk.Visual = SkillVisualBlueprintGenerator.GenerateForSkill(sk, monster.Level);
        }

        var subject = GameSpriteGenerator.BuildEnemySubject(
            monster.Name, monster.Glyph, biome, monster.Level, monster.TileFootprint,
            monster.IsDungeonBoss, isTrueRaidBoss, monster.IsAggressive, primaryElem, skillSummary);

        if (_auditedSpriteCache.TryGetValue(subject.SubjectKey, out var cached))
        {
            monster.Sprite = cached;
            return;
        }

        var loaded = _database.LoadAuditedSpriteBlueprint(subject.SubjectKey);
        if (loaded is not null && SemanticSpriteCoherenceEvaluator.Default.EvaluateSync(subject, loaded).IsCoherent)
        {
            monster.Sprite = loaded;
            _auditedSpriteCache[subject.SubjectKey] = loaded;
            return;
        }

        var bp = monster.Sprite ?? GameSpriteGenerator.GenerateAndVerifyEnemySprite(
            monster.Name, monster.Glyph, biome, monster.Level, monster.TileFootprint,
            monster.IsDungeonBoss, isTrueRaidBoss, monster.IsAggressive, primaryElem, skillSummary);
        monster.Sprite = bp;
        _auditedSpriteCache[subject.SubjectKey] = bp;

        _database.SaveSpriteAudit(subject.SubjectKey, SpriteDomain.Enemy, monster.Name, JsonSerializer.Serialize(bp),
            bp.VerifiedByAi, evaluatedByLlm: false, Math.Max(0, bp.GenerationAttempt - 1), bp.GenerationAttempt, bp.CoherenceScore, bp.AuditSummary ?? string.Empty);

        _aiDispatcher?.TryEnqueue(new AuditSpriteCoherenceJob(
            Subject: subject,
            InitialBlueprint: bp,
            TargetEntityId: monster.Id,
            Biome: biome,
            SourceEnemyGlyph: monster.Glyph,
            SourceEnemyLevel: monster.Level,
            SourceEnemyFootprint: monster.TileFootprint,
            SourceEnemyDungeonBoss: monster.IsDungeonBoss,
            SourceEnemyRaidBoss: isTrueRaidBoss,
            SourceEnemyElement: primaryElem), $"sprite:{subject.SubjectKey}");
    }

    private void EnsureItemSpriteAndAuditLocked(ItemInstance item, string? ownerPlayerId = null)
    {
        var subject = GameSpriteGenerator.BuildItemSubject(item);
        if (item.Sprite is null || !SemanticSpriteCoherenceEvaluator.Default.EvaluateSync(subject, item.Sprite).IsCoherent)
        {
            item.Sprite = GameSpriteGenerator.GenerateAndVerifyItemSprite(item);
        }

        if (item.GrantedSkill is { Kind: SkillKind.Active } activeSkill)
        {
            activeSkill.Visual ??= SkillVisualBlueprintGenerator.GenerateForSkill(activeSkill, item.RequiredLevel);
            _aiDispatcher?.TryEnqueue(new AuditSkillSpriteJob(
                OwnerPlayerId: ownerPlayerId,
                NodeId: null,
                Skill: activeSkill,
                InitialVisual: activeSkill.Visual,
                Rarity: SkillRarity.Rara,
                ExtraSeed: item.RequiredLevel), $"skill_sprite:{ownerPlayerId}:{activeSkill.Id}");
        }

        _auditedSpriteCache[subject.SubjectKey] = item.Sprite;
        _aiDispatcher?.TryEnqueue(new AuditSpriteCoherenceJob(
            Subject: subject,
            InitialBlueprint: item.Sprite,
            OwnerPlayerId: ownerPlayerId,
            TargetEntityId: item.Id,
            SourceItem: item), $"sprite:{subject.SubjectKey}");
    }

    private void EnsureWorldElementSpriteLocked(
        string elementKey,
        string displayName,
        string description,
        TileType? tile,
        BiomeType biome,
        string? heroClassId = null)
    {
        var subject = GameSpriteGenerator.BuildWorldElementSubject(elementKey, displayName, description, tile, biome, heroClassId);
        if (_auditedSpriteCache.ContainsKey(subject.SubjectKey))
            return;

        var bp = GameSpriteGenerator.GenerateAndVerifyWorldElementSprite(elementKey, displayName, description, tile, biome, heroClassId);
        _auditedSpriteCache[subject.SubjectKey] = bp;

        _database.SaveSpriteAudit(subject.SubjectKey, SpriteDomain.WorldElement, displayName, JsonSerializer.Serialize(bp),
            bp.VerifiedByAi, evaluatedByLlm: false, Math.Max(0, bp.GenerationAttempt - 1), bp.GenerationAttempt, bp.CoherenceScore, bp.AuditSummary ?? string.Empty);

        _aiDispatcher?.TryEnqueue(new AuditSpriteCoherenceJob(
            Subject: subject,
            InitialBlueprint: bp,
            Biome: biome,
            SourceWorldTile: tile,
            SourceHeroClassId: heroClassId), $"sprite:{subject.SubjectKey}");
    }

    private void EnsurePlayerSpritesAuditedLocked(ConnectedPlayer player)
    {
        var changed = false;
        foreach (var item in player.Record.Inventory)
        {
            if (item.Sprite is null) changed = true;
            EnsureItemSpriteAndAuditLocked(item, player.Record.Id);
        }

        foreach (var item in player.Record.Equipment.Equipped.Values)
        {
            if (item.Sprite is null) changed = true;
            EnsureItemSpriteAndAuditLocked(item, player.Record.Id);
        }

        // Enfileira auditoria IA para skills ativas equipadas do personagem
        var activeNodes = GetPlayerClassTreeNodes(player)
            .Where(n => n.Skill.Kind == SkillKind.Active &&
                        (player.Record.EquippedActiveSkillIds.Contains(n.Skill.Id, StringComparer.OrdinalIgnoreCase) ||
                         player.Record.UnlockedNodeIds.Contains(n.NodeId, StringComparer.OrdinalIgnoreCase)))
            .Take(12);

        foreach (var node in activeNodes)
        {
            node.Skill.Visual ??= SkillVisualBlueprintGenerator.GenerateForSkill(node.Skill, node.RequiredLevel, node.Rarity, node.IsSignatureSkill, node.IsRareAnomaly);
            _aiDispatcher?.TryEnqueue(new AuditSkillSpriteJob(
                OwnerPlayerId: player.Record.Id,
                NodeId: node.NodeId,
                Skill: node.Skill,
                InitialVisual: node.Skill.Visual,
                Rarity: node.Rarity,
                IsSignature: node.IsSignatureSkill,
                IsAnomaly: node.IsRareAnomaly,
                ExtraSeed: node.RequiredLevel), $"skill_sprite:{player.Record.Id}:{node.Skill.Id}");
        }

        if (changed)
            _database.SavePlayer(player.Record);
    }

    private void ApplySpriteCoherenceAuditedLocked(SpriteCoherenceAuditedEvent evt, List<OutboundMessage> outbox)
    {
        _auditedSpriteCache[evt.Subject.SubjectKey] = evt.VerifiedBlueprint;

        switch (evt.Subject.Domain)
        {
            case SpriteDomain.Item when !string.IsNullOrWhiteSpace(evt.OwnerPlayerId) && _players.TryGetValue(evt.OwnerPlayerId, out var owner):
                var updated = false;
                var invItem = owner.Record.Inventory.FirstOrDefault(i => i.Id.Equals(evt.TargetEntityId, StringComparison.OrdinalIgnoreCase));
                if (invItem is not null)
                {
                    invItem.Sprite = evt.VerifiedBlueprint;
                    updated = true;
                }
                foreach (var eq in owner.Record.Equipment.Equipped.Values)
                {
                    if (eq.Id.Equals(evt.TargetEntityId, StringComparison.OrdinalIgnoreCase))
                    {
                        eq.Sprite = evt.VerifiedBlueprint;
                        updated = true;
                    }
                }
                if (updated && evt.WasRegenerated)
                {
                    _database.SavePlayer(owner.Record);
                    outbox.Add(new OutboundMessage(owner.Record.Id, BuildCharacterSheetLocked(owner)));
                }
                break;

            case SpriteDomain.Npc when !string.IsNullOrWhiteSpace(evt.TargetEntityId) && _npcs.TryGetValue(evt.TargetEntityId, out var npc):
                npc.Sprite = evt.VerifiedBlueprint;
                break;

            case SpriteDomain.Enemy:
                foreach (var m in _monsters.Values)
                {
                    if (m.Name.Equals(evt.Subject.Name, StringComparison.OrdinalIgnoreCase) &&
                        m.TileFootprint.ToString() == evt.Subject.Metadata.GetValueOrDefault("tileFootprint", m.TileFootprint.ToString()))
                    {
                        m.Sprite = evt.VerifiedBlueprint;
                    }
                }
                break;
        }
    }

    private void ApplySkillSpriteAuditedLocked(SkillSpriteAuditedEvent evt, List<OutboundMessage> outbox)
    {
        if (string.IsNullOrWhiteSpace(evt.OwnerPlayerId) || !_players.TryGetValue(evt.OwnerPlayerId, out var player))
            return;

        var updated = false;
        foreach (var node in player.CustomTreeNodes)
        {
            if (node.Skill.Id.Equals(evt.SkillId, StringComparison.OrdinalIgnoreCase))
            {
                node.Skill.Visual = evt.VerifiedVisual;
                updated = true;
            }
        }

        if (updated && evt.WasRegenerated)
        {
            _database.SavePlayerCustomTreeNodes(player.Record.Id, player.CustomTreeNodes);
            outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
        }
    }
}
