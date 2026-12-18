using Slopia.AI;
using Slopia.Core.Effects;
using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Server.World;

public sealed partial class WorldSimulation
{
    public const int DepotMaxSlots = 48;

    private static readonly List<ForgeRecipeDto> StaticForgeRecipes =
    [
        new("craft_elixir", "Elixir Supremo", "Consumivel BTA (+200 HP, +120 MP, purifica debuffs).", 60, 2, 0),
        new("craft_bomb", "Bomba Alquimica de Fogo", "Consumivel tatico BTA (85 dano Fogo + Queimadura).", 35, 1, 1),
        new("craft_rare_gear", "Forjar Equipamento Raro", "Forja equipamento Raro do seu nivel com habilidade garantida.", 180, 2, 3),
        new("ench_flame", "Encantar: Chama Eterna", "Imbui passiva de Queimadura validada pelo PowerBudgetValidator.", 120, 2, 1),
        new("ench_frost", "Encantar: Gelo Cortante", "Imbui passiva de Lentidao/Atraso BTA validada pelo PowerBudgetValidator.", 120, 2, 1),
        new("ench_aegis", "Encantar: Egide Sagrada", "Imbui passiva de Escudo ao sofrer golpe validada pelo PowerBudgetValidator.", 140, 3, 1),
        new("ench_chrono", "Encantar: Fluxo Temporal", "Imbui passiva de ganho de BTA ao acertar validada pelo PowerBudgetValidator.", 150, 3, 2)
    ];

    private bool IsPlayerInTownOrNearForgeLocked(ConnectedPlayer player)
    {
        if (player.InstanceId is not null)
            return false;
        if (Map.GetZoneType(player.Record.X, player.Record.Y, player.Record.Z) == ZoneType.SafeTown)
            return true;
        for (var dy = -2; dy <= 2; dy++)
        {
            for (var dx = -2; dx <= 2; dx++)
            {
                if (Map.GetTile(player.Record.X + dx, player.Record.Y + dy, player.Record.Z) == TileType.Forge)
                    return true;
            }
        }
        return false;
    }

    private void HandleDepotActionLocked(ConnectedPlayer player, DepotActionIntent intent, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Nao e possivel acessar o Depot durante combate.")));
            return;
        }
        if (Map.GetZoneType(player.Record.X, player.Record.Y, player.Record.Z) != ZoneType.SafeTown)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("O Depot Seguro so pode ser acessado dentro das Cidades Seguras.")));
            return;
        }

        var action = (intent.Action ?? "open").Trim().ToLowerInvariant();
        switch (action)
        {
            case "open":
            {
                var (gold, items) = _database.LoadDepot(player.Record.Id);
                outbox.Add(new OutboundMessage(player.Record.Id, new DepotStateMessage(gold, items, DepotMaxSlots, "Depot Seguro aberto.")));
                break;
            }
            case "deposit_gold":
            case "withdraw_gold":
            {
                var delta = action == "deposit_gold" ? Math.Abs(intent.GoldAmount) : -Math.Abs(intent.GoldAmount);
                var (ok, msg, newGold) = _database.TransferDepotGoldAtomic(player.Record, delta);
                var (_, items) = _database.LoadDepot(player.Record.Id);
                outbox.Add(new OutboundMessage(player.Record.Id, ok ? new LogMessage("system", $"[Depot] {msg}") : new ErrorMessage(msg)));
                outbox.Add(new OutboundMessage(player.Record.Id, new DepotStateMessage(newGold, items, DepotMaxSlots, msg)));
                if (ok) outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
                break;
            }
            case "deposit_item":
            case "withdraw_item":
            {
                if (string.IsNullOrWhiteSpace(intent.ItemId))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Selecione um item valido.")));
                    return;
                }
                var toDepot = action == "deposit_item";
                var (ok, msg, items, gold) = _database.TransferDepotItemAtomic(player.Record, intent.ItemId, toDepot, DepotMaxSlots);
                outbox.Add(new OutboundMessage(player.Record.Id, ok ? new LogMessage("system", $"[Depot] {msg}") : new ErrorMessage(msg)));
                outbox.Add(new OutboundMessage(player.Record.Id, new DepotStateMessage(gold, items, DepotMaxSlots, msg)));
                if (ok) outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
                break;
            }
        }
    }

    private void HandleForgeActionLocked(ConnectedPlayer player, ForgeActionIntent intent, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Nao e possivel usar a Forja durante combate.")));
            return;
        }
        if (!IsPlayerInTownOrNearForgeLocked(player))
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Aproxime-se de uma Forja ou entre em uma Cidade Segura.")));
            return;
        }

        var action = (intent.Action ?? "open").Trim().ToLowerInvariant();
        string? note = null;

        switch (action)
        {
            case "open":
                note = "Forja Arcana pronta (+1..+10, Desencantar, Forjar e Encantar).";
                break;

            case "disenchant":
            {
                var item = player.Record.Inventory.FirstOrDefault(i =>
                    i.Id.Equals(intent.TargetItemId, StringComparison.OrdinalIgnoreCase) && !i.IsMaterial && !i.IsConsumable);
                if (item is null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Selecione um equipamento na mochila para desencantar.")));
                    return;
                }
                var essencesGranted = Math.Clamp(1 + (int)item.Rarity, 1, 6);
                player.Record.Inventory.Remove(item);
                for (var e = 0; e < essencesGranted; e++)
                    player.Record.Inventory.Add(ProceduralItemGenerator.CreateForgeMaterial(BiomeType.ArcaneRuins, player.Record.Level, _rng, forceEssence: true));
                _database.SavePlayer(player.Record);
                note = $"Desencantou [{item.Name}] em +{essencesGranted} Essencia(s) Arcana(s)!";
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Forja] {note}")));
                break;
            }

            case "upgrade":
            {
                var target = FindEquippableOwnedItem(player, intent.TargetItemId);
                if (target is null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Equipamento nao encontrado para aprimorar.")));
                    return;
                }
                if (target.UpgradeLevel >= 10)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Este equipamento ja atingiu o nivel maximo (+10)!")));
                    return;
                }

                var nextLv = target.UpgradeLevel + 1;
                var goldCost = ComputeUpgradeGoldCost(nextLv);
                var oreCost = nextLv >= 6 ? 2 : 1;
                var essCost = nextLv >= 4 ? 1 : 0;

                if (player.Record.Gold < goldCost || CountForgeMaterials(player, isEssence: false) < oreCost || CountForgeMaterials(player, isEssence: true) < essCost)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Recursos insuficientes: requer {goldCost}g, {oreCost} Minerio(s) e {essCost} Essencia(s).")));
                    return;
                }

                player.Record.Gold -= goldCost;
                ConsumeForgeMaterials(player, isEssence: false, oreCost);
                ConsumeForgeMaterials(player, isEssence: true, essCost);

                var successChance = ComputeUpgradeSuccessChance(nextLv);
                var succeeded = _rng.NextDouble() <= successChance;
                if (succeeded)
                {
                    target.UpgradeLevel = nextLv;
                    RecalculatePlayerStats(player, clampVitals: true);
                    note = $"SUCESSO! [{target.Name}] aprimorado para +{nextLv}!";
                }
                else
                {
                    note = $"A forja falhou ({(int)(successChance * 100)}% chance), mas [{target.Name}] permaneceu intacto em +{target.UpgradeLevel}.";
                }
                _database.SavePlayer(player.Record);
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Forja] {note}")));
                break;
            }

            case "craft":
            {
                var rec = StaticForgeRecipes.FirstOrDefault(r => r.RecipeId.Equals(intent.RecipeOrEnchantId, StringComparison.OrdinalIgnoreCase));
                if (rec is null || !rec.RecipeId.StartsWith("craft_", StringComparison.Ordinal))
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Receita de forja invalida.")));
                    return;
                }
                if (player.Record.Gold < rec.GoldCost || CountForgeMaterials(player, true) < rec.EssenceCost || CountForgeMaterials(player, false) < rec.OreCost)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Requer {rec.GoldCost}g, {rec.EssenceCost} Essencia(s) e {rec.OreCost} Minerio(s).")));
                    return;
                }

                player.Record.Gold -= rec.GoldCost;
                ConsumeForgeMaterials(player, true, rec.EssenceCost);
                ConsumeForgeMaterials(player, false, rec.OreCost);

                ItemInstance crafted = rec.RecipeId switch
                {
                    "craft_elixir" => ProceduralItemGenerator.CreateBattleConsumable("elixir"),
                    "craft_bomb" => ProceduralItemGenerator.CreateBattleConsumable("fire_bomb"),
                    _ => ForceMinRarityLoot(player.Record.Level, ItemRarity.Raro, _rng)
                };
                player.Record.Inventory.Add(crafted);
                _database.SavePlayer(player.Record);
                note = $"Forjou [{crafted.Name}] com sucesso!";
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Forja] {note}")));
                break;
            }

            case "enchant":
            {
                var target = FindEquippableOwnedItem(player, intent.TargetItemId);
                var rec = StaticForgeRecipes.FirstOrDefault(r => r.RecipeId.Equals(intent.RecipeOrEnchantId, StringComparison.OrdinalIgnoreCase) && r.RecipeId.StartsWith("ench_", StringComparison.Ordinal));
                if (target is null || rec is null)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Selecione equipamento e encantamento validos.")));
                    return;
                }
                if (player.Record.Gold < rec.GoldCost || CountForgeMaterials(player, true) < rec.EssenceCost || CountForgeMaterials(player, false) < rec.OreCost)
                {
                    outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Requer {rec.GoldCost}g, {rec.EssenceCost} Essencia(s) e {rec.OreCost} Minerio(s).")));
                    return;
                }

                player.Record.Gold -= rec.GoldCost;
                ConsumeForgeMaterials(player, true, rec.EssenceCost);
                ConsumeForgeMaterials(player, false, rec.OreCost);

                var rawSkill = BuildRawEnchantSkill(rec.RecipeId);
                var validated = PowerBudgetValidator.ValidateAndNormalize(rawSkill, player.Record.Level, tierOrRarityMultiplier: 1.15);

                // Substitui o item com o novo GrantedSkill validado e EnchantmentName
                var enchanted = new ItemInstance
                {
                    Id = target.Id,
                    Name = target.Name,
                    Description = $"{target.Description} [Encantado: {validated.Skill.Name}]".Trim(),
                    Slot = target.Slot,
                    HandRule = target.HandRule,
                    Rarity = target.Rarity,
                    RequiredLevel = target.RequiredLevel,
                    BonusAtk = target.BonusAtk,
                    BonusDef = target.BonusDef,
                    BonusMatk = target.BonusMatk,
                    BonusMdef = target.BonusMdef,
                    BonusHp = target.BonusHp,
                    BonusMp = target.BonusMp,
                    BonusStats = target.BonusStats,
                    GrantedSkill = validated.Skill,
                    IsIdentified = true,
                    BasePrice = target.BasePrice + 80,
                    Sprite = target.Sprite,
                    UpgradeLevel = target.UpgradeLevel,
                    EnchantmentName = validated.Skill.Name
                };
                ReplaceOwnedItem(player, target.Id, enchanted);
                RecalculatePlayerStats(player, clampVitals: true);
                _database.SavePlayer(player.Record);
                note = $"Imbuiu [{validated.Skill.Name}] em [{enchanted.Name}]!";
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Forja] {note}")));
                break;
            }
        }

        outbox.Add(new OutboundMessage(player.Record.Id, BuildForgeStateLocked(player, note)));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
    }

    private ForgeStateMessage BuildForgeStateLocked(ConnectedPlayer player, string? note = null) =>
        new(CountForgeMaterials(player, true), CountForgeMaterials(player, false), StaticForgeRecipes, note);

    public static int ComputeUpgradeGoldCost(int nextLevel) => 40 * Math.Clamp(nextLevel, 1, 10);

    public static double ComputeUpgradeSuccessChance(int nextLevel) => nextLevel switch
    {
        <= 4 => 1.00,
        <= 6 => 0.85,
        <= 8 => 0.70,
        _ => 0.55
    };

    private static bool IsEssenceMaterial(ItemInstance item) =>
        item.IsMaterial && (item.Name.Contains("Essencia", StringComparison.OrdinalIgnoreCase) || item.Name.Contains("Fragmento", StringComparison.OrdinalIgnoreCase));

    private static int CountForgeMaterials(ConnectedPlayer player, bool isEssence) =>
        player.Record.Inventory.Count(i => i.IsMaterial && IsEssenceMaterial(i) == isEssence);

    private static void ConsumeForgeMaterials(ConnectedPlayer player, bool isEssence, int count)
    {
        for (var k = 0; k < count; k++)
        {
            var found = player.Record.Inventory.FirstOrDefault(i => i.IsMaterial && IsEssenceMaterial(i) == isEssence);
            if (found is not null)
                player.Record.Inventory.Remove(found);
        }
    }

    private static ItemInstance? FindEquippableOwnedItem(ConnectedPlayer player, string? itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId)) return null;
        var eq = player.Record.Equipment.Equipped.Values.FirstOrDefault(i => i.Id.Equals(itemId, StringComparison.OrdinalIgnoreCase));
        if (eq is not null) return eq;
        return player.Record.Inventory.FirstOrDefault(i => i.Id.Equals(itemId, StringComparison.OrdinalIgnoreCase) && !i.IsMaterial && !i.IsConsumable);
    }

    private static void ReplaceOwnedItem(ConnectedPlayer player, string itemId, ItemInstance replacement)
    {
        foreach (var kv in player.Record.Equipment.Equipped.ToList())
        {
            if (kv.Value.Id.Equals(itemId, StringComparison.OrdinalIgnoreCase))
            {
                player.Record.Equipment.Equipped[kv.Key] = replacement;
                return;
            }
        }
        var idx = player.Record.Inventory.FindIndex(i => i.Id.Equals(itemId, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
            player.Record.Inventory[idx] = replacement;
    }

    private static ItemInstance ForceMinRarityLoot(int level, ItemRarity minRarity, Random rng)
    {
        for (var i = 0; i < 12; i++)
        {
            var cand = ProceduralItemGenerator.RollLootDrop(level, rng);
            if (cand.Rarity >= minRarity)
                return cand;
        }
        var baseLoot = ProceduralItemGenerator.RollLootDrop(level, rng);
        return new ItemInstance
        {
            Id = baseLoot.Id,
            Name = $"Forjado {baseLoot.Name}",
            Description = baseLoot.Description,
            Slot = baseLoot.Slot,
            HandRule = baseLoot.HandRule,
            Rarity = minRarity,
            RequiredLevel = baseLoot.RequiredLevel,
            BonusAtk = baseLoot.BonusAtk + 4,
            BonusDef = baseLoot.BonusDef + 4,
            BonusMatk = baseLoot.BonusMatk + 4,
            BonusMdef = baseLoot.BonusMdef + 3,
            BonusHp = baseLoot.BonusHp + 15,
            BonusMp = baseLoot.BonusMp + 10,
            BonusStats = baseLoot.BonusStats,
            GrantedSkill = baseLoot.GrantedSkill,
            BasePrice = baseLoot.BasePrice + 100,
            Sprite = baseLoot.Sprite
        };
    }

    private static SkillDefinition BuildRawEnchantSkill(string recipeId) => recipeId switch
    {
        "ench_flame" => new SkillDefinition
        {
            Id = $"enc_flame_{Guid.NewGuid():N}"[..16],
            Name = "Chama Eterna",
            Description = "Encantamento de Forja: 30% de chance ao acertar de aplicar Queimadura.",
            Kind = SkillKind.Passive,
            Target = SkillTarget.Self,
            Element = ElementType.Fire,
            Effects = [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = 0.30, TriggeredEffects = [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 1.0, DurationTurns = 2, Potency = 0.10 }] }]
        },
        "ench_frost" => new SkillDefinition
        {
            Id = $"enc_frost_{Guid.NewGuid():N}"[..16],
            Name = "Gelo Cortante",
            Description = "Encantamento de Forja: 28% de chance ao acertar de atrasar BTA (-140).",
            Kind = SkillKind.Passive,
            Target = SkillTarget.Self,
            Element = ElementType.Ice,
            Effects = [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = 0.28, TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = -140 }] }]
        },
        "ench_aegis" => new SkillDefinition
        {
            Id = $"enc_aegis_{Guid.NewGuid():N}"[..16],
            Name = "Egide Sagrada",
            Description = "Encantamento de Forja: 30% de chance ao sofrer dano de erguer Escudo.",
            Kind = SkillKind.Passive,
            Target = SkillTarget.Self,
            Element = ElementType.Holy,
            Effects = [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnDamaged, Chance = 0.30, TriggeredEffects = [new EffectOperation { Op = EffectOp.Shield, ScalingStat = StatKind.Vit, Multiplier = 0.90, DurationTurns = 2 }] }]
        },
        _ => new SkillDefinition
        {
            Id = $"enc_chrono_{Guid.NewGuid():N}"[..16],
            Name = "Fluxo Temporal",
            Description = "Encantamento de Forja: 30% de chance ao acertar de adiantar +140 BTA.",
            Kind = SkillKind.Passive,
            Target = SkillTarget.Self,
            Element = ElementType.Arcane,
            Effects = [new EffectOperation { Op = EffectOp.PassiveTrigger, TriggerEvent = PassiveTriggerEvent.OnHit, Chance = 0.30, TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 140 }] }]
        }
    };
}
