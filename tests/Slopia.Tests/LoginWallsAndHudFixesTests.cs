using System.Net;
using Slopia.Client.Graphics;
using Slopia.Client.Network;
using Slopia.Client.UI;
using Slopia.Content;
using Slopia.Contracts;
using Slopia.Server;
using Xunit;

namespace Slopia.Tests;

public sealed class LoginWallsAndHudFixesTests
{
    [Fact]
    public void SetCombatModesIntent_ImmediatelyEmitsInventorySync_UpdatingClientHudStanceAndChase()
    {
        var content = LoadTestContent();
        var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
        StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

        var hero = new LiveActorState
        {
            EntityId = loop.AllocateEntityId(),
            CharacterId = "chr_stance_test",
            Name = "StanceTester",
            Hp = 150,
            MaxHp = 150
        };
        var spawnOutbox = new List<OutboundEnvelope>();
        Assert.True(loop.TrySpawnActor(hero, StarterRegionMapBuilder.TempleSpawn, outbox: spawnOutbox));

        var hud = new TibiaClientHudState(content);
        foreach (var env in spawnOutbox.Where(e => e.TargetEntityId == hero.EntityId))
            hud.ApplyServerPacket(env.Packet, 0.0);

        Assert.Equal(FightStance.Balanced, hud.Stance);
        Assert.Equal(ChaseMode.Stand, hud.Chase);

        // Clica em OFENSIVO + SEGUIR -> servidor deve responder InventorySyncPacket imediatamente no próximo tick
        loop.EnqueueIntent(hero.EntityId, new SetCombatModesIntentPacket(FightStance.Offensive, ChaseMode.Chase));
        var tickOutbox = loop.StepSingleTick();

        var invSync = tickOutbox
            .Where(e => e.TargetEntityId == hero.EntityId)
            .Select(e => e.Packet)
            .OfType<InventorySyncPacket>()
            .FirstOrDefault();

        Assert.NotNull(invSync);
        Assert.Equal(FightStance.Offensive, invSync!.Stance);
        Assert.Equal(ChaseMode.Chase, invSync.Chase);

        hud.ApplyServerPacket(invSync, 0.05);
        Assert.Equal(FightStance.Offensive, hud.Stance);
        Assert.Equal(ChaseMode.Chase, hud.Chase);

        // Alterna para DEFENSIVO + PARADO
        loop.EnqueueIntent(hero.EntityId, new SetCombatModesIntentPacket(FightStance.Defensive, ChaseMode.Stand));
        var tickOutbox2 = loop.StepSingleTick();
        var invSync2 = tickOutbox2
            .Where(e => e.TargetEntityId == hero.EntityId)
            .Select(e => e.Packet)
            .OfType<InventorySyncPacket>()
            .FirstOrDefault();

        Assert.NotNull(invSync2);
        hud.ApplyServerPacket(invSync2!, 0.10);
        Assert.Equal(FightStance.Defensive, hud.Stance);
        Assert.Equal(ChaseMode.Stand, hud.Chase);
    }

    [Fact]
    public void StoneWallAutoTiling_AndBaseFloorResolution_MatchTibia25DRules()
    {
        // Canto inferior direito (Norte + Oeste) => Corner
        Assert.Equal(StoneWallPiece.Corner, GpuSpriteCache.ResolveStoneWallPiece(hasNorth: true, hasSouth: false, hasWest: true, hasEast: false));
        // Parede vertical (Norte) => Vertical
        Assert.Equal(StoneWallPiece.Vertical, GpuSpriteCache.ResolveStoneWallPiece(hasNorth: true, hasSouth: true, hasWest: false, hasEast: false));
        // Parede horizontal (Oeste) => Horizontal
        Assert.Equal(StoneWallPiece.Horizontal, GpuSpriteCache.ResolveStoneWallPiece(hasNorth: false, hasSouth: false, hasWest: true, hasEast: true));
        // Canto superior esquerdo (Sul + Leste) e pilar isolado => Pillar
        Assert.Equal(StoneWallPiece.Pillar, GpuSpriteCache.ResolveStoneWallPiece(hasNorth: false, hasSouth: true, hasWest: false, hasEast: true));
        Assert.Equal(StoneWallPiece.Pillar, GpuSpriteCache.ResolveStoneWallPiece(hasNorth: false, hasSouth: false, hasWest: false, hasEast: false));

        // Piso base sob parede acompanha o ambiente
        Assert.Equal(TerrainTileKind.TownStone, GpuSpriteCache.ResolveWallBaseFloor(0, TerrainTileKind.StoneWall, TerrainTileKind.TownStone, TerrainTileKind.Grass, TerrainTileKind.Grass));
        Assert.Equal(TerrainTileKind.DungeonFloor, GpuSpriteCache.ResolveWallBaseFloor(-1, TerrainTileKind.StoneWall, TerrainTileKind.StoneWall, TerrainTileKind.StoneWall, TerrainTileKind.StoneWall));
        Assert.Equal(TerrainTileKind.WoodFloor, GpuSpriteCache.ResolveWallBaseFloor(1, TerrainTileKind.StoneWall, TerrainTileKind.StoneWall, TerrainTileKind.StoneWall, TerrainTileKind.StoneWall));
        Assert.Equal(TerrainTileKind.Grass, GpuSpriteCache.ResolveWallBaseFloor(0, TerrainTileKind.StoneWall, TerrainTileKind.Grass, TerrainTileKind.Grass, TerrainTileKind.Grass));
    }

    [Fact]
    public async Task Login_CreateCharacter_RejectDuplicateName_AndPersistPlayerDataAcrossSessions()
    {
        var content = LoadTestContent();
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_login_fix_{Guid.NewGuid():N}.db");
        try
        {
            var loop = new AuthoritativeWorldLoop(new HotReloadContentStore(content));
            StarterRegionMapBuilder.PopulateStarterRegion(loop.Grid);

            await using var store = new RelationalAccountStore(dbPath);
            await store.SyncSkillScopeRegistryAsync(content.Skills.Values.ToList());
            await using var server = new TcpRealtimeServer(IPAddress.Loopback, 0, loop, store);
            server.StartAcceptLoop();

            // 1. Cria conta e personagem
            await using (var client = new TcpGameClient())
            {
                await client.ConnectAsync("127.0.0.1", server.Port);
                await client.SendAsync(new AuthenticateAccountPacket("danilo_login", "SenhaSegura#1", content.ContentHash, RegisterIfMissing: true));
                var auth1 = await WaitForPacketAsync<AuthResultPacket>(client);
                Assert.True(auth1.Success);
                Assert.Empty(auth1.Characters);

                await client.SendAsync(new CreateCharacterIntentPacket("Kaelen", "breath_cadence", "umbral_vessel", "guerreiro"));
                var afterCreate = await WaitForPacketAsync<AuthResultPacket>(client);
                Assert.True(afterCreate.Success);
                Assert.Single(afterCreate.Characters);
                Assert.Equal("Kaelen", afterCreate.Characters[0].Name);

                // Tentar criar outro personagem com nome duplicado retorna erro sem derrubar a sessão
                await client.SendAsync(new CreateCharacterIntentPacket("Kaelen", "breath_cadence", "umbral_vessel", "guerreiro"));
                var dupErr = await WaitForPacketAsync<AuthResultPacket>(client);
                Assert.False(dupErr.Success);
                Assert.Equal("auth.character_name_taken", dupErr.ErrorCodeI18nKey);
                Assert.Single(dupErr.Characters);

                // Entra no mundo com o personagem criado
                await client.SendAsync(new SelectCharacterPacket(afterCreate.Characters[0].CharacterId));
                var enter = await WaitForPacketAsync<EnterWorldPacket>(client);
                Assert.True(enter.SelfEntityId > 0);
                _ = await WaitForPacketAsync<InventorySyncPacket>(client); // drena sync inicial do spawn

                // Altera configurações do personagem (Postura Ofensiva + Seguir + Tela Cheia=2) e processa 1 tick
                await client.SendAsync(new SetCombatModesIntentPacket(FightStance.Offensive, ChaseMode.Chase));
                await client.SendAsync(new UpdateCharacterSettingsIntentPacket(2));
                await Task.Delay(50);
                var tickOutbox = loop.StepSingleTick();
                await server.DispatchTickOutboxAsync(tickOutbox);
                var updatedInv = await WaitForPacketAsync<InventorySyncPacket>(client);
                Assert.Equal(FightStance.Offensive, updatedInv.Stance);
                Assert.Equal(ChaseMode.Chase, updatedInv.Chase);
            }

            // Aguarda checkpoint assíncrono de desconexão ser gravado no SQLite
            await Task.Delay(200);

            // 2. Reconecta apenas com Login (RegisterIfMissing: false) e confirma que o personagem salvo E suas configurações persistem!
            await using (var client2 = new TcpGameClient())
            {
                await client2.ConnectAsync("127.0.0.1", server.Port);
                await client2.SendAsync(new AuthenticateAccountPacket("danilo_login", "SenhaSegura#1", content.ContentHash, RegisterIfMissing: false));
                var auth2 = await WaitForPacketAsync<AuthResultPacket>(client2);
                Assert.True(auth2.Success);
                Assert.Single(auth2.Characters);
                Assert.Equal("Kaelen", auth2.Characters[0].Name);
                Assert.Equal("guerreiro", auth2.Characters[0].VocationId);

                // Entra no mundo novamente e verifica que Postura=Offensive, Perseguição=Chase e DisplayMode=2 (Tela Cheia) foram restaurados
                await client2.SendAsync(new SelectCharacterPacket(auth2.Characters[0].CharacterId));
                _ = await WaitForPacketAsync<EnterWorldPacket>(client2);
                var restoredSettings = await WaitForPacketAsync<CharacterSettingsSyncPacket>(client2);
                Assert.Equal((byte)2, restoredSettings.DisplayMode);
                var restoredInv = await WaitForPacketAsync<InventorySyncPacket>(client2);
                Assert.Equal(FightStance.Offensive, restoredInv.Stance);
                Assert.Equal(ChaseMode.Chase, restoredInv.Chase);
            }

            await Task.Delay(150);

            // 2b. Reconecta para excluir o personagem pela tela de seleção e confirmar que a lista fica vazia
            await using (var client2b = new TcpGameClient())
            {
                await client2b.ConnectAsync("127.0.0.1", server.Port);
                await client2b.SendAsync(new AuthenticateAccountPacket("danilo_login", "SenhaSegura#1", content.ContentHash, RegisterIfMissing: false));
                var auth2b = await WaitForPacketAsync<AuthResultPacket>(client2b);
                Assert.Single(auth2b.Characters);

                await client2b.SendAsync(new DeleteCharacterIntentPacket(auth2b.Characters[0].CharacterId));
                var afterDelete = await WaitForPacketAsync<AuthResultPacket>(client2b);
                Assert.True(afterDelete.Success);
                Assert.Empty(afterDelete.Characters);
            }

            // 3. Confirma senha mínima de 3 caracteres (rejeita 2, aceita 3)
            await using (var client3 = new TcpGameClient())
            {
                await client3.ConnectAsync("127.0.0.1", server.Port);
                await client3.SendAsync(new AuthenticateAccountPacket("curta", "12", content.ContentHash, RegisterIfMissing: true));
                var tooShort = await WaitForPacketAsync<AuthResultPacket>(client3);
                Assert.False(tooShort.Success);

                await client3.SendAsync(new AuthenticateAccountPacket("curta", "123", content.ContentHash, RegisterIfMissing: true));
                var ok3 = await WaitForPacketAsync<AuthResultPacket>(client3);
                Assert.True(ok3.Success);
            }
        }
        finally
        {
            if (File.Exists(dbPath))
                try { File.Delete(dbPath); } catch { }
        }
    }

    [Fact]
    public void LoginScreenController_TransitionsAndAddressParsing_WorkCorrectly()
    {
        Assert.True(LoginScreenController.TryParseServerAddress("127.0.0.1:7171", out var h1, out var p1));
        Assert.Equal("127.0.0.1", h1);
        Assert.Equal(7171, p1);

        Assert.True(LoginScreenController.TryParseServerAddress("localhost", out var h2, out var p2));
        Assert.Equal("localhost", h2);
        Assert.Equal(7171, p2);

        Assert.False(LoginScreenController.TryParseServerAddress("127.0.0.1:99999", out _, out _));

        var ctrl = new LoginScreenController();
        Assert.Equal(LoginScreenStage.AuthForm, ctrl.Stage);

        ctrl.HandleAuthResult(new AuthResultPacket(false, "auth.invalid_credentials", string.Empty, []));
        Assert.True(ctrl.StatusIsError);
        Assert.Equal(LoginScreenStage.AuthForm, ctrl.Stage);

        var ch = new AccountCharacterEntry("chr_1", "Aurelio", 5, "breath_cadence", "umbral_vessel", "guerreiro");
        ctrl.HandleAuthResult(new AuthResultPacket(true, string.Empty, "acc_1", [ch]));
        Assert.False(ctrl.StatusIsError);
        Assert.Equal(LoginScreenStage.CharacterSelect, ctrl.Stage);
        Assert.Single(ctrl.Characters);
    }

    [Fact]
    public void RadialSkillTree_ComputesSingleUnifiedLayout_AndSupportsCtrlZoomAndMiddleDragPan()
    {
        var content = LoadTestContent();
        var variantIds = content.TreeVariants.Keys.OrderBy(k => k, StringComparer.Ordinal).Take(6).ToList();
        Assert.Equal(6, variantIds.Count);

        var tree = new CharacterTreeSyncPacket(
            "guerreiro",
            12345UL,
            0,
            150,
            0,
            250,
            variantIds,
            [],
            []);

        var placements = SkillTreeModalController.ComputeRadialLayout(tree, content);
        Assert.NotEmpty(placements);

        // Todos os 6 caminhos devem estar presentes no mesmo canvas radial, partindo do centro para fora
        var distinctPaths = placements.Values.Select(p => p.PathIndex).Distinct().OrderBy(i => i).ToList();
        Assert.Equal([0, 1, 2, 3, 4, 5], distinctPaths);
        Assert.All(placements.Values, p => Assert.True(p.WorldPosition.Length() >= 130f));

        // Garante que nenhum par de nós se sobreponha (folga visual limpa desde os nós iniciais)
        var nonBridgeNodes = placements.Values.Where(p => !p.IsBridge).ToList();
        for (var i = 0; i < nonBridgeNodes.Count; i++)
        {
            for (var j = i + 1; j < nonBridgeNodes.Count; j++)
            {
                var dist = Microsoft.Xna.Framework.Vector2.Distance(nonBridgeNodes[i].WorldPosition, nonBridgeNodes[j].WorldPosition);
                var minAllowed = nonBridgeNodes[i].BaseRadius + nonBridgeNodes[j].BaseRadius + 6f;
                Assert.True(dist >= minAllowed, $"Nos {nonBridgeNodes[i].Id} e {nonBridgeNodes[j].Id} muito proximos: {dist:F1}px < {minAllowed:F1}px");
            }
        }

        // Garante que todas as ligações pai -> filho fluam estritamente do centro para fora
        foreach (var vid in variantIds)
        {
            foreach (var node in content.TreeVariants[vid].Nodes)
            {
                var childDist = placements[node.NodeId].WorldPosition.Length();
                foreach (var pid in node.ParentNodeIds)
                {
                    if (placements.TryGetValue(pid, out var parentPl))
                        Assert.True(childDist > parentPl.WorldPosition.Length(), $"Ligacao {pid} -> {node.NodeId} nao flui para fora.");
                }
            }
        }

        // Zoom com Ctrl+Scroll (mantendo ponto sob cursor) e pan com arrasto do botão do meio
        var modal = new SkillTreeModalController();
        var initialZoom = modal.Zoom;
        var canvasCenter = new Microsoft.Xna.Framework.Vector2(400f, 300f);
        var mousePt = new Microsoft.Xna.Framework.Vector2(520f, 240f);
        modal.ApplyZoomAtScreenPoint(120, mousePt, canvasCenter);
        Assert.True(modal.Zoom > initialZoom);

        var panBeforeDrag = modal.PanOffset;
        modal.ApplyPanDelta(new Microsoft.Xna.Framework.Vector2(35f, -80f));
        Assert.Equal(panBeforeDrag.X + 35f, modal.PanOffset.X, precision: 2);
        Assert.Equal(panBeforeDrag.Y - 80f, modal.PanOffset.Y, precision: 2);

        modal.ResetCamera();
        Assert.Equal(SkillTreeModalController.DefaultZoom, modal.Zoom);
        Assert.Equal(Microsoft.Xna.Framework.Vector2.Zero, modal.PanOffset);
    }

    [Fact]
    public void SkillTreeRadialLayout_ShouldHaveZeroEdgeNodeClip_AndZeroEdgeCrossings_AcrossAllVariantsAndBridges()
    {
        var content = LoadTestContent();
        var allVariants = content.TreeVariants.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        Assert.True(allVariants.Count >= 57);

        // Testa cenários com 1, 2, 3, 4, 5 e 6 caminhos (incluindo TODAS as 57 variantes em blocos de 6) + pontes visíveis
        var scenarios = new List<List<string>>
        {
            allVariants.Take(1).ToList(),
            allVariants.Take(2).ToList(),
            allVariants.Take(3).ToList(),
            allVariants.Take(4).ToList(),
            allVariants.Take(5).ToList()
        };
        for (var i = 0; i < allVariants.Count; i += 6)
            scenarios.Add(allVariants.Skip(i).Take(6).ToList());

        foreach (var variantGroup in scenarios)
        {
            var visibleBridges = variantGroup
                .SelectMany(vid => content.TreeVariants[vid].Bridges.Select(b => b.BridgeId))
                .ToList();

            var tree = new CharacterTreeSyncPacket(
                "guerreiro",
                77777UL,
                0,
                150,
                0,
                250,
                variantGroup,
                [],
                visibleBridges);

            var placements = SkillTreeModalController.ComputeRadialLayout(tree, content);
            var nodes = placements.Values.ToList();

            // 1. Nenhum par de nós (incluindo pontes) pode se sobrepor
            for (var i = 0; i < nodes.Count; i++)
            {
                for (var j = i + 1; j < nodes.Count; j++)
                {
                    var dist = Microsoft.Xna.Framework.Vector2.Distance(nodes[i].WorldPosition, nodes[j].WorldPosition);
                    var minAllowed = nodes[i].BaseRadius + nodes[j].BaseRadius + 6f;
                    Assert.True(
                        dist >= minAllowed,
                        $"Sobreposicao em cenario {variantGroup.Count} caminhos: {nodes[i].Id} e {nodes[j].Id} ({dist:F1}px < {minAllowed:F1}px)");
                }
            }

            // Monta TODAS as arestas desenhadas no canvas (Origem -> Raiz, Pai -> Filho, Ancora -> Ponte)
            var edges = new List<(string FromId, string ToId, Microsoft.Xna.Framework.Vector2 A, Microsoft.Xna.Framework.Vector2 B)>();
            foreach (var vid in variantGroup)
            {
                var variant = content.TreeVariants[vid];
                foreach (var n in variant.Nodes)
                {
                    var childPos = placements[n.NodeId].WorldPosition;
                    if (n.ParentNodeIds.Count == 0)
                    {
                        edges.Add(("__ORIGIN__", n.NodeId, Microsoft.Xna.Framework.Vector2.Zero, childPos));
                    }
                    else
                    {
                        foreach (var pid in n.ParentNodeIds)
                        {
                            if (placements.TryGetValue(pid, out var pPl))
                            {
                                Assert.True(childPos.Length() > pPl.WorldPosition.Length(), $"Aresta {pid} -> {n.NodeId} nao flui para fora.");
                                edges.Add((pid, n.NodeId, pPl.WorldPosition, childPos));
                            }
                        }
                    }
                }

                foreach (var br in variant.Bridges)
                {
                    if (placements.TryGetValue(br.BridgeId, out var brPl) && placements.TryGetValue(br.AnchorNodeId, out var anPl))
                    {
                        Assert.True(brPl.WorldPosition.Length() > anPl.WorldPosition.Length(), $"Ponte {br.BridgeId} nao flui para fora da ancora {br.AnchorNodeId}.");
                        edges.Add((br.AnchorNodeId, br.BridgeId, anPl.WorldPosition, brPl.WorldPosition));
                    }
                }
            }

            // 2. NENHUMA linha pode cortar ou encostar em outra skill/melhoria/ponte!
            foreach (var edge in edges)
            {
                foreach (var w in nodes)
                {
                    if (string.Equals(w.Id, edge.FromId, StringComparison.Ordinal) ||
                        string.Equals(w.Id, edge.ToId, StringComparison.Ordinal))
                        continue;

                    var distToSeg = DistancePointToSegment(w.WorldPosition, edge.A, edge.B);
                    var minClear = w.BaseRadius + 10f;
                    Assert.True(
                        distToSeg >= minClear,
                        $"Linha ({edge.FromId} -> {edge.ToId}) cortou o no {w.Id} (dist={distToSeg:F1}px < {minClear:F1}px) em cenario de {variantGroup.Count} caminhos!");
                }
            }

            // 3. NENHUM par de arestas não-adjacentes pode se cruzar!
            for (var i = 0; i < edges.Count; i++)
            {
                var e1 = edges[i];
                for (var j = i + 1; j < edges.Count; j++)
                {
                    var e2 = edges[j];
                    if (e1.FromId == e2.FromId || e1.FromId == e2.ToId || e1.ToId == e2.FromId || e1.ToId == e2.ToId)
                        continue;

                    Assert.False(
                        SegmentsIntersect(e1.A, e1.B, e2.A, e2.B),
                        $"Arestas cruzadas em cenario {variantGroup.Count} caminhos: ({e1.FromId}->{e1.ToId}) x ({e2.FromId}->{e2.ToId})");
                }
            }
        }
    }

    private static float DistancePointToSegment(
        Microsoft.Xna.Framework.Vector2 p,
        Microsoft.Xna.Framework.Vector2 a,
        Microsoft.Xna.Framework.Vector2 b)
    {
        var ab = b - a;
        var lenSq = ab.LengthSquared();
        if (lenSq < 0.0001f)
            return Microsoft.Xna.Framework.Vector2.Distance(p, a);
        var t = Math.Clamp(Microsoft.Xna.Framework.Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
        return Microsoft.Xna.Framework.Vector2.Distance(p, a + (ab * t));
    }

    private static bool SegmentsIntersect(
        Microsoft.Xna.Framework.Vector2 p1,
        Microsoft.Xna.Framework.Vector2 p2,
        Microsoft.Xna.Framework.Vector2 q1,
        Microsoft.Xna.Framework.Vector2 q2)
    {
        static float Cross(Microsoft.Xna.Framework.Vector2 o, Microsoft.Xna.Framework.Vector2 a, Microsoft.Xna.Framework.Vector2 b)
            => ((a.X - o.X) * (b.Y - o.Y)) - ((a.Y - o.Y) * (b.X - o.X));

        var d1 = Cross(q1, q2, p1);
        var d2 = Cross(q1, q2, p2);
        var d3 = Cross(p1, p2, q1);
        var d4 = Cross(p1, p2, q2);

        return ((d1 > 0.01f && d2 < -0.01f) || (d1 < -0.01f && d2 > 0.01f)) &&
               ((d3 > 0.01f && d4 < -0.01f) || (d3 < -0.01f && d4 > 0.01f));
    }

    private static async Task<T> WaitForPacketAsync<T>(TcpGameClient client, int timeoutMs = 4000) where T : class, IWirePacket
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            while (client.TryDequeuePacket(out var pkt) && pkt is not null)
            {
                if (pkt is T typed)
                    return typed;
            }
            await Task.Delay(15);
        }

        throw new TimeoutException($"Timeout aguardando pacote {typeof(T).Name}.");
    }

    private static ImmutableWorldContent LoadTestContent()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            var dataDir = Path.Combine(dir.FullName, "data");
            if (File.Exists(Path.Combine(dataDir, "i18n", "pt-BR.json")))
                return ContentBundleCompiler.LoadFromDirectory(dataDir);
        }

        throw new DirectoryNotFoundException("Diretório 'data/' não encontrado.");
    }
}
