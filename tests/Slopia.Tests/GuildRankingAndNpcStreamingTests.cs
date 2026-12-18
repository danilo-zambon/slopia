using Slopia.AI;
using Slopia.Core.Classes;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.AI;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class GuildRankingAndNpcStreamingTests
{
    [Fact]
    public void GuildSystem_AtomicCreationVaultAuditPermissionsAndChat_WorkEndToEnd()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_gld_{Guid.NewGuid():N}.db");
        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var (leader, _) = sim.ConnectPlayer("LiderAlpha", "paladino");
            var (member, _) = sim.ConnectPlayer("MembroBeta", "ladino");
            leader.Record.Gold = 500;
            member.Record.Gold = 250;
            var item = ProceduralItemGenerator.RollLootDrop(10, new Random(5));
            leader.Record.Inventory.Add(item);
            db.SavePlayer(leader.Record);
            db.SavePlayer(member.Record);

            // 1. Fundar Guilda atomicamente (200g)
            sim.EnqueueCommand(leader.Record.Id, new GuildIntent("create", "Ordem Estelar", "EST"));
            sim.StepTick();
            Assert.Equal("EST", leader.Record.GuildTag);
            Assert.Equal(300, leader.Record.Gold);

            // 2. Convidar e aceitar membro
            sim.EnqueueCommand(leader.Record.Id, new GuildIntent("invite", member.Record.Name));
            sim.StepTick();
            sim.EnqueueCommand(member.Record.Id, new GuildIntent("accept"));
            sim.StepTick();
            Assert.Equal("EST", member.Record.GuildTag);

            // 3. Depósito atômico de ouro + item no Cofre da Guilda
            sim.EnqueueCommand(leader.Record.Id, new GuildIntent("deposit_gold", GoldAmount: 150));
            sim.EnqueueCommand(leader.Record.Id, new GuildIntent("deposit_item", item.Id));
            sim.StepTick();
            Assert.Equal(150, leader.Record.Gold);
            Assert.DoesNotContain(leader.Record.Inventory, i => i.Id == item.Id);

            // 4. Membro comum NÃO pode sacar do Cofre (apenas Oficial/Líder!)
            sim.EnqueueCommand(member.Record.Id, new GuildIntent("withdraw_gold", GoldAmount: 50));
            var outDenied = sim.StepTick();
            Assert.Contains(outDenied, o => o.PlayerId == member.Record.Id && o.Message is ErrorMessage);

            // 5. Promover membro a Oficial permite sacar + registra log auditável!
            sim.EnqueueCommand(leader.Record.Id, new GuildIntent("promote", member.Record.Id));
            sim.StepTick();
            sim.EnqueueCommand(member.Record.Id, new GuildIntent("withdraw_gold", GoldAmount: 50));
            var outOk = sim.StepTick();
            Assert.Equal(300, member.Record.Gold);
            var gMsg = outOk.Where(o => o.PlayerId == member.Record.Id).Select(o => o.Message).OfType<GuildStateMessage>().Last();
            Assert.NotNull(gMsg.Guild);
            Assert.Equal(100, gMsg.Guild!.VaultGold);
            Assert.True(gMsg.Guild.RecentLog.Count >= 3);

            // 6. Canal /guild entrega apenas para membros da Guilda
            sim.EnqueueCommand(leader.Record.Id, new ChatSendIntent("/guild Avancar para a Raid!"));
            var chatOut = sim.StepTick();
            Assert.Contains(chatOut, o => o.PlayerId == member.Record.Id && o.Message is LogMessage lm && lm.Text.Contains("[GUILD] [EST]"));

            sim.DisconnectPlayer(leader.Record.Id);
            sim.DisconnectPlayer(member.Record.Id);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }

    [Fact]
    public void Ranking_ReturnsTopLevel_BestRaidTimes_AndTopHunters()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_rank_{Guid.NewGuid():N}.db");
        try
        {
            var classes = ClassCatalog.LoadDefault();
            var db = new WorldDatabase(dbPath);
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var (p1, _) = sim.ConnectPlayer("Campeao1", "guerreiro");
            p1.Record.Level = 55;
            db.SavePlayer(p1.Record);
            db.RecordRaidClearAtomic(p1.Record, "raid_cinzas", clearSeconds: 185);
            for (var k = 0; k < 12; k++)
                db.IncrementBestiaryKill(p1.Record.Id, "Dragao das Cinzas", BiomeType.Volcano, "Caldeira", 'D', "#FF4444");

            sim.EnqueueCommand(p1.Record.Id, new ChatSendIntent("/ranking"));
            var outbox = sim.StepTick();
            var rankMsg = outbox.Where(o => o.PlayerId == p1.Record.Id).Select(o => o.Message).OfType<RankingStateMessage>().FirstOrDefault();
            Assert.NotNull(rankMsg);
            Assert.Contains(rankMsg!.TopLevel, e => e.PlayerName == "Campeao1" && e.MetricValue == 55);
            Assert.Contains(rankMsg.BestRaidTimes, e => e.PlayerName == "Campeao1" && e.MetricValue == 185);
            Assert.Contains(rankMsg.TopHunters, e => e.PlayerName == "Campeao1" && e.MetricValue == 12);

            sim.DisconnectPlayer(p1.Record.Id);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }

    [Fact]
    public async Task NpcDialogueStreaming_OfflineFallback_EmitsChunksAndFinalCompleteEvent()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_stream_{Guid.NewGuid():N}.db");
        try
        {
            var db = new WorldDatabase(dbPath);
            var opts = new AiOptions { Enabled = false };
            var llm = new OpenAiCompatibleLlmClient(new HttpClient(), opts);
            var prompts = new PromptRegistry(Path.Combine(AppContext.BaseDirectory, "data", "ai-prompts"));
            var ai = new LocalAiContentService(llm, prompts, opts);
            var dispatcher = new AiJobDispatcher();

            var job = new NpcDialogueJob(
                "p1", "npc_bram", "Bram, o Ferreiro", "Blacksmith", "Rude mas justo", 10,
                "Vila de Slopia em paz", "Precos normais", ["none", "open_shop", "small_discount"], "Ola ferreiro!");

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await dispatcher.ProcessJobAsync(job, ai, ClassCatalog.LoadDefault(), db, new Random(42), cts.Token);

            var events = dispatcher.DrainCompleted();
            var chunks = events.OfType<NpcDialogueStreamChunkEvent>().ToList();
            var finalEvt = events.OfType<NpcDialogueGeneratedEvent>().SingleOrDefault();

            Assert.True(chunks.Count >= 2, "Deve emitir chunks progressivos + marcador IsComplete.");
            Assert.Contains(chunks, c => c.IsComplete);
            Assert.NotNull(finalEvt);
            Assert.False(string.IsNullOrWhiteSpace(finalEvt!.Reply));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }
}
