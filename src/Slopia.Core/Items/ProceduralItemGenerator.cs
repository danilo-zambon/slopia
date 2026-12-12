using Slopia.Core.Effects;
using Slopia.Core.Models;

namespace Slopia.Core.Items;

/// <summary>
/// Gerador procedural determinístico de itens, raridades, atributos aleatórios e efeitos DSL v1
/// (na Fase 3, itens Raros+ poderão consultar o pool enriquecido pela IA local).
/// </summary>
public static class ProceduralItemGenerator
{
    public static ItemInstance CreateStarterWeapon(string classId, Random rng)
    {
        var (name, handRule, atk, matk) = classId switch
        {
            "guerreiro" => ("Espada de Ferro", HandRule.OneHanded, 8, 1),
            "ladino" => ("Adaga Sombria", HandRule.OneHanded, 7, 2),
            "mago" => ("Cajado de Aprendiz", HandRule.TwoHanded, 3, 10),
            "clerigo" => ("Maca Devota", HandRule.OneHanded, 5, 8),
            "guardiao" => ("Espada Curta da Guarda", HandRule.OneHanded, 6, 1),
            "cacador" => ("Arco de Caça", HandRule.TwoHanded, 10, 2),
            "necromante" => ("Foice Etérea", HandRule.TwoHanded, 5, 10),
            "cronomante" => ("Ampulheta Rúnica", HandRule.OneHanded, 4, 8),
            _ => ("Lamina do Viajante", HandRule.OneHanded, 6, 3)
        };

        return new ItemInstance
        {
            Id = $"itm_{Guid.NewGuid():N}"[..14],
            Name = name,
            Description = "Equipamento inicial forjado na Vila de Slopia.",
            Slot = EquipmentSlot.MainHand,
            HandRule = handRule,
            Rarity = ItemRarity.Comum,
            RequiredLevel = 1,
            BonusAtk = atk,
            BonusMatk = matk,
            BonusStats = PrimaryStats.Zero
        };
    }

    public static ItemInstance? CreateStarterOffHand(string classId)
    {
        return classId switch
        {
            "guardiao" or "guerreiro" or "clerigo" => new ItemInstance
            {
                Id = $"itm_{Guid.NewGuid():N}"[..14],
                Name = "Escudo de Madeira Reforcada",
                Description = "Proteção básica para a mão secundária.",
                Slot = EquipmentSlot.OffHand,
                HandRule = HandRule.OffHandOnly,
                Rarity = ItemRarity.Comum,
                RequiredLevel = 1,
                BonusDef = 5,
                BonusMdef = 3,
                BonusHp = 15,
                BonusStats = new PrimaryStats(0, 1, 0, 0, 0, 0)
            },
            "ladino" => new ItemInstance
            {
                Id = $"itm_{Guid.NewGuid():N}"[..14],
                Name = "Adaga Secundaria",
                Description = "Lâmina leve para combate com duas mãos.",
                Slot = EquipmentSlot.OffHand,
                HandRule = HandRule.OneHanded,
                Rarity = ItemRarity.Comum,
                RequiredLevel = 1,
                BonusAtk = 4,
                BonusStats = new PrimaryStats(0, 0, 0, 0, 1, 0)
            },
            _ => null
        };
    }

    public static ItemInstance RollLootDrop(int level, Random rng)
    {
        var rarity = RollRarity(rng);
        var slot = (EquipmentSlot)rng.Next(9);
        var rarityScale = 1.0 + ((int)rarity * 0.45);
        var clampedLvl = Math.Clamp(level, 1, 100);

        var (baseName, handRule, atk, def, matk, mdef, hp, mp) = RollSlotTemplate(slot, clampedLvl, rarityScale, rng);
        var statRolls = (int)rarity + 1; // Comum: 1, Incomum: 2, Raro: 3, Epico: 4...
        var bonusStats = RollRandomStats(statRolls, Math.Max(1, (int)Math.Round((1 + clampedLvl * 0.25) * rarityScale)), rng);

        var prefix = rarity switch
        {
            ItemRarity.Comum => "",
            ItemRarity.Incomum => "Reforcado ",
            ItemRarity.Raro => "Arcano ",
            ItemRarity.Epico => "Reliquia ",
            ItemRarity.Lendario => "Lendario ",
            ItemRarity.Mitico => "Mitico ",
            _ => ""
        };

        SkillDefinition? grantedSkill = rarity >= ItemRarity.Raro ? RollItemSkill(rarity, rng) : null;

        return new ItemInstance
        {
            Id = $"itm_{Guid.NewGuid():N}"[..14],
            Name = $"{prefix}{baseName}".Trim(),
            Description = grantedSkill is not null
                ? $"Concede efeito: {grantedSkill.Name} - {grantedSkill.Description}"
                : $"Equipamento {rarity} forjado nas terras de Slopia (Lv.{clampedLvl}).",
            Slot = slot,
            HandRule = handRule,
            Rarity = rarity,
            RequiredLevel = Math.Max(1, clampedLvl - 1),
            BonusAtk = atk,
            BonusDef = def,
            BonusMatk = matk,
            BonusMdef = mdef,
            BonusHp = hp,
            BonusMp = mp,
            BonusStats = bonusStats,
            GrantedSkill = grantedSkill
        };
    }

    /// <summary>
    /// Gera um item exclusivo de raridade Mítico (Raid Endgame) com 4–5 stats altos e efeito transformador na Effect DSL v1.
    /// </summary>
    public static ItemInstance CreateMythicRaidDrop(int raidLevel, string mythicTheme, Random rng)
    {
        var lvl = Math.Clamp(raidLevel, 10, 100);
        var slot = (EquipmentSlot)rng.Next(9);
        var scale = 3.25; // Acima de Lendário (2.80)
        var (baseName, handRule, atk, def, matk, mdef, hp, mp) = RollSlotTemplate(slot, lvl, scale, rng);
        var statMax = Math.Max(4, (int)Math.Round((2 + lvl * 0.30) * 2.2));
        var bonusStats = RollRandomStats(rolls: 5, perRollMax: statMax, rng);

        var idSuffix = Guid.NewGuid().ToString("N")[..6];
        var mythicSkill = rng.Next(3) switch
        {
            0 => new SkillDefinition
            {
                Id = $"myth_colapso_{idSuffix}",
                Name = "Convergencia Mitica",
                Description = "Skill Mitica: Dano arcano alto + atraso de BTA (-260) + drenagem vital.",
                Kind = SkillKind.Active,
                Target = SkillTarget.SingleEnemy,
                Element = ElementType.Arcane,
                MpCost = 18,
                Effects =
                [
                    new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.65, DamageType = DamageType.Magical, Element = ElementType.Arcane },
                    new EffectOperation { Op = EffectOp.AtbShift, Delta = -260 },
                    new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.30 }
                ]
            },
            1 => new SkillDefinition
            {
                Id = $"myth_egide_{idSuffix}",
                Name = "Egide dos Titãs",
                Description = "Skill Mitica: Cria Escudo coletivo e aplica Barreira em todos os aliados.",
                Kind = SkillKind.Active,
                Target = SkillTarget.AllAllies,
                Element = ElementType.Holy,
                MpCost = 20,
                Effects =
                [
                    new EffectOperation { Op = EffectOp.Shield, ScalingStat = StatKind.Spr, Multiplier = 2.0, DurationTurns = 3 },
                    new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Barrier, Chance = 1.0, DurationTurns = 3, Potency = 0.35 }
                ]
            },
            _ => new SkillDefinition
            {
                Id = $"myth_eco_{idSuffix}",
                Name = "Ressonancia Mitica",
                Description = "Passiva Mitica: 40% de chance ao acertar de adiantar BTA (+220) e curar.",
                Kind = SkillKind.Passive,
                Target = SkillTarget.Self,
                Element = ElementType.Arcane,
                Effects =
                [
                    new EffectOperation
                    {
                        Op = EffectOp.PassiveTrigger,
                        TriggerEvent = PassiveTriggerEvent.OnHit,
                        Chance = 0.40,
                        TriggeredEffects =
                        [
                            new EffectOperation { Op = EffectOp.AtbShift, Delta = 220 },
                            new EffectOperation { Op = EffectOp.Heal, ScalingStat = StatKind.Spr, Multiplier = 0.85 }
                        ]
                    }
                ]
            }
        };

        return new ItemInstance
        {
            Id = $"myth_{Guid.NewGuid():N}"[..14],
            Name = $"Mitico {baseName} {mythicTheme}".Trim(),
            Description = $"Reliquia Mitica exclusiva de Raid ({mythicTheme}): [{mythicSkill.Name}] {mythicSkill.Description}",
            Slot = slot,
            HandRule = handRule,
            Rarity = ItemRarity.Mitico,
            RequiredLevel = Math.Max(1, lvl - 5),
            BonusAtk = atk,
            BonusDef = def,
            BonusMatk = matk,
            BonusMdef = mdef,
            BonusHp = hp + 40,
            BonusMp = mp + 25,
            BonusStats = bonusStats,
            GrantedSkill = mythicSkill,
            IsIdentified = true,
            BasePrice = 1200 + (lvl * 25)
        };
    }

    private static ItemRarity RollRarity(Random rng)
    {
        var roll = rng.NextDouble();
        if (roll < 0.42) return ItemRarity.Comum;
        if (roll < 0.72) return ItemRarity.Incomum;
        if (roll < 0.90) return ItemRarity.Raro;
        if (roll < 0.98) return ItemRarity.Epico;
        return ItemRarity.Lendario;
    }

    private static (string Name, HandRule HandRule, int Atk, int Def, int Matk, int Mdef, int Hp, int Mp)
        RollSlotTemplate(EquipmentSlot slot, int lvl, double scale, Random rng)
    {
        int Scale(int v) => Math.Max(1, (int)Math.Round((v + lvl * 1.4) * scale));

        return slot switch
        {
            EquipmentSlot.MainHand => rng.Next(3) switch
            {
                0 => ("Espada de Aco", HandRule.OneHanded, Scale(7), 0, Scale(2), 0, 0, 0),
                1 => ("Montante Pesado (2H)", HandRule.TwoHanded, Scale(12), Scale(2), 0, 0, Scale(10), 0),
                _ => ("Cajado Elemental (2H)", HandRule.TwoHanded, Scale(4), 0, Scale(12), Scale(3), 0, Scale(12))
            },
            EquipmentSlot.OffHand => rng.Next(2) == 0
                ? ("Escudo de Bronze", HandRule.OffHandOnly, 0, Scale(7), 0, Scale(5), Scale(15), 0)
                : ("Adaga Curta", HandRule.OneHanded, Scale(5), 0, Scale(2), 0, 0, 0),
            EquipmentSlot.Helmet => ("Elmo do Aventureiro", HandRule.None, 0, Scale(4), 0, Scale(3), Scale(12), 0),
            EquipmentSlot.Armor => ("Peitoral de Malha", HandRule.None, 0, Scale(8), 0, Scale(5), Scale(24), 0),
            EquipmentSlot.Pants => ("Calca Reforcada", HandRule.None, 0, Scale(5), 0, Scale(3), Scale(14), 0),
            EquipmentSlot.Boots => ("Botas Velozes", HandRule.None, 0, Scale(4), 0, Scale(3), Scale(10), 0),
            EquipmentSlot.Ring1 or EquipmentSlot.Ring2 => ("Anel Etereo", HandRule.None, Scale(2), Scale(2), Scale(3), Scale(3), 0, Scale(8)),
            EquipmentSlot.Amulet => ("Amuleto Antigo", HandRule.None, Scale(2), Scale(3), Scale(4), Scale(4), Scale(16), Scale(10)),
            _ => ("Reliquia", HandRule.None, 2, 2, 2, 2, 10, 5)
        };
    }

    private static PrimaryStats RollRandomStats(int rolls, int perRollMax, Random rng)
    {
        var arr = new int[6];
        for (var i = 0; i < rolls; i++)
        {
            arr[rng.Next(6)] += rng.Next(1, perRollMax + 1);
        }
        return new PrimaryStats(arr[0], arr[1], arr[2], arr[3], arr[4], arr[5]);
    }

    private static SkillDefinition RollItemSkill(ItemRarity rarity, Random rng)
    {
        var idSuffix = Guid.NewGuid().ToString("N")[..6];
        var pick = rng.Next(4);
        return pick switch
        {
            0 => new SkillDefinition
            {
                Id = $"itm_brasa_{idSuffix}",
                Name = "Faisca Incandescente",
                Description = "Passiva de item: 25% de chance ao acertar de aplicar Queimadura.",
                Kind = SkillKind.Passive,
                Target = SkillTarget.Self,
                Element = ElementType.Fire,
                Effects =
                [
                    new EffectOperation
                    {
                        Op = EffectOp.PassiveTrigger,
                        TriggerEvent = PassiveTriggerEvent.OnHit,
                        Chance = rarity >= ItemRarity.Epico ? 0.35 : 0.25,
                        TriggeredEffects = [new EffectOperation { Op = EffectOp.ApplyStatus, Status = StatusEffectKind.Burn, Chance = 1.0, DurationTurns = 2, Potency = 0.10 }]
                    }
                ]
            },
            1 => new SkillDefinition
            {
                Id = $"itm_eco_{idSuffix}",
                Name = "Eco Temporal",
                Description = "Passiva de item: 25% de chance ao iniciar turno de adiantar BTA (+140).",
                Kind = SkillKind.Passive,
                Target = SkillTarget.Self,
                Element = ElementType.Arcane,
                Effects =
                [
                    new EffectOperation
                    {
                        Op = EffectOp.PassiveTrigger,
                        TriggerEvent = PassiveTriggerEvent.OnTurnStart,
                        Chance = 0.25,
                        TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 140 }]
                    }
                ]
            },
            2 => new SkillDefinition
            {
                Id = $"itm_escudo_{idSuffix}",
                Name = "Pulso Protetor",
                Description = "Skill de item: Cria escudo absorvedor em si mesmo.",
                Kind = SkillKind.Active,
                Target = SkillTarget.Self,
                Element = ElementType.Holy,
                MpCost = 10,
                Effects = [new EffectOperation { Op = EffectOp.Shield, ScalingStat = StatKind.Vit, Multiplier = 1.8, DurationTurns = 2 }]
            },
            _ => new SkillDefinition
            {
                Id = $"itm_dreno_{idSuffix}",
                Name = "Sifao Vital",
                Description = "Skill de item: Dano arcano que drena 35% como cura.",
                Kind = SkillKind.Active,
                Target = SkillTarget.SingleEnemy,
                Element = ElementType.Shadow,
                MpCost = 11,
                Effects =
                [
                    new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Mag, Multiplier = 1.25, DamageType = DamageType.Magical, Element = ElementType.Shadow },
                    new EffectOperation { Op = EffectOp.Lifesteal, Percent = 0.35 }
                ]
            }
        };
    }
}
