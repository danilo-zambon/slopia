using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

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
            "cacador" => ("Arco de Caca", HandRule.TwoHanded, 10, 2),
            "necromante" => ("Foice Eterea", HandRule.TwoHanded, 5, 10),
            "cronomante" => ("Ampulheta Runica", HandRule.OneHanded, 4, 9),
            "treinador_bestas" => ("Cajado do Domador", HandRule.OneHanded, 5, 8),
            "paladino" => ("Lamina Templaria", HandRule.OneHanded, 7, 4),
            "monge" => ("Manoplas de Aura", HandRule.TwoHanded, 9, 4),
            "feiticeiro" => ("Grimorio Selado", HandRule.TwoHanded, 4, 11),
            "bardo" => ("Alaude Arcano", HandRule.TwoHanded, 4, 9),
            "arqueiro" => ("Arco Longo Preciso", HandRule.TwoHanded, 10, 2),
            "assassino" => ("Adaga Silenciosa", HandRule.OneHanded, 8, 2),
            "xama" => ("Totem Tribal", HandRule.OneHanded, 5, 8),
            "ilusionista" => ("Orbe de Espelhos", HandRule.OneHanded, 3, 9),
            "ninja" => ("Kunai de Aco", HandRule.OneHanded, 7, 3),
            "barbaro" => ("Machado Pesado", HandRule.TwoHanded, 12, 0),
            "pirata" => ("Sabre Corsario", HandRule.OneHanded, 8, 2),
            "alquimista" => ("Luvas de Transmutacao", HandRule.OneHanded, 4, 9),
            "espadachim_espiritual" => ("Katana Espiritual", HandRule.OneHanded, 9, 3),
            "cavaleiro_draconico" => ("Lanca Draconica", HandRule.TwoHanded, 11, 3),
            "invocador_espiritos" => ("Sino Astral", HandRule.OneHanded, 4, 10),
            "guerreiro_ki" or "lutador_ki" => ("Faixas de Ki Concentrado", HandRule.TwoHanded, 10, 5),
            "cavaleiro_antimagia" => ("Espada Nula Enferrujada", HandRule.TwoHanded, 12, 0),
            "ceifador_serra" or "ceifador_pactos" => ("Serra de Corrente Carmesim", HandRule.TwoHanded, 11, 2),
            "duelista_arcanos" => ("Baralho de Laminas Arcanas", HandRule.OneHanded, 4, 10),
            "bruxo_runico" => ("Espada de Prata Runica", HandRule.OneHanded, 8, 5),
            "andarilho_vazio" => ("Ferrao do Abismo", HandRule.OneHanded, 8, 4),
            "cacador_cinzas" or "juramentado_cinzas" => ("Espada Longa das Cinzas", HandRule.OneHanded, 9, 2),
            "lanca_aerea" or "lamina_aerea" => ("Laminas Duplas de Aco Aereo", HandRule.OneHanded, 9, 2),
            "engenheiro_arcano" or "artifice_tecnomagico" => ("Chave-Canhao Tecnomagica", HandRule.OneHanded, 6, 8),
            "campeao_olimpo" or "campeao_guerra" => ("Laminas Acorrentadas", HandRule.TwoHanded, 12, 3),
            "psionico_esper" or "esper_psiquico" => ("Foco Psiquico Cristalino", HandRule.OneHanded, 3, 11),
            "mestre_almas" or "mestre_espiral" => ("Broca Espiral Ancestral", HandRule.TwoHanded, 11, 4),
            _ => ("Lamina do Viajante", HandRule.OneHanded, 6, 3)
        };

        var weapon = new ItemInstance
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
        weapon.Sprite = GameSpriteGenerator.GenerateAndVerifyItemSprite(weapon);
        return weapon;
    }

    public static ItemInstance? CreateStarterOffHand(string classId)
    {
        ItemInstance? offHand = classId switch
        {
            "guardiao" or "guerreiro" or "clerigo" or "paladino" => new ItemInstance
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
            "ladino" or "assassino" or "ninja" or "pirata" or "lanca_aerea" or "lamina_aerea" => new ItemInstance
            {
                Id = $"itm_{Guid.NewGuid():N}"[..14],
                Name = classId is "lanca_aerea" or "lamina_aerea" ? "Lamina Aerea Secundaria" : "Adaga Secundaria",
                Description = "Lâmina leve para combate com duas mãos.",
                Slot = EquipmentSlot.OffHand,
                HandRule = HandRule.OneHanded,
                Rarity = ItemRarity.Comum,
                RequiredLevel = 1,
                BonusAtk = 4,
                BonusStats = new PrimaryStats(0, 0, 0, 0, 1, 0)
            },
            "cacador_cinzas" or "juramentado_cinzas" => new ItemInstance
            {
                Id = $"itm_{Guid.NewGuid():N}"[..14],
                Name = "Broquel de Cinzas",
                Description = "Escudo compacto ideal para aparar golpes viscerais.",
                Slot = EquipmentSlot.OffHand,
                HandRule = HandRule.OffHandOnly,
                Rarity = ItemRarity.Comum,
                RequiredLevel = 1,
                BonusDef = 5,
                BonusMdef = 2,
                BonusHp = 15,
                BonusStats = new PrimaryStats(0, 1, 0, 0, 0, 0)
            },
            "bruxo_runico" => new ItemInstance
            {
                Id = $"itm_{Guid.NewGuid():N}"[..14],
                Name = "Medalhao de Prata Runico",
                Description = "Foco de sinais que vibra diante de monstros e magia.",
                Slot = EquipmentSlot.OffHand,
                HandRule = HandRule.OffHandOnly,
                Rarity = ItemRarity.Comum,
                RequiredLevel = 1,
                BonusDef = 3,
                BonusMdef = 4,
                BonusMp = 10,
                BonusStats = new PrimaryStats(0, 0, 0, 1, 0, 0)
            },
            "duelista_arcanos" => new ItemInstance
            {
                Id = $"itm_{Guid.NewGuid():N}"[..14],
                Name = "Disco de Duelo Runico",
                Description = "Canaliza cartas de armadilha e duelos arcanos.",
                Slot = EquipmentSlot.OffHand,
                HandRule = HandRule.OffHandOnly,
                Rarity = ItemRarity.Comum,
                RequiredLevel = 1,
                BonusMatk = 3,
                BonusMdef = 4,
                BonusStats = new PrimaryStats(0, 0, 0, 0, 0, 1)
            },
            "engenheiro_arcano" or "artifice_tecnomagico" => new ItemInstance
            {
                Id = $"itm_{Guid.NewGuid():N}"[..14],
                Name = "Reator de Pulso Portatil",
                Description = "Condensador auxiliar para torres e minas tecnomagicas.",
                Slot = EquipmentSlot.OffHand,
                HandRule = HandRule.OffHandOnly,
                Rarity = ItemRarity.Comum,
                RequiredLevel = 1,
                BonusMatk = 3,
                BonusDef = 2,
                BonusMp = 12,
                BonusStats = new PrimaryStats(0, 0, 1, 0, 0, 0)
            },
            "andarilho_vazio" => new ItemInstance
            {
                Id = $"itm_{Guid.NewGuid():N}"[..14],
                Name = "Amuleto de Carapaca",
                Description = "Reliquia leve do abismo que agiliza esquivas.",
                Slot = EquipmentSlot.OffHand,
                HandRule = HandRule.OffHandOnly,
                Rarity = ItemRarity.Comum,
                RequiredLevel = 1,
                BonusDef = 3,
                BonusMdef = 3,
                BonusStats = new PrimaryStats(0, 0, 0, 0, 1, 0)
            },
            "psionico_esper" or "esper_psiquico" => new ItemInstance
            {
                Id = $"itm_{Guid.NewGuid():N}"[..14],
                Name = "Prisma Telecinetico",
                Description = "Amplifica barreiras mentais e ondas psiquicas.",
                Slot = EquipmentSlot.OffHand,
                HandRule = HandRule.OffHandOnly,
                Rarity = ItemRarity.Comum,
                RequiredLevel = 1,
                BonusMatk = 4,
                BonusMp = 12,
                BonusStats = new PrimaryStats(0, 0, 1, 0, 0, 0)
            },
            _ => null
        };
        if (offHand is not null)
            offHand.Sprite = GameSpriteGenerator.GenerateAndVerifyItemSprite(offHand);
        return offHand;
    }

    public static ItemInstance CreateBattleConsumable(string kind)
    {
        var item = kind.ToLowerInvariant() switch
        {
            "hp_small" => new ItemInstance
            {
                Id = $"pot_{Guid.NewGuid():N}"[..14],
                Name = "Pocao de Vida",
                Description = "Restaura 90 de Vida instantaneamente em combate ou exploracao.",
                Slot = EquipmentSlot.Amulet,
                Rarity = ItemRarity.Comum,
                IsConsumable = true,
                RestoreHp = 90,
                BasePrice = 25
            },
            "mp_small" => new ItemInstance
            {
                Id = $"pot_{Guid.NewGuid():N}"[..14],
                Name = "Pocao de Mana",
                Description = "Restaura 65 de Mana instantaneamente em combate ou exploracao.",
                Slot = EquipmentSlot.Amulet,
                Rarity = ItemRarity.Comum,
                IsConsumable = true,
                RestoreMp = 65,
                BasePrice = 25
            },
            "antidote" => new ItemInstance
            {
                Id = $"ant_{Guid.NewGuid():N}"[..14],
                Name = "Antidoto Purificador",
                Description = "Purifica Veneno, Queimadura, Silencio, Cegueira e Lentidao + restaura 35 HP.",
                Slot = EquipmentSlot.Amulet,
                Rarity = ItemRarity.Incomum,
                IsConsumable = true,
                RestoreHp = 35,
                CleanseDebuffs = true,
                BasePrice = 35
            },
            "elixir" => new ItemInstance
            {
                Id = $"elx_{Guid.NewGuid():N}"[..14],
                Name = "Elixir Supremo",
                Description = "Restaura 200 HP, 120 MP e purifica efeitos negativos em batalha.",
                Slot = EquipmentSlot.Amulet,
                Rarity = ItemRarity.Raro,
                IsConsumable = true,
                RestoreHp = 200,
                RestoreMp = 120,
                CleanseDebuffs = true,
                BasePrice = 110
            },
            "fire_bomb" => new ItemInstance
            {
                Id = $"bmb_{Guid.NewGuid():N}"[..14],
                Name = "Bomba Alquimica de Fogo",
                Description = "Arremessa uma bomba tatica que causa 85 de dano de Fogo e chance de Queimadura.",
                Slot = EquipmentSlot.Amulet,
                Rarity = ItemRarity.Incomum,
                IsConsumable = true,
                BombDamage = 85,
                BombElement = ElementType.Fire,
                BasePrice = 55
            },
            _ => new ItemInstance
            {
                Id = $"pot_{Guid.NewGuid():N}"[..14],
                Name = "Pocao de Vida",
                Description = "Restaura 90 de Vida instantaneamente.",
                Slot = EquipmentSlot.Amulet,
                Rarity = ItemRarity.Comum,
                IsConsumable = true,
                RestoreHp = 90,
                BasePrice = 25
            }
        };
        item.Sprite = GameSpriteGenerator.GenerateAndVerifyItemSprite(item);
        return item;
    }

    public static ItemInstance CreateForgeMaterial(BiomeType biome, int level, Random rng, bool forceEssence = false)
    {
        var isEssence = forceEssence || rng.NextDouble() < 0.45;
        var (name, desc, rarity) = isEssence
            ? biome switch
            {
                BiomeType.Volcano or BiomeType.Ashlands => ("Essencia Ignea", "Essencia elemental colhida de monstros vulcanicos para Forja e Encantamento.", ItemRarity.Incomum),
                BiomeType.Tundra or BiomeType.FrozenPeaks => ("Essencia Glacial", "Essencia cristalina de gelo usada em aprimoramentos e imbuicoes.", ItemRarity.Incomum),
                BiomeType.CorruptedAbyss or BiomeType.ArcaneRuins => ("Fragmento do Vazio", "Essencia arcana rara ideal para encantamentos poderosos na Forja.", ItemRarity.Raro),
                _ => ("Essencia Eterea", "Essencia arcana usada na Forja para aprimorar, forjar e encantar equipamentos.", ItemRarity.Incomum)
            }
            : biome switch
            {
                BiomeType.CrystalCavern => ("Minerio Prismatico", "Minerio cristalino de alta pureza para aprimoramento na Forja.", ItemRarity.Raro),
                BiomeType.Desert or BiomeType.Savanna => ("Minerio Solar", "Minerio dourado resistente utilizado em forjas de armas e armaduras.", ItemRarity.Incomum),
                _ => ("Minerio de Ferro Arcano", "Minerio refinavel utilizado na Forja das cidades para aprimoramentos +1..+10.", ItemRarity.Comum)
            };

        var mat = new ItemInstance
        {
            Id = $"mat_{Guid.NewGuid():N}"[..14],
            Name = name,
            Description = desc,
            Slot = EquipmentSlot.Amulet,
            Rarity = rarity,
            RequiredLevel = 1,
            IsIdentified = true,
            IsMaterial = true,
            BasePrice = 20 + Math.Clamp(level, 1, 100) / 2
        };
        mat.Sprite = GameSpriteGenerator.GenerateAndVerifyItemSprite(mat);
        return mat;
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
        if (grantedSkill is not null && grantedSkill.Kind == SkillKind.Active && grantedSkill.Visual is null)
            grantedSkill.Visual = SkillVisualBlueprintGenerator.GenerateForSkill(grantedSkill, clampedLvl);

        var dropped = new ItemInstance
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
        dropped.Sprite = GameSpriteGenerator.GenerateAndVerifyItemSprite(dropped);
        return dropped;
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

        if (mythicSkill.Kind == SkillKind.Active && mythicSkill.Visual is null)
            mythicSkill.Visual = SkillVisualBlueprintGenerator.GenerateForSkill(mythicSkill, lvl, SkillRarity.Mitica, isSignature: true);

        var mythicItem = new ItemInstance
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
        mythicItem.Sprite = GameSpriteGenerator.GenerateAndVerifyItemSprite(mythicItem);
        return mythicItem;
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
        var pick = rng.Next(7);
        return pick switch
        {
            0 => new SkillDefinition
            {
                Id = $"itm_brasa_{idSuffix}",
                Name = "Faisca Incandescente",
                Description = "Passiva de item: chance ao acertar de aplicar Queimadura.",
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
                Description = "Passiva de item: chance ao iniciar turno de adiantar BTA (+140).",
                Kind = SkillKind.Passive,
                Target = SkillTarget.Self,
                Element = ElementType.Arcane,
                Effects =
                [
                    new EffectOperation
                    {
                        Op = EffectOp.PassiveTrigger,
                        TriggerEvent = PassiveTriggerEvent.OnTurnStart,
                        Chance = 0.28,
                        TriggeredEffects = [new EffectOperation { Op = EffectOp.AtbShift, Delta = 140 }]
                    }
                ]
            },
            2 => new SkillDefinition
            {
                Id = $"itm_escudo_{idSuffix}",
                Name = "Pulso Protetor",
                Description = "Tecnica de reliquia: cria escudo absorvedor e contra-postura!",
                Kind = SkillKind.Active,
                Target = SkillTarget.Self,
                Element = ElementType.Holy,
                MpCost = 10,
                Effects =
                [
                    new EffectOperation { Op = EffectOp.Shield, ScalingStat = StatKind.Vit, Multiplier = 1.6, DurationTurns = 2 },
                    new EffectOperation { Op = EffectOp.CounterStance, ScalingStat = StatKind.Str, Multiplier = 1.15, DurationTurns = 2 }
                ]
            },
            3 => new SkillDefinition
            {
                Id = $"itm_cadeia_{idSuffix}",
                Name = "Centelha em Cadeia",
                Description = "Tecnica de reliquia: relampago arcano que salta 3 vezes entre inimigos!",
                Kind = SkillKind.Active,
                Target = SkillTarget.SingleEnemy,
                Element = ElementType.Lightning,
                MpCost = 12,
                Effects = [new EffectOperation { Op = EffectOp.ChainBounce, ScalingStat = StatKind.Mag, Multiplier = 0.65, Count = 3, DamageType = DamageType.Magical, Element = ElementType.Lightning }]
            },
            4 => new SkillDefinition
            {
                Id = $"itm_marca_{idSuffix}",
                Name = "Selo da Vulnerabilidade",
                Description = "Tecnica de reliquia: marca o alvo (+30% dano) e gera +1 carga de classe!",
                Kind = SkillKind.Active,
                Target = SkillTarget.SingleEnemy,
                Element = ElementType.Arcane,
                MpCost = 10,
                Effects =
                [
                    new EffectOperation { Op = EffectOp.MarkTarget, Potency = 0.30, DurationTurns = 3 },
                    new EffectOperation { Op = EffectOp.GainCharge, Amount = 1 }
                ]
            },
            5 => new SkillDefinition
            {
                Id = $"itm_carga_{idSuffix}",
                Name = "Catalisador de Reliquia",
                Description = "Passiva de item: ao acertar critico, gera +1 carga de classe e +8 Mana!",
                Kind = SkillKind.Passive,
                Target = SkillTarget.Self,
                Element = ElementType.Arcane,
                Effects =
                [
                    new EffectOperation
                    {
                        Op = EffectOp.PassiveTrigger,
                        TriggerEvent = PassiveTriggerEvent.OnCrit,
                        Chance = 0.65,
                        TriggeredEffects =
                        [
                            new EffectOperation { Op = EffectOp.GainCharge, Amount = 1 },
                            new EffectOperation { Op = EffectOp.RestoreMp, Amount = 8 }
                        ]
                    }
                ]
            },
            _ => new SkillDefinition
            {
                Id = $"itm_dreno_{idSuffix}",
                Name = "Sifao Vital",
                Description = "Tecnica de reliquia: dano sombrio que drena 35% como cura.",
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
