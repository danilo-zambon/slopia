using System.Text.Json;
using ApprovalStudio;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Slopia.Simulation;
using Xunit;

namespace Slopia.Tests;

/// <summary>
/// Suíte dedicada de fidelidade canônica e combate 20 Hz para todos os 61 personagens principais
/// de Hunter x Hunter (32) e Jujutsu Kaisen (29, incluindo Kento Nanami já existente):
/// - Verifica 61/61 individualidades, 183 variantes (3 por personagem), 0 skills repetidas, 0 vazamentos de IP;
/// - Verifica as 7 etapas do ApprovalStudio (Técnica, Diversão, Fidelidade, Simulação 20 Hz e Pontes Acíclicas);
/// - Executa em tempo real (AuthoritativeWorldLoop 20 Hz) as mecânicas assinatura de HxH e JJK para garantir fidelidade ao anime.
/// </summary>
public sealed class HxHAndJjkCharacterFidelityTests
{
    private static readonly string[] ExpectedHxHIndividualityIds =
    [
        "ind_voto_triade_punho",          // 1. Gon Freecss
        "ind_voto_relampago_veloz",       // 2. Killua Zoldyck
        "ind_voto_cinco_correntes",       // 3. Kurapika
        "ind_voto_pulso_cirurgico",       // 4. Leorio Paradinight
        "ind_voto_goma_ardil",            // 5. Hisoka Morow
        "ind_voto_tomo_usurpador",        // 6. Chrollo Lucilfer
        "ind_voto_soberano_sintese",      // 7. Meruem
        "ind_voto_marionete_cirurgica",   // 8. Neferpitou
        "ind_voto_escamas_hipnoticas",    // 9. Shaiapouf
        "ind_voto_furia_metamorfica",     // 10. Menthuthuyoupi
        "ind_voto_agulhas_controle",      // 11. Illumi Zoldyck
        "ind_voto_dor_solar",             // 12. Feitan
        "ind_voto_giro_ciclotron",        // 13. Phinks
        "ind_voto_fios_sutura",           // 14. Machi
        "ind_voto_circulo_iaijutsu",      // 15. Nobunaga
        "ind_voto_impacto_colossal",      // 16. Uvogin
        "ind_voto_antena_piloto",         // 17. Shalnark
        "ind_voto_futuro_paralelo",       // 18. Tserriednich Hui Guo Rou
        "ind_voto_colosso_cem_palmas",    // 19. Isaac Netero
        "ind_voto_mimetismo_genial",      // 20. Ging Freecss
        "ind_voto_terapia_marcial",       // 21. Biscuit Krueger
        "ind_voto_roleta_ceifador",       // 22. Kite
        "ind_voto_fumaca_profunda",       // 23. Morel Mackernasey
        "ind_voto_mansao_dimensional",    // 24. Knov
        "ind_voto_juros_compostos",       // 25. Knuckle Bine
        "ind_voto_gaiola_maos",           // 26. Shoot McMahon
        "ind_voto_desejo_equivalente",    // 27. Alluka Zoldyck / Nanika
        "ind_voto_orbes_explosivos",      // 28. Silva Zoldyck
        "ind_voto_dragao_espectral",      // 29. Zeno Zoldyck
        "ind_voto_mente_estrategica",     // 30. Komugi
        "ind_voto_caos_politico",         // 31. Pariston Hill
        "ind_voto_antidoto_analise"       // 32. Cheadle Yorkshire
    ];

    private static readonly string[] ExpectedJjkIndividualityIds =
    [
        "ind_selo_punho_divergente",      // 33. Yuji Itadori
        "ind_selo_dez_sombras",           // 34. Megumi Fushiguro
        "ind_selo_boneco_ressonancia",    // 35. Nobara Kugisaki
        "ind_selo_copia_vinculada",       // 36. Yuta Okkotsu
        "ind_selo_restricao_celeste",     // 37. Maki Zenin
        "ind_selo_fala_selada",           // 38. Toge Inumaki
        "ind_selo_tres_nucleos",          // 39. Panda
        "ind_selo_roleta_febre",          // 40. Kinji Hakari
        "ind_selo_palma_troca",           // 41. Aoi Todo
        "ind_selo_infinito_horizonte",    // 42. Satoru Gojo
        "ind_proporcao_corte",            // 43. Kento Nanami (piloto já existente)
        "ind_selo_manipulacao_espiritos", // 44. Suguru Geto
        "ind_selo_massa_virtual",         // 45. Yuki Tsukumo
        "ind_selo_corvos_sacrificio",     // 46. Mei Mei
        "ind_selo_dominio_simples",       // 47. Atsuya Kusakabe
        "ind_selo_quatro_bestas",         // 48. Takuma Ino
        "ind_selo_tribunal_sentenca",     // 49. Hiromi Higuruma
        "ind_selo_comedia_realidade",     // 50. Fumihiko Takaba
        "ind_selo_sangue_convergente",    // 51. Choso
        "ind_selo_cortes_altar",          // 52. Ryomen Sukuna
        "ind_selo_antigravidade_heranca", // 53. Kenjaku
        "ind_selo_transfiguracao_alma",   // 54. Mahito
        "ind_selo_chama_desastre",        // 55. Jogo
        "ind_selo_flora_desastre",        // 56. Hanami
        "ind_selo_oceano_desastre",       // 57. Dagon
        "ind_selo_assassino_celeste",     // 58. Toji Fushiguro
        "ind_selo_geada_calma",           // 59. Uraume
        "ind_selo_descarga_eletrica",     // 60. Hajime Kashimo
        "ind_selo_projecao_quadros"       // 61. Naoya Zenin
    ];

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "data")))
                return dir.FullName;
        }
        throw new DirectoryNotFoundException("Diretório raiz do repositório não encontrado.");
    }

    [Fact]
    public void All61Characters_ExistInCompiledBundle_With3DistinctVariants_ZeroDuplicates_ZeroIpLeaks()
    {
        var root = LocateRepoRoot();
        var dataDir = Path.Combine(root, "data");
        var pakPath = Path.Combine(dataDir, "bundles", "world_v1.pak");
        Assert.True(File.Exists(pakPath), "world_v1.pak precisa estar compilado.");

        var bundle = ContentBundleCompiler.LoadFromBundleBytes(File.ReadAllBytes(pakPath));
        var payload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
        var audit = ApprovalPipeline.AuditPayload(payload);

        Assert.True(audit.IsApproved, $"ApprovalPipeline reprovou: Schema={audit.SchemaErrors.Count}, IP={audit.IpLeaks.Count}, FailedPower={audit.PowerEvaluations.Count(e => !e.IsApproved)}");
        Assert.Empty(audit.SchemaErrors);
        Assert.Empty(audit.IpLeaks);
        Assert.All(audit.SimulationResults, s => Assert.True(s.Passed, $"Simulação 20 Hz falhou em {s.SkillId}: {s.FailureReason}"));

        var all61 = ExpectedHxHIndividualityIds.Concat(ExpectedJjkIndividualityIds).ToList();
        Assert.Equal(61, all61.Count);

        foreach (var indId in all61)
        {
            Assert.True(bundle.Individualities.TryGetValue(indId, out var ind), $"Individualidade '{indId}' ausente no world_v1.pak.");
            Assert.Equal(3, ind.VariantIds.Count);

            var archetypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var vid in ind.VariantIds)
            {
                Assert.True(bundle.TreeVariants.TryGetValue(vid, out var variant), $"Variante '{vid}' ausente.");
                Assert.True(variant.IsApproved);
                Assert.True(archetypes.Add(variant.PlaystyleArchetype), $"PlaystyleArchetype repetido em {indId}.");
                Assert.Equal(75, variant.Nodes.Count);
                Assert.True(variant.Bridges.Count >= 6);

                var grantedSkills = variant.Nodes.Where(n => n.GrantedSkillId is not null).Select(n => n.GrantedSkillId!).ToList();
                Assert.Equal(grantedSkills.Count, grantedSkills.Distinct(StringComparer.Ordinal).Count());
                var passiveCount = grantedSkills.Count(id => bundle.Skills[id].IsPassiveActivation);
                Assert.True(passiveCount >= 2, $"Variante '{vid}' possui menos de 2 skills passivas.");
            }
        }

        // Restrição Celeste (Maki e Toji) devem ser 100% físicas (IsPhysicalOnly = true) e custo 0 de energia
        Assert.True(bundle.Individualities["ind_selo_restricao_celeste"].IsPhysicalOnly);
        Assert.True(bundle.Individualities["ind_selo_assassino_celeste"].IsPhysicalOnly);
        Assert.Equal(0, bundle.Skills["celeste_lamina_alma"].ResourceCost);
        Assert.Equal(0, bundle.Skills["assassino_adaga_nulificadora"].ResourceCost);
    }

    [Fact]
    public void All60NewCharacterDossiers_PassSevenStageFunAndFidelityGates_AndSixPathAssembly()
    {
        var root = LocateRepoRoot();
        var dataDir = Path.Combine(root, "data");
        var dossierPath = Path.Combine(root, "tools", "ApprovalStudio", "private-references", "hxh_jjk_60_character_dossiers.json");
        Assert.True(File.Exists(dossierPath), "Fichas privadas dos 60 personagens devem existir em tools/ApprovalStudio/private-references/.");

        var dossiers = JsonSerializer.Deserialize<List<CharacterDossierSheet>>(File.ReadAllText(dossierPath), ContentBundleCompiler.JsonOptions)!;
        Assert.Equal(60, dossiers.Count);

        var bundle = ContentBundleCompiler.LoadFromDirectory(dataDir);
        var blueprints = HxHAndJjkCatalogAuthor.GetAll60Blueprints();
        Assert.Equal(60, blueprints.Count);

        for (var i = 0; i < blueprints.Count; i++)
        {
            var bp = blueprints[i];
            var ind = bundle.Individualities[bp.IndividualityId];
            var variants = ind.VariantIds.Select(v => bundle.TreeVariants[v]).ToList();
            var newSkills = bp.Skills.Select(s => bundle.Skills[s.Id]).ToList();
            var draft = new IndividualityDraftBundle(ind, variants, newSkills, new Dictionary<string, string>(), bp.CharacterName);

            var fun = SevenStageGenerationPipeline.EvaluateStage4Fun(draft);
            var fid = SevenStageGenerationPipeline.EvaluateStage5Fidelity(dossiers[i], draft);
            Assert.True(fun.Passed, $"Fun gate falhou para {bp.CharacterName} ({bp.IndividualityId}): {string.Join("; ", fun.Findings)}");
            Assert.True(fid.Passed, $"Fidelity gate falhou para {bp.CharacterName} ({bp.IndividualityId}): {string.Join("; ", fid.Findings)}");
        }

        // Monta árvores reais de 6 caminhos combinando HxH + JJK sem nenhuma skill repetida e 0 ciclos de pontes
        string[][] combos =
        [
            ["ind_voto_triade_punho", "ind_voto_relampago_veloz", "ind_voto_cinco_correntes", "ind_selo_infinito_horizonte", "ind_selo_cortes_altar", "ind_selo_palma_troca"],
            ["ind_voto_goma_ardil", "ind_voto_tomo_usurpador", "ind_voto_juros_compostos", "ind_selo_roleta_febre", "ind_selo_tribunal_sentenca", "ind_selo_dez_sombras"],
            ["ind_voto_colosso_cem_palmas", "ind_voto_futuro_paralelo", "ind_voto_roleta_ceifador", "ind_selo_descarga_eletrica", "ind_selo_projecao_quadros", "ind_selo_transfiguracao_alma"]
        ];

        var globalCycleCheck = SixPathTreeEngine.DetectBridgeCycles(bundle.TreeVariants.Values.SelectMany(v => v.Bridges).ToList());
        Assert.False(globalCycleCheck.HasCycle);

        var treeLoop = new AuthoritativeWorldLoop(new HotReloadContentStore(bundle), rngSeed: 7777);
        for (var cIdx = 0; cIdx < combos.Length; cIdx++)
        {
            var combo = combos[cIdx];
            var testActor = new LiveActorState { EntityId = (ulong)(500 + cIdx), CharacterId = $"chr_combo_{cIdx}", Name = $"Combo{cIdx}", Level = 80, HighestLevelReached = 80 };
            Assert.True(treeLoop.InitializeCharacterVocationAndTree(testActor, "guerreiro", combo, (ulong)(1000 + cIdx)));
            var assembled = testActor.AssembledTree!;
            Assert.True(assembled.IsValid, $"Árvore 6 caminhos inválida: {string.Join("; ", assembled.ValidationErrors)}");

            var allSkillsIn6Paths = assembled.NodesById.Values.Where(n => n.GrantedSkillId is not null).Select(n => n.GrantedSkillId!).ToList();
            Assert.Equal(allSkillsIn6Paths.Count, allSkillsIn6Paths.Distinct(StringComparer.Ordinal).Count());
        }
    }

    [Fact]
    public void AnimeSignatureMechanics_ExecuteFaithfullyIn20HzRealtimeWorldLoop()
    {
        var root = LocateRepoRoot();
        var content = ContentBundleCompiler.LoadFromDirectory(Path.Combine(root, "data"));
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content), rngSeed: 424242);
        for (var x = 0; x <= 25; x++)
            for (var y = 0; y <= 25; y++)
                loop.Grid.SetTerrain(new TileCoord(x, y, 0), TerrainTileKind.Grass);

        var hero = new LiveActorState
        {
            EntityId = 100,
            CharacterId = "chr_anime_fidelity",
            Name = "TestHero",
            Level = 80,
            HighestLevelReached = 80,
            MaxHp = 5000,
            Hp = 5000,
            MaxPrimaryResource = 2000,
            PrimaryResource = 2000,
            BaseAttackPower = 180
        };
        Assert.True(loop.TrySpawnActor(hero, new TileCoord(10, 10, 0)));

        var dummy = new LiveActorState
        {
            EntityId = 200,
            CharacterId = "mob_anime_dummy",
            IsMonster = true,
            MonsterTemplateId = content.Monsters.Keys.First(),
            Name = "AlvoTreino",
            Level = 40,
            MaxHp = 100_000,
            Hp = 100_000,
            BaseAttackPower = 10,
            MovementLockedUntilTick = 5000
        };
        Assert.True(loop.TrySpawnActor(dummy, new TileCoord(12, 10, 0)));

        TileCoord PosOf(ulong eid) => loop.GetActorPosition(eid)!.Value;

        void GrantAndCast(string skillId, TileCoord? targetTile = null, ulong? targetId = null)
        {
            hero.UnlockedTreeSkillIds.Add(skillId);
            hero.PrimaryResource = hero.MaxPrimaryResource;
            hero.SkillCooldownUntilTick.Clear();
            hero.ExhaustUntilTick.Clear();
            hero.GlobalCooldownUntilTick = 0;
            loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket(skillId, GridDirection.East, targetId ?? dummy.EntityId, targetTile ?? PosOf(dummy.EntityId)));
            for (var t = 0; t < 25; t++) _ = loop.StepSingleTick();
        }

        // 1. Aoi Todo (Boogie Woogie): troca atômica real de posições no grid!
        var heroPosBeforeSwap = PosOf(hero.EntityId);
        var dummyPosBeforeSwap = PosOf(dummy.EntityId);
        hero.UnlockedTreeSkillIds.Add("palma_troca_instantanea");
        hero.PrimaryResource = hero.MaxPrimaryResource;
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("palma_troca_instantanea", GridDirection.East, dummy.EntityId, dummyPosBeforeSwap));
        _ = loop.StepSingleTick();
        Assert.Equal(dummyPosBeforeSwap, PosOf(hero.EntityId));
        Assert.Equal(heroPosBeforeSwap, PosOf(dummy.EntityId));

        // 2. Satoru Gojo: Expansão de Domínio Circular + Barreira Assintótica
        var gojoCenter = PosOf(hero.EntityId);
        GrantAndCast("horizonte_dominio_sensorial", gojoCenter, 0);
        Assert.Contains(loop.ActiveDomains, d => d.OwnerEntityId == hero.EntityId && d.RadiusSqm == 5);
        // Confirma área circular do domínio (canto Chebyshev (+5,+5) fora, eixo (+5,0) dentro!)
        var gojoDomain = loop.ActiveDomains.Last(d => d.OwnerEntityId == hero.EntityId);
        Assert.True(gojoDomain.Contains(new TileCoord(gojoCenter.X + 5, gojoCenter.Y, 0)));
        Assert.False(gojoDomain.Contains(new TileCoord(gojoCenter.X + 5, gojoCenter.Y + 5, 0)));

        // 3. Ryomen Sukuna: Desmantelar/Clivar marca 'preparado_fornalha' -> Flecha da Fornalha consome a marca!
        // Posiciona dummy a leste do herói para DirectionalMask East
        var heroNow = PosOf(hero.EntityId);
        var dummyEast = new LiveActorState
        {
            EntityId = 201,
            CharacterId = "mob_anime_dummy_east",
            IsMonster = true,
            MonsterTemplateId = content.Monsters.Keys.First(),
            Name = "AlvoLeste",
            Level = 40,
            MaxHp = 100_000,
            Hp = 100_000,
            BaseAttackPower = 1,
            MovementLockedUntilTick = 5000
        };
        Assert.True(loop.TrySpawnActor(dummyEast, new TileCoord(heroNow.X + 2, heroNow.Y, 0)));
        var hpBeforeSukuna = dummyEast.Hp;
        GrantAndCast("altar_desmantelar_clivar", PosOf(dummyEast.EntityId), dummyEast.EntityId);
        Assert.True(dummyEast.Hp < hpBeforeSukuna, "Desmantelar e Clivar deve causar dano.");
        Assert.True(dummyEast.ActiveMarksUntilTick.ContainsKey("preparado_fornalha"), "Desmantelar deve preparar a marca da Fornalha.");
        var hpBeforeFuga = dummyEast.Hp;
        GrantAndCast("altar_flecha_fornalha", PosOf(dummyEast.EntityId), dummyEast.EntityId);
        Assert.True(dummyEast.Hp < hpBeforeFuga, "Fornalha (Flecha de Fogo) deve consumir a marca e causar dano massivo.");

        // 4. Knuckle Bine: Empréstimo aplica juros compostos 'divida_juros' -> Decreto de Falência consome e causa dano
        GrantAndCast("juros_emprestimo_inicial", PosOf(dummyEast.EntityId), dummyEast.EntityId);
        Assert.True(dummyEast.ActiveMarksUntilTick.ContainsKey("divida_juros"), "Empréstimo de Aura deve aplicar marca de juros compostos.");
        var hpBeforeFalencia = dummyEast.Hp;
        GrantAndCast("juros_decreto_falencia", PosOf(dummyEast.EntityId), dummyEast.EntityId);
        Assert.True(dummyEast.Hp < hpBeforeFalencia, "Decreto de Insolvência deve detonar a dívida acumulada.");

        // 5. Hajime Kashimo: Golpe Estático deposita 'carga_estatica' -> Relâmpago Inevitável consome a carga
        GrantAndCast("descarga_golpe_estatico", PosOf(dummyEast.EntityId), dummyEast.EntityId);
        Assert.True(dummyEast.ActiveMarksUntilTick.ContainsKey("carga_estatica"), "Golpe Estático deve depositar carga positiva.");
        var hpBeforeLightning = dummyEast.Hp;
        GrantAndCast("descarga_relampago_inevitavel", PosOf(dummyEast.EntityId), dummyEast.EntityId);
        Assert.True(dummyEast.Hp < hpBeforeLightning, "Relâmpago Inevitável deve consumir a carga estática.");

        // 6. Gon Freecss: Voto de Sacrifício Supremo consome HP e ativa escudo + velocidade
        hero.Hp = 2000; // < 60% de 5000 HP
        var hpBeforeGonVow = hero.Hp;
        GrantAndCast("triade_voto_absoluto", PosOf(hero.EntityId), 0);
        Assert.True(hero.Hp < hpBeforeGonVow, "Voto de Sacrifício do Gon deve sacrificar vida real.");
        Assert.True(hero.ShieldHp > 0, "Voto de Sacrifício deve ativar escudo/forma.");

        // 7. Hisoka Morow: Cabo Elástico Adesivo puxa inimigo distante para mais perto!
        var farDummy = new LiveActorState
        {
            EntityId = 202,
            CharacterId = "mob_anime_dummy_far",
            IsMonster = true,
            MonsterTemplateId = content.Monsters.Keys.First(),
            Name = "AlvoDistante",
            Level = 40,
            MaxHp = 100_000,
            Hp = 100_000,
            BaseAttackPower = 1
        };
        Assert.True(loop.TrySpawnActor(farDummy, new TileCoord(heroNow.X, heroNow.Y + 5, 0)));
        var distBeforePull = PosOf(hero.EntityId).ChebyshevDistance2D(PosOf(farDummy.EntityId));
        hero.UnlockedTreeSkillIds.Add("goma_cabo_adesivo");
        hero.PrimaryResource = hero.MaxPrimaryResource;
        hero.SkillCooldownUntilTick.Clear();
        hero.ExhaustUntilTick.Clear();
        hero.GlobalCooldownUntilTick = 0;
        loop.EnqueueIntent(hero.EntityId, new UseSkillIntentPacket("goma_cabo_adesivo", GridDirection.South, farDummy.EntityId, PosOf(farDummy.EntityId)));
        _ = loop.StepSingleTick();
        Assert.True(PosOf(hero.EntityId).ChebyshevDistance2D(PosOf(farDummy.EntityId)) < distBeforePull, "Cabo Elástico deve puxar o alvo em direção ao conjurador.");
    }
}
