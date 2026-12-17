using Slopia.Core.Classes;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Core.World.ClassWorldMechanics;
using Slopia.Server.Persistence;
using Slopia.Server.World;
using Xunit;

namespace Slopia.Tests;

public sealed class ClassWorldMechanicsV6Tests
{
    public static IEnumerable<object[]> All36ClassIds()
    {
        var catalog = ClassCatalog.LoadDefault();
        foreach (var cls in catalog.All)
            yield return [cls.Id];
    }

    [Fact]
    public void All36Classes_Have36DistinctWorldGameplayMechanics_AndSafeDualClassCaps()
    {
        var catalog = ClassCatalog.LoadDefault();
        Assert.Equal(36, catalog.All.Count);
        Assert.Equal(36, WorldClassMechanicRegistry.Count);

        var types = new HashSet<Type>();
        var effectKinds = new HashSet<FieldAbilityEffectKind>();
        foreach (var cls in catalog.All)
        {
            var mech = WorldClassMechanicRegistry.GetRequired(cls.Id);
            Assert.Equal(cls.Id, mech.ClassId);
            Assert.False(string.IsNullOrWhiteSpace(mech.PassiveName));
            Assert.False(string.IsNullOrWhiteSpace(mech.PassiveDescription));
            Assert.False(string.IsNullOrWhiteSpace(mech.FieldAbilityName));
            Assert.False(string.IsNullOrWhiteSpace(mech.FieldAbilityDescription));
            Assert.True(mech.FieldCooldownTicks >= 100);
            Assert.True(types.Add(mech.GetType()), $"Classe '{cls.Id}' reutilizou mecânica de mundo duplicada!");

            var res = mech.ExecuteFieldAbility(new WorldFieldActionContext(
                "p1", 25, 10, 10, 0, 1, 0, BiomeType.Forest, false, false, 0, 0, 0, 42));
            Assert.True(res.Success);
            Assert.True(effectKinds.Add(res.EffectKind), $"Classe '{cls.Id}' compartilhou FieldAbilityEffectKind {res.EffectKind}!");
        }
        Assert.Equal(36, types.Count);
        Assert.Equal(36, effectKinds.Count);

        // Testa tetos anti-exploit ao combinar 2 classes fortes no overworld
        var combined = WorldPassiveModifiers.Combine(
            new WorldPassiveModifiers { ShopDiscountPercent = 0.20, AggroRadiusMultiplier = 0.50, ExtraGoldPercent = 0.35 },
            new WorldPassiveModifiers { ShopDiscountPercent = 0.20, AggroRadiusMultiplier = 0.50, ExtraGoldPercent = 0.35 });
        Assert.True(combined.ShopDiscountPercent <= 0.25);
        Assert.True(combined.AggroRadiusMultiplier >= 0.45);
        Assert.True(combined.ExtraGoldPercent <= 0.40);
    }

    [Fact]
    public void All36WorldMechanics_ExecuteAuthoritativelyInWorldSimulation_WithCooldownEnforcement()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"slopia_wm_all36_{Guid.NewGuid():N}.db");
        try
        {
            var db = new WorldDatabase(dbPath);
            var classes = ClassCatalog.LoadDefault();
            var sim = new WorldSimulation(db, classes, mapSeed: 2026, rngSeed: 42);

            var idx = 0;
            foreach (var cls in classes.All)
            {
                idx++;
                var (player, _) = sim.ConnectPlayer($"H{idx:00}_{cls.Id[..Math.Min(8, cls.Id.Length)]}", cls.Id);
                var playerId = player.Record.Id;

                // Aciona Habilidade de Campo da Classe Especializada (Slot 1 = [G])
                sim.EnqueueCommand(playerId, new UseClassFieldSkillIntent(SlotIndex: 1, DirX: 1, DirY: 0));
                var outbox = sim.StepTick();

                var fieldEvt = outbox
                    .Where(o => o.PlayerId == playerId)
                    .Select(o => o.Message)
                    .OfType<FieldEffectEventMessage>()
                    .FirstOrDefault();

                Assert.NotNull(fieldEvt);
                Assert.Equal(cls.Id, fieldEvt!.ClassId);
                Assert.True(fieldEvt.CooldownSecondsRemaining >= 1);
                Assert.False(string.IsNullOrWhiteSpace(fieldEvt.Message));

                // Tentar usar novamente durante recarga deve ser rejeitado autoritativamente pelo servidor!
                sim.EnqueueCommand(playerId, new UseClassFieldSkillIntent(SlotIndex: 1, DirX: 1, DirY: 0));
                var outbox2 = sim.StepTick();
                Assert.Contains(outbox2, o => o.PlayerId == playerId && o.Message is ErrorMessage);

                sim.DisconnectPlayer(playerId);
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }
}
