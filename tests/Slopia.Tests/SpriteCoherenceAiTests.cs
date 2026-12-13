using Slopia.AI;
using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Core.Sprites;
using Slopia.Server.AI;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class SpriteCoherenceAiTests
{
    private sealed class MockLlmClient(Func<string, string, string?> responder) : ILocalLlmClient
    {
        public int CallCount { get; private set; }

        public Task<(bool Available, string Detail)> CheckHealthAsync(CancellationToken ct = default)
            => Task.FromResult((true, "Mock LLM OK"));

        public Task<string?> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken ct = default)
        {
            CallCount++;
            return Task.FromResult(responder(systemPrompt, userPrompt));
        }
    }

    private static (string TempDir, WorldDatabase Db, ClassCatalog Classes) CreateTestEnv()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "slopia-sprite-ai-" + Guid.NewGuid().ToString("N")[..8]);
        var dbPath = Path.Combine(tempDir, "sprite_ai.db");
        return (tempDir, new WorldDatabase(dbPath), ClassCatalog.LoadDefault());
    }

    private static void CleanupDir(string dir)
    {
        if (Directory.Exists(dir))
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public async Task SpriteCoherenceAi_DetectsIncoherenceAndRegeneratesWithReAnalysisAcrossAll5Domains()
    {
        var evaluator = SemanticSpriteCoherenceEvaluator.Default;

        // 1. HABILIDADE: Meteoro de Fogo com sprite de cura/gelo -> DEVE reprovar, regenerar e reanalisar!
        var meteorSkill = new SkillDefinition
        {
            Id = "sk_ai_meteor",
            Name = "Meteoro Solar",
            Description = "Invoca um meteoro flamejante dos ceus em todos os inimigos.",
            Kind = SkillKind.Active,
            Target = SkillTarget.AllEnemies,
            Element = ElementType.Fire,
            MpCost = 22,
            Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.5, DamageType = DamageType.Magical, Element = ElementType.Fire }]
        };
        var badSkillSprite = new SkillVisualBlueprint(
            VisualSeed: 101,
            Archetype: SkillVisualArchetype.HealingBloom,
            Motion: SkillVisualMotion.SelfAura,
            ParticleStyle: SkillVisualParticleStyle.IceShards,
            CoreShape: 1,
            PrimaryColorHex: "#33CCFF",
            SecondaryColorHex: "#88EEFF",
            AccentColorHex: "#FFFFFF",
            OutlineColorHex: "#112233",
            FrameCount: 6);

        var skillResult = await SpriteCoherencePipeline.EnsureCoherentSkillVisualAsync(meteorSkill, badSkillSprite, evaluator);
        Assert.True(skillResult.WasRegenerated);
        Assert.True(skillResult.TotalAnalysesPerformed >= 2, "Nova sprite regenerada deve ser analisada novamente pela IA!");
        Assert.True(skillResult.FinalVerdict.IsCoherent);
        Assert.Equal(SkillVisualArchetype.MeteorDrop, skillResult.FinalBlueprint.Archetype);
        Assert.Equal(SkillVisualMotion.FallingFromSky, skillResult.FinalBlueprint.Motion);

        // 2. ITEM: Poção de Vida com sprite de Espadão azul -> DEVE reprovar, regenerar para PotionHp vermelha e reanalisar!
        var potion = new ItemInstance
        {
            Id = "itm_pocao_vida_test",
            Name = "Pocao de Vida",
            Description = "Restaura 65 HP imediatamente.",
            Slot = EquipmentSlot.Amulet,
            Rarity = ItemRarity.Comum,
            IsConsumable = true,
            RestoreHp = 65
        };
        var badItemSprite = new GameSpriteBlueprint(
            VisualSeed: 202,
            Domain: SpriteDomain.Item,
            Archetype: ItemSpriteArchetype.Greatsword.ToString(),
            PrimaryColorHex: "#2266FF",
            SecondaryColorHex: "#88BBFF",
            AccentColorHex: "#FFFFFF",
            OutlineColorHex: "#111122",
            StyleTag: "errado");

        var itemSubject = GameSpriteGenerator.BuildItemSubject(potion);
        var itemResult = await SpriteCoherencePipeline.EnsureCoherentSpriteAsync(
            itemSubject,
            badItemSprite,
            (attempt, verdict) => GameSpriteGenerator.BuildItemBlueprint(potion, attempt, verdict),
            evaluator);

        Assert.True(itemResult.WasRegenerated);
        Assert.True(itemResult.TotalAnalysesPerformed >= 2);
        Assert.True(itemResult.FinalVerdict.IsCoherent);
        Assert.True(itemResult.FinalBlueprint.VerifiedByAi);
        Assert.Equal(ItemSpriteArchetype.PotionHp.ToString(), itemResult.FinalBlueprint.Archetype);

        // 3. NPC: Ferreiro com sprite de Mercador -> DEVE reprovar, regenerar para Blacksmith e reanalisar!
        var npcSubject = GameSpriteGenerator.BuildNpcSubject("npc_bram", "Bram, o Ferreiro", NpcRole.Blacksmith, "Mestre Ferreiro", "Forja armas.", false);
        var badNpcSprite = new GameSpriteBlueprint(
            VisualSeed: 303,
            Domain: SpriteDomain.Npc,
            Archetype: NpcSpriteArchetype.Merchant.ToString(),
            PrimaryColorHex: "#2E8B57",
            SecondaryColorHex: "#F5C542",
            AccentColorHex: "#FFFFFF",
            OutlineColorHex: "#112211",
            StyleTag: "mercador");

        var npcResult = await SpriteCoherencePipeline.EnsureCoherentSpriteAsync(
            npcSubject,
            badNpcSprite,
            (attempt, verdict) => GameSpriteGenerator.BuildNpcBlueprint("npc_bram", "Bram, o Ferreiro", NpcRole.Blacksmith, "Mestre Ferreiro", false, attempt, verdict),
            evaluator);

        Assert.True(npcResult.WasRegenerated);
        Assert.True(npcResult.TotalAnalysesPerformed >= 2);
        Assert.True(npcResult.FinalVerdict.IsCoherent);
        Assert.Equal(NpcSpriteArchetype.Blacksmith.ToString(), npcResult.FinalBlueprint.Archetype);

        // 4. INIMIGO: Slime de Magma (Vulcão) com sprite de SlimeSnow azul -> DEVE reprovar, regenerar para SlimeMagma e reanalisar!
        var enemySubject = GameSpriteGenerator.BuildEnemySubject("Slime de Magma", 's', BiomeType.Volcano, 40, 1, false, false, true, ElementType.Fire);
        var badEnemySprite = new GameSpriteBlueprint(
            VisualSeed: 404,
            Domain: SpriteDomain.Enemy,
            Archetype: EnemySpriteArchetype.SlimeSnow.ToString(),
            PrimaryColorHex: "#38BDF8",
            SecondaryColorHex: "#BAE6FD",
            AccentColorHex: "#FFFFFF",
            OutlineColorHex: "#0C2D48",
            StyleTag: "gelo");

        var enemyResult = await SpriteCoherencePipeline.EnsureCoherentSpriteAsync(
            enemySubject,
            badEnemySprite,
            (attempt, verdict) => GameSpriteGenerator.BuildEnemyBlueprint("Slime de Magma", 's', BiomeType.Volcano, 40, 1, false, false, ElementType.Fire, attempt, verdict),
            evaluator);

        Assert.True(enemyResult.WasRegenerated);
        Assert.True(enemyResult.TotalAnalysesPerformed >= 2);
        Assert.True(enemyResult.FinalVerdict.IsCoherent);
        Assert.Equal(EnemySpriteArchetype.SlimeMagma.ToString(), enemyResult.FinalBlueprint.Archetype);

        // 5. ELEMENTO DO MUNDO: Árvore no Bosque de Cerejeiras com sprite TreeDead -> DEVE reprovar, regenerar para TreeCherry e reanalisar!
        var worldSubject = GameSpriteGenerator.BuildWorldElementSubject("tree:cherry", "Arvore de Cerejeira", "Arvore florida do bosque.", TileType.Tree, BiomeType.CherryBlossom);
        var badWorldSprite = new GameSpriteBlueprint(
            VisualSeed: 505,
            Domain: SpriteDomain.WorldElement,
            Archetype: WorldElementSpriteArchetype.TreeDead.ToString(),
            PrimaryColorHex: "#555555",
            SecondaryColorHex: "#777777",
            AccentColorHex: "#999999",
            OutlineColorHex: "#111111",
            StyleTag: "seca");

        var worldResult = await SpriteCoherencePipeline.EnsureCoherentSpriteAsync(
            worldSubject,
            badWorldSprite,
            (attempt, verdict) => GameSpriteGenerator.BuildWorldElementBlueprint("tree:cherry", TileType.Tree, BiomeType.CherryBlossom, null, attempt, verdict),
            evaluator);

        Assert.True(worldResult.WasRegenerated);
        Assert.True(worldResult.TotalAnalysesPerformed >= 2);
        Assert.True(worldResult.FinalVerdict.IsCoherent);
        Assert.Equal(WorldElementSpriteArchetype.TreeCherry.ToString(), worldResult.FinalBlueprint.Archetype);
    }

    [Fact]
    public async Task SpriteCoherenceAi_WithLocalLlm_RejectsIncoherentSpriteRegeneratesAndReAnalyzesWithLlm()
    {
        var prompts = PromptRegistry.LoadDefault();
        Assert.Contains("Auditor", prompts.SpriteCoherenceContract);

        var callNum = 0;
        var mockLlm = new MockLlmClient((_, userPrompt) =>
        {
            callNum++;
            Assert.Contains("Espada Flamejante do Sol", userPrompt);

            if (callNum == 1)
            {
                // Na 1ª análise, a IA reprova a paleta fria e sugere correção para fogo!
                return """
                {
                  "isCoherent": false,
                  "score": 0.30,
                  "issues": ["A espada flamejante foi gerada com cor cinza fria em vez de laranja/dourado de fogo."],
                  "suggestedArchetype": "Sword",
                  "suggestedPrimaryColorHex": "#EA580C",
                  "suggestedSecondaryColorHex": "#FB923C",
                  "suggestedAccentColorHex": "#FEF08A",
                  "suggestedStyleTag": "fogo",
                  "reasoning": "Necessario regenerar com paleta flamejante."
                }
                """;
            }

            // Na 2ª análise (da sprite recém-regenerada!), a IA confirma coerência!
            return """
            {
              "isCoherent": true,
              "score": 0.96,
              "issues": [],
              "reasoning": "Sprite regenerada esta perfeitamente coerente com uma espada de fogo."
            }
            """;
        });

        var aiService = new LocalAiContentService(mockLlm, prompts, new AiOptions { Enabled = true, MaxRetries = 1 });
        var evaluator = new AiSpriteCoherenceEvaluator(aiService);

        var sword = new ItemInstance
        {
            Id = "itm_sol_01",
            Name = "Espada Flamejante do Sol",
            Description = "Lamina envolta em chamas solares.",
            Slot = EquipmentSlot.MainHand,
            HandRule = HandRule.OneHanded,
            Rarity = ItemRarity.Epico,
            BonusAtk = 28
        };

        // Simula sprite inicial gerada com cor incoerente (#667788)
        var initialWrong = new GameSpriteBlueprint(
            VisualSeed: 777,
            Domain: SpriteDomain.Item,
            Archetype: ItemSpriteArchetype.Sword.ToString(),
            PrimaryColorHex: "#667788",
            SecondaryColorHex: "#8899AA",
            AccentColorHex: "#AABBCC",
            OutlineColorHex: "#112233",
            StyleTag: "cinza",
            HasAura: true);

        var subject = GameSpriteGenerator.BuildItemSubject(sword);
        var audit = await SpriteCoherencePipeline.EnsureCoherentSpriteAsync(
            subject,
            initialWrong,
            (attempt, verdict) => GameSpriteGenerator.BuildItemBlueprint(sword, attempt, verdict),
            evaluator);

        Assert.Equal(2, mockLlm.CallCount);
        Assert.True(audit.WasRegenerated);
        Assert.Equal(1, audit.RegenerationCount);
        Assert.Equal(2, audit.TotalAnalysesPerformed);
        Assert.True(audit.FinalVerdict.IsCoherent);
        Assert.True(audit.FinalVerdict.EvaluatedByLlm);
        Assert.True(audit.FinalBlueprint.VerifiedByAi);
        Assert.Equal("#E85D24", audit.FinalBlueprint.PrimaryColorHex);
    }

    [Fact]
    public void EveryNewlyGeneratedSprite_AutomaticallyTriggersAiAnalysisHook()
    {
        var auditedEntries = new List<SpriteAuditLogEntry>();
        void Handler(SpriteAuditLogEntry entry)
        {
            lock (auditedEntries) auditedEntries.Add(entry);
        }

        SpriteCoherencePipeline.OnSpriteAudited += Handler;
        try
        {
            var rng = new Random(2026);
            var weapon = ProceduralItemGenerator.CreateStarterWeapon("mago", rng);
            var loot = ProceduralItemGenerator.RollLootDrop(18, rng);
            var mythic = ProceduralItemGenerator.CreateMythicRaidDrop(60, "do Eclipse", rng);
            var npcSprite = GameSpriteGenerator.GenerateAndVerifyNpcSprite("npc_test", "Lyra", NpcRole.QuestGuide, "Guia", "Sabia");
            var enemySprite = GameSpriteGenerator.GenerateAndVerifyEnemySprite("Dragao de Gelo", 'Q', BiomeType.FrozenPeaks, 72, 2, false, false, true, ElementType.Ice);
            var elemSprite = GameSpriteGenerator.GenerateAndVerifyWorldElementSprite("waystone:test", "Waystone", "Pedra de teleporte", TileType.Waystone, BiomeType.Town);
            var skill = new SkillDefinition
            {
                Id = "sk_hook_test",
                Name = "Raio Tempestuoso",
                Description = "Descarga eletrica fulminante.",
                Kind = SkillKind.Active,
                Target = SkillTarget.SingleEnemy,
                Element = ElementType.Lightning,
                MpCost = 12,
                Effects = [new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.3, DamageType = DamageType.Magical, Element = ElementType.Lightning }]
            };
            var skillVisual = SkillVisualBlueprintGenerator.GenerateForSkill(skill, 42);

            Assert.NotNull(weapon.Sprite);
            Assert.Equal(ItemSpriteArchetype.Staff.ToString(), weapon.Sprite!.Archetype);
            Assert.NotNull(loot.Sprite);
            Assert.NotNull(mythic.Sprite);
            Assert.True(npcSprite.VerifiedByAi);
            Assert.Equal(EnemySpriteArchetype.Dragon.ToString(), enemySprite.Archetype);
            Assert.Equal(WorldElementSpriteArchetype.Waystone.ToString(), elemSprite.Archetype);
            Assert.NotNull(skillVisual);

            lock (auditedEntries)
            {
                Assert.Contains(auditedEntries, e => e.Domain == SpriteDomain.Item && e.SubjectKey == $"item:{weapon.Id}");
                Assert.Contains(auditedEntries, e => e.Domain == SpriteDomain.Item && e.SubjectKey == $"item:{loot.Id}");
                Assert.Contains(auditedEntries, e => e.Domain == SpriteDomain.Item && e.SubjectKey == $"item:{mythic.Id}");
                Assert.Contains(auditedEntries, e => e.Domain == SpriteDomain.Npc && e.SubjectKey == "npc:npc_test");
                Assert.Contains(auditedEntries, e => e.Domain == SpriteDomain.Enemy && e.EntityName == "Dragao de Gelo");
                Assert.Contains(auditedEntries, e => e.Domain == SpriteDomain.WorldElement && e.SubjectKey == "element:waystone:test");
                Assert.Contains(auditedEntries, e => e.Domain == SpriteDomain.Skill && e.SubjectKey == "skill:sk_hook_test");
            }
        }
        finally
        {
            SpriteCoherencePipeline.OnSpriteAudited -= Handler;
        }
    }

    [Fact]
    public async Task ServerIntegration_AuditsWorldSpritesAndHotUpdatesRegeneratedItemSpriteViaAiDispatcher()
    {
        var (dir, db, classes) = CreateTestEnv();
        try
        {
            var prompts = PromptRegistry.LoadDefault();
            var dispatcher = new AiJobDispatcher();
            var sim = new WorldSimulation(db, classes, aiDispatcher: dispatcher, mapSeed: 1337, rngSeed: 55);
            var (player, init) = sim.ConnectPlayer("GuardiaoVisual", "paladino");

            var snap = init.Select(m => m.Message).OfType<WorldSnapshotMessage>().First();
            Assert.NotEmpty(snap.Npcs ?? []);
            Assert.All(snap.Npcs!, n =>
            {
                Assert.NotNull(n.Sprite);
                Assert.True(n.Sprite!.VerifiedByAi);
            });

            Assert.NotEmpty(snap.Monsters);
            Assert.All(snap.Monsters, m =>
            {
                Assert.NotNull(m.Sprite);
                Assert.True(m.Sprite!.VerifiedByAi);
            });

            // Todos os outfits das 36 classes + árvores + props do mundo foram auditados!
            Assert.True(sim.AuditedWorldSprites.Count >= 50, $"Esperado >= 50 sprites auditadas no cache do mundo, obtido {sim.AuditedWorldSprites.Count}.");

            // Injeta item com sprite propositalmente incoerente e processa AuditSpriteCoherenceJob via AiJobDispatcher!
            var brokenItem = new ItemInstance
            {
                Id = "itm_broken_staff",
                Name = "Cajado Glacial Arcano",
                Description = "Canaliza gelo puro.",
                Slot = EquipmentSlot.MainHand,
                HandRule = HandRule.TwoHanded,
                Rarity = ItemRarity.Raro,
                BonusMatk = 18,
                Sprite = new GameSpriteBlueprint(
                    VisualSeed: 999,
                    Domain: SpriteDomain.Item,
                    Archetype: ItemSpriteArchetype.Dagger.ToString(), // Incoerente! Cajado 2H com sprite de adaga!
                    PrimaryColorHex: "#FF4411", // Incoerente! Glacial com cor de fogo!
                    SecondaryColorHex: "#FF8844",
                    AccentColorHex: "#FFEEAA",
                    OutlineColorHex: "#331100",
                    StyleTag: "fogo")
            };
            player.Record.Inventory.Add(brokenItem);

            var mockLlm = new MockLlmClient((_, _) => """
            {
              "isCoherent": true,
              "score": 0.94,
              "issues": [],
              "reasoning": "Analise visual concluida."
            }
            """);
            var aiService = new LocalAiContentService(mockLlm, prompts, new AiOptions { Enabled = true });

            var job = new AuditSpriteCoherenceJob(
                Subject: GameSpriteGenerator.BuildItemSubject(brokenItem),
                InitialBlueprint: brokenItem.Sprite,
                OwnerPlayerId: player.Record.Id,
                TargetEntityId: brokenItem.Id,
                SourceItem: brokenItem);

            await dispatcher.ProcessJobAsync(job, aiService, classes, db, new Random(7), CancellationToken.None);
            sim.StepTick(); // Aplica o evento SpriteCoherenceAuditedEvent sem bloquear o tick loop!

            var fixedItem = player.Record.Inventory.First(i => i.Id == "itm_broken_staff");
            Assert.NotNull(fixedItem.Sprite);
            Assert.Equal(ItemSpriteArchetype.Staff.ToString(), fixedItem.Sprite!.Archetype);
            Assert.True(fixedItem.Sprite.VerifiedByAi);

            var stats = db.GetSpriteAuditStats();
            Assert.True(stats.PersistedCount >= 50);
            Assert.True(stats.RegeneratedCount >= 1);
        }
        finally
        {
            CleanupDir(dir);
        }
    }
}
