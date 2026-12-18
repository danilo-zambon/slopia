using Slopia.Core.Effects;
using Slopia.Core.Models;
using Slopia.Core.Sprites;

namespace Slopia.Server.World;

public sealed class ShopItemTemplate
{
    public required string TemplateId { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public EquipmentSlot Slot { get; init; }
    public HandRule HandRule { get; init; } = HandRule.None;
    public ItemRarity Rarity { get; init; } = ItemRarity.Comum;
    public int RequiredLevel { get; init; } = 1;
    public int BasePrice { get; init; }
    public int DefaultTargetStock { get; init; } = 10;
    public bool IsCombatSupplyOrWeapon { get; init; }
    public bool IsConsumable { get; init; }
    public int RestoreHp { get; init; }
    public int RestoreMp { get; init; }
    public bool CleanseDebuffs { get; init; }
    public int BombDamage { get; init; }
    public ElementType BombElement { get; init; } = ElementType.Fire;
    public bool ProtectsEquipmentOnPvpDeath { get; init; }

    public int BonusAtk { get; init; }
    public int BonusDef { get; init; }
    public int BonusMatk { get; init; }
    public int BonusMdef { get; init; }
    public int BonusHp { get; init; }
    public int BonusMp { get; init; }
    public PrimaryStats BonusStats { get; init; } = PrimaryStats.Zero;

    public ItemInstance Instantiate()
    {
        var item = new ItemInstance
        {
            Id = $"itm_{Guid.NewGuid():N}"[..14],
            Name = Name,
            Description = Description,
            Slot = Slot,
            HandRule = HandRule,
            Rarity = Rarity,
            RequiredLevel = RequiredLevel,
            BonusAtk = BonusAtk,
            BonusDef = BonusDef,
            BonusMatk = BonusMatk,
            BonusMdef = BonusMdef,
            BonusHp = BonusHp,
            BonusMp = BonusMp,
            BonusStats = BonusStats,
            IsIdentified = true,
            IsConsumable = IsConsumable,
            RestoreHp = RestoreHp,
            RestoreMp = RestoreMp,
            CleanseDebuffs = CleanseDebuffs,
            BombDamage = BombDamage,
            BombElement = BombElement,
            ProtectsEquipmentOnPvpDeath = ProtectsEquipmentOnPvpDeath,
            BasePrice = BasePrice
        };
        item.Sprite = GameSpriteGenerator.GenerateAndVerifyItemSprite(item);
        return item;
    }
}

public sealed class WorldNpc
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public NpcRole Role { get; init; }
    public required string RoleLabel { get; init; }
    public required string Personality { get; init; }
    public char Glyph { get; init; }
    public string ColorHex { get; init; } = "#66EEFF";
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public int HomeX { get; set; }
    public int HomeY { get; set; }
    public int WanderRadius { get; init; } = 4;
    public long NextWanderTick { get; set; } = 60;
    public bool IsWildernessNpc { get; init; }
    public bool IsHostile { get; set; }
    public string? InBattleId { get; set; }
    public List<string> AllowedActions { get; init; } = [];
    public List<ShopItemTemplate> ShopCatalog { get; init; } = [];
    public GameSpriteBlueprint? Sprite { get; set; }

    public NpcSummaryDto ToSummary(bool hasQuestAvailable) => new(
        Id,
        Name,
        Role,
        RoleLabel,
        Glyph,
        ColorHex,
        X,
        Y,
        IsHostile,
        InBattleId,
        hasQuestAvailable,
        Z,
        Sprite);
}

public static class WorldNpcCatalog
{
    public static List<WorldNpc> CreateTownNpcs(GridPos townSpawn, GridPos? centralCitySpawn = null, GridPos? easternCitySpawn = null)
    {
        var list = new List<WorldNpc>
        {
            new WorldNpc
            {
                Id = "npc_aldo",
                Name = "Aldo, o Mercador",
                Role = NpcRole.Merchant,
                RoleLabel = "Mercador da Vila",
                Personality = "Comerciante astuto, justo e atento as crises de abastecimento de Slopia. Valoriza aventureiros que defendem a vila.",
                Glyph = 'M',
                ColorHex = "#FFD700",
                X = townSpawn.X - 2,
                Y = townSpawn.Y - 2,
                WanderRadius = 1,
                AllowedActions = ["none", "open_shop", "small_discount", "refuse_service"],
                ShopCatalog =
                [
                    new ShopItemTemplate
                    {
                        TemplateId = "pocao_vida",
                        Name = "Pocao de Vida",
                        Description = "Restaura 65 HP imediatamente fora ou antes de batalhas.",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Comum,
                        BasePrice = 30,
                        DefaultTargetStock = 16,
                        IsCombatSupplyOrWeapon = true,
                        IsConsumable = true,
                        RestoreHp = 65
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "elixir_mana",
                        Name = "Elixir de Mana",
                        Description = "Restaura 40 MP para conjuracoes da Effect DSL.",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Incomum,
                        BasePrice = 45,
                        DefaultTargetStock = 12,
                        IsCombatSupplyOrWeapon = true,
                        IsConsumable = true,
                        RestoreMp = 40
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "antidoto_purificador",
                        Name = "Antidoto Purificador",
                        Description = "Purifica Veneno, Queimadura, Silencio, Cegueira e Lentidao + 35 HP em combate BTA.",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Incomum,
                        BasePrice = 35,
                        DefaultTargetStock = 12,
                        IsCombatSupplyOrWeapon = true,
                        IsConsumable = true,
                        RestoreHp = 35,
                        CleanseDebuffs = true
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "bomba_alquimica",
                        Name = "Bomba Alquimica de Fogo",
                        Description = "Arremesso tatico em batalha BTA: 85 dano de Fogo + chance de Queimadura.",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Incomum,
                        BasePrice = 55,
                        DefaultTargetStock = 10,
                        IsCombatSupplyOrWeapon = true,
                        IsConsumable = true,
                        BombDamage = 85,
                        BombElement = ElementType.Fire
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "elixir_supremo",
                        Name = "Elixir Supremo",
                        Description = "Restaura 200 HP, 120 MP e purifica efeitos negativos em combate BTA.",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Raro,
                        BasePrice = 110,
                        DefaultTargetStock = 6,
                        IsCombatSupplyOrWeapon = true,
                        IsConsumable = true,
                        RestoreHp = 200,
                        RestoreMp = 120,
                        CleanseDebuffs = true
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "anel_mercador",
                        Name = "Anel da Fortuna",
                        Description = "Anel leve encantado que amplia sorte e energia arcana.",
                        Slot = EquipmentSlot.Ring1,
                        Rarity = ItemRarity.Incomum,
                        BasePrice = 120,
                        DefaultTargetStock = 6,
                        BonusMp = 14,
                        BonusStats = new PrimaryStats(0, 0, 1, 1, 0, 3)
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "amuleto_protecao",
                        Name = "Amuleto de Protecao",
                        Description = "Protege TODOS os equipamentos equipados contra drop ao morrer em Zona PvP Aberta (consumido na morte).",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Epico,
                        BasePrice = 500,
                        DefaultTargetStock = 4,
                        IsCombatSupplyOrWeapon = true,
                        ProtectsEquipmentOnPvpDeath = true,
                        BonusDef = 3,
                        BonusMdef = 3,
                        BonusHp = 20
                    }
                ]
            },
            new WorldNpc
            {
                Id = "npc_bram",
                Name = "Bram, o Ferreiro",
                Role = NpcRole.Blacksmith,
                RoleLabel = "Ferreiro Arcano",
                Personality = "Ferreiro veterano de poucas palavras, orgulhoso de suas laminas e fascinado por minerios de meteoro.",
                Glyph = 'F',
                ColorHex = "#FFA500",
                X = townSpawn.X + 3,
                Y = townSpawn.Y - 2,
                AllowedActions = ["none", "open_shop", "small_discount", "offer_quest", "refuse_service"],
                ShopCatalog =
                [
                    new ShopItemTemplate
                    {
                        TemplateId = "espada_aco_temperado",
                        Name = "Espada de Aco Temperado",
                        Description = "Lamina 1H confiavel forjada por Bram.",
                        Slot = EquipmentSlot.MainHand,
                        HandRule = HandRule.OneHanded,
                        Rarity = ItemRarity.Incomum,
                        RequiredLevel = 1,
                        BasePrice = 95,
                        DefaultTargetStock = 8,
                        IsCombatSupplyOrWeapon = true,
                        BonusAtk = 13,
                        BonusStats = new PrimaryStats(2, 0, 0, 0, 1, 0)
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "escudo_vanguarda",
                        Name = "Escudo da Vanguarda",
                        Description = "Escudo solido para a mao secundaria.",
                        Slot = EquipmentSlot.OffHand,
                        HandRule = HandRule.OffHandOnly,
                        Rarity = ItemRarity.Incomum,
                        RequiredLevel = 1,
                        BasePrice = 90,
                        DefaultTargetStock = 8,
                        IsCombatSupplyOrWeapon = true,
                        BonusDef = 11,
                        BonusMdef = 6,
                        BonusHp = 25,
                        BonusStats = new PrimaryStats(0, 2, 0, 0, 0, 0)
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "peitoral_guarda",
                        Name = "Peitoral da Guarda de Slopia",
                        Description = "Armadura de malha reforçada usada pelos defensores da vila.",
                        Slot = EquipmentSlot.Armor,
                        Rarity = ItemRarity.Raro,
                        RequiredLevel = 2,
                        BasePrice = 180,
                        DefaultTargetStock = 5,
                        IsCombatSupplyOrWeapon = true,
                        BonusDef = 16,
                        BonusMdef = 9,
                        BonusHp = 45,
                        BonusStats = new PrimaryStats(1, 3, 0, 1, 0, 0)
                    }
                ]
            },
            new WorldNpc
            {
                Id = "npc_valeria",
                Name = "Capita Valeria",
                Role = NpcRole.GuardCaptain,
                RoleLabel = "Capita da Guarda",
                Personality = "Lider disciplinada que protege a Vila de Slopia contra invasoes. Auxilia herois honrados em batalha e nao tolera hostilidade contra cidadaos.",
                Glyph = 'G',
                ColorHex = "#66CCFF",
                X = townSpawn.X + 5,
                Y = townSpawn.Y,
                AllowedActions = ["none", "offer_quest", "join_party_assist", "refuse_service", "turn_hostile"],
                ShopCatalog = []
            },
            new WorldNpc
            {
                Id = "npc_lyra",
                Name = "Sabia Lyra",
                Role = NpcRole.QuestGuide,
                RoleLabel = "Guia de Missoes & Cronista",
                Personality = "Erudita gentil que acompanha meteoros, caravanas em perigo e antigas reliquias do continente.",
                Glyph = 'Q',
                ColorHex = "#CC88FF",
                X = townSpawn.X,
                Y = townSpawn.Y - 4,
                AllowedActions = ["none", "offer_quest", "small_discount"],
                ShopCatalog = []
            }
        };

        // NPCs da Cidade Central — Bastilha do Sol (equipamentos e poções intermediários Nv. 15–45)
        if (centralCitySpawn is { } mid)
        {
            list.Add(new WorldNpc
            {
                Id = "npc_selena",
                Name = "Selena, Mercadora do Sol",
                Role = NpcRole.Merchant,
                RoleLabel = "Mercadora da Bastilha",
                Personality = "Mercadora experiente que abastece expedicoes rumo ao Deserto e a Tundra Glacial.",
                Glyph = 'M',
                ColorHex = "#FFD700",
                X = mid.X - 3,
                Y = mid.Y - 2,
                AllowedActions = ["none", "open_shop", "small_discount", "refuse_service"],
                ShopCatalog =
                [
                    new ShopItemTemplate
                    {
                        TemplateId = "pocao_vida_maior",
                        Name = "Pocao de Vida Maior",
                        Description = "Restaura 220 de Vida instantaneamente fora de combate.",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Raro,
                        RequiredLevel = 15,
                        BasePrice = 95,
                        DefaultTargetStock = 14,
                        IsCombatSupplyOrWeapon = true,
                        IsConsumable = true,
                        RestoreHp = 220
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "elixir_mana_maior",
                        Name = "Elixir Arcano Maior",
                        Description = "Restaura 120 de Mana para tecnicas avancadas.",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Raro,
                        RequiredLevel = 15,
                        BasePrice = 110,
                        DefaultTargetStock = 12,
                        IsCombatSupplyOrWeapon = true,
                        IsConsumable = true,
                        RestoreMp = 120
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "amuleto_protecao_sol",
                        Name = "Amuleto de Protecao",
                        Description = "Salva todos os equipamentos equipados ao morrer em Zona PvP Aberta.",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Epico,
                        RequiredLevel = 1,
                        BasePrice = 500,
                        DefaultTargetStock = 5,
                        IsCombatSupplyOrWeapon = true,
                        ProtectsEquipmentOnPvpDeath = true,
                        BonusDef = 6,
                        BonusMdef = 6,
                        BonusHp = 40
                    }
                ]
            });

            list.Add(new WorldNpc
            {
                Id = "npc_kael",
                Name = "Kael, Forjador Solar",
                Role = NpcRole.Blacksmith,
                RoleLabel = "Mestre Ferreiro",
                Personality = "Artesao do deserto que tempera laminas e armaduras para cacadores de nivel medio.",
                Glyph = 'F',
                ColorHex = "#FFA500",
                X = mid.X + 3,
                Y = mid.Y - 2,
                AllowedActions = ["none", "open_shop", "offer_quest", "small_discount"],
                ShopCatalog =
                [
                    new ShopItemTemplate
                    {
                        TemplateId = "lamina_solar_nv20",
                        Name = "Lamina Solar Temperada",
                        Description = "Arma 1H balanceada para o Deserto e a Tundra (Nv. 20).",
                        Slot = EquipmentSlot.MainHand,
                        HandRule = HandRule.OneHanded,
                        Rarity = ItemRarity.Raro,
                        RequiredLevel = 20,
                        BasePrice = 420,
                        DefaultTargetStock = 6,
                        IsCombatSupplyOrWeapon = true,
                        BonusAtk = 44,
                        BonusMatk = 30,
                        BonusStats = new PrimaryStats(6, 3, 4, 2, 4, 2)
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "couraca_bastilha_nv22",
                        Name = "Couraca da Bastilha do Sol",
                        Description = "Armadura reforcada contra calor extremo e geada (Nv. 22).",
                        Slot = EquipmentSlot.Armor,
                        Rarity = ItemRarity.Raro,
                        RequiredLevel = 22,
                        BasePrice = 460,
                        DefaultTargetStock = 5,
                        IsCombatSupplyOrWeapon = true,
                        BonusDef = 42,
                        BonusMdef = 30,
                        BonusHp = 160,
                        BonusStats = new PrimaryStats(2, 7, 2, 5, 2, 2)
                    }
                ]
            });

            list.Add(new WorldNpc
            {
                Id = "npc_mira",
                Name = "Cronista Mira",
                Role = NpcRole.QuestGuide,
                RoleLabel = "Guia da Bastilha",
                Personality = "Cartografa que monitora criaturas da Tundra e do Deserto Escaldante.",
                Glyph = 'Q',
                ColorHex = "#CC88FF",
                X = mid.X,
                Y = mid.Y + 3,
                AllowedActions = ["none", "offer_quest", "small_discount"],
                ShopCatalog = []
            });
        }

        // NPCs da Cidade Leste — Cidadela Astral (equipamentos e suprimentos de alto nível Nv. 50–85)
        if (easternCitySpawn is { } east)
        {
            list.Add(new WorldNpc
            {
                Id = "npc_orin",
                Name = "Arquivista Orin",
                Role = NpcRole.Merchant,
                RoleLabel = "Mercador Astral",
                Personality = "Estudioso das Ruinas Arcanas e do Abismo que vende elixires de elite para veteranos.",
                Glyph = 'M',
                ColorHex = "#66EEFF",
                X = east.X - 3,
                Y = east.Y - 2,
                AllowedActions = ["none", "open_shop", "small_discount", "offer_quest"],
                ShopCatalog =
                [
                    new ShopItemTemplate
                    {
                        TemplateId = "elixir_vida_supremo",
                        Name = "Elixir Vital Supremo",
                        Description = "Restaura 650 de Vida e 250 de Mana fora de combate.",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Epico,
                        RequiredLevel = 45,
                        BasePrice = 260,
                        DefaultTargetStock = 12,
                        IsCombatSupplyOrWeapon = true,
                        IsConsumable = true,
                        RestoreHp = 650,
                        RestoreMp = 250
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "anel_astral_nv55",
                        Name = "Anel da Cidadela Astral",
                        Description = "Anel arcano de alta potencia para expedicoes vulcanicas e abissais.",
                        Slot = EquipmentSlot.Ring1,
                        Rarity = ItemRarity.Epico,
                        RequiredLevel = 55,
                        BasePrice = 980,
                        DefaultTargetStock = 4,
                        IsCombatSupplyOrWeapon = true,
                        BonusAtk = 28,
                        BonusMatk = 36,
                        BonusHp = 180,
                        BonusMp = 90,
                        BonusStats = new PrimaryStats(6, 6, 10, 8, 6, 6)
                    }
                ]
            });

            list.Add(new WorldNpc
            {
                Id = "npc_draven",
                Name = "Draven, Forjador Abissal",
                Role = NpcRole.Blacksmith,
                RoleLabel = "Ferreiro de Elite",
                Personality = "Forjador lendario que molda obsidiana vulcanica para expedicoes de alto nivel.",
                Glyph = 'F',
                ColorHex = "#FF8844",
                X = east.X + 3,
                Y = east.Y - 2,
                AllowedActions = ["none", "open_shop", "small_discount"],
                ShopCatalog =
                [
                    new ShopItemTemplate
                    {
                        TemplateId = "montante_obsidiana_nv55",
                        Name = "Lamina de Obsidiana (1H)",
                        Description = "Lamina de alto nivel forjada no calor das Montanhas Vulcanicas.",
                        Slot = EquipmentSlot.MainHand,
                        HandRule = HandRule.OneHanded,
                        Rarity = ItemRarity.Epico,
                        RequiredLevel = 55,
                        BasePrice = 1250,
                        DefaultTargetStock = 4,
                        IsCombatSupplyOrWeapon = true,
                        BonusAtk = 98,
                        BonusMatk = 86,
                        BonusStats = new PrimaryStats(12, 8, 10, 6, 9, 6)
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "armadura_astral_nv55",
                        Name = "Armadura da Cidadela Astral",
                        Description = "Protecao completa para Ruinas Arcanas, Abismo e Fronteira PvP.",
                        Slot = EquipmentSlot.Armor,
                        Rarity = ItemRarity.Epico,
                        RequiredLevel = 55,
                        BasePrice = 1350,
                        DefaultTargetStock = 4,
                        IsCombatSupplyOrWeapon = true,
                        BonusDef = 96,
                        BonusMdef = 82,
                        BonusHp = 420,
                        BonusStats = new PrimaryStats(6, 14, 6, 12, 6, 5)
                    }
                ]
            });

            list.Add(new WorldNpc
            {
                Id = "npc_riven",
                Name = "Comandante Riven",
                Role = NpcRole.GuardCaptain,
                RoleLabel = "Comandante Astral",
                Personality = "Guarda veterano da Cidadela Astral que defende a fronteira contra o Abismo.",
                Glyph = 'G',
                ColorHex = "#66CCFF",
                X = east.X,
                Y = east.Y + 3,
                AllowedActions = ["none", "offer_quest", "join_party_assist", "refuse_service"],
                ShopCatalog = []
            });
        }

        // --- POUCOS NPCs MEMORÁVEIS FORA DAS CIDADES (ESTRADAS, BOSQUES, OÁSIS & SANTUÁRIOS!) ---
        list.AddRange(CreateWildernessNpcs(townSpawn, centralCitySpawn));

        foreach (var npc in list)
        {
            npc.HomeX = npc.X;
            npc.HomeY = npc.Y;
        }

        return list;
    }

    public static List<WorldNpc> CreateWildernessNpcs(GridPos townSpawn, GridPos? centralCitySpawn = null)
    {
        var midY = townSpawn.Y;
        var oasisX = centralCitySpawn.HasValue ? centralCitySpawn.Value.X + 54 : townSpawn.X + 164;

        return
        [
            new WorldNpc
            {
                Id = "npc_wild_gael",
                Name = "Gael, o Bardo Errante",
                Role = NpcRole.QuestGuide,
                RoleLabel = "Viajante da Estrada Real",
                Personality = "Trovador alegre que percorre a Estrada Real entre a Vila de Slopia e a Estalagem do Viajante contando lendas e oferecendo missoes.",
                Glyph = 'N',
                ColorHex = "#66FFEE",
                X = townSpawn.X + 54,
                Y = midY - 1,
                WanderRadius = 6,
                IsWildernessNpc = true,
                AllowedActions = ["none", "offer_quest"],
                ShopCatalog = []
            },
            new WorldNpc
            {
                Id = "npc_wild_hana",
                Name = "Hana, Herbalista das Cerejeiras",
                Role = NpcRole.Merchant,
                RoleLabel = "Herbalista do Bosque",
                Personality = "Alquimista serena que coleta petalas e ervas perto do Santuario das Glicinias para preparar pocoes aos aventureiros.",
                Glyph = 'M',
                ColorHex = "#FFAADD",
                X = townSpawn.X + 16,
                Y = midY - 36,
                WanderRadius = 5,
                IsWildernessNpc = true,
                AllowedActions = ["none", "open_shop", "small_discount"],
                ShopCatalog =
                [
                    new ShopItemTemplate
                    {
                        TemplateId = "pocao_vida_hana",
                        Name = "Cha de Petalas Curativas",
                        Description = "Restaura 95 HP com aroma suave das cerejeiras.",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Incomum,
                        BasePrice = 42,
                        DefaultTargetStock = 12,
                        IsCombatSupplyOrWeapon = true,
                        IsConsumable = true,
                        RestoreHp = 95
                    },
                    new ShopItemTemplate
                    {
                        TemplateId = "pocao_mana_hana",
                        Name = "Orvalho Arcano",
                        Description = "Restaura 65 MP instantaneamente.",
                        Slot = EquipmentSlot.Amulet,
                        Rarity = ItemRarity.Incomum,
                        BasePrice = 46,
                        DefaultTargetStock = 12,
                        IsCombatSupplyOrWeapon = true,
                        IsConsumable = true,
                        RestoreMp = 65
                    }
                ]
            },
            new WorldNpc
            {
                Id = "npc_wild_tariq",
                Name = "Tariq, Ferreiro Nomade",
                Role = NpcRole.Blacksmith,
                RoleLabel = "Forjador do Oasis",
                Personality = "Artesao do deserto que monta sua tenda perto do Oasis das Aguas Claras vendendo laminas temperadas na areia.",
                Glyph = 'F',
                ColorHex = "#FFAA55",
                X = oasisX - 6,
                Y = midY - 2,
                WanderRadius = 4,
                IsWildernessNpc = true,
                AllowedActions = ["none", "open_shop", "offer_quest", "small_discount"],
                ShopCatalog =
                [
                    new ShopItemTemplate
                    {
                        TemplateId = "cimitarra_oasis",
                        Name = "Cimitarra do Oasis",
                        Description = "Lamina curva leve forjada para cruzar o deserto.",
                        Slot = EquipmentSlot.MainHand,
                        HandRule = HandRule.OneHanded,
                        Rarity = ItemRarity.Raro,
                        RequiredLevel = 16,
                        BasePrice = 240,
                        DefaultTargetStock = 4,
                        IsCombatSupplyOrWeapon = true,
                        BonusAtk = 26,
                        BonusStats = new PrimaryStats(3, 0, 0, 0, 5, 2)
                    }
                ]
            },
            new WorldNpc
            {
                Id = "npc_wild_orpheus",
                Name = "Orpheus, Eremita das Ruinas",
                Role = NpcRole.QuestGuide,
                RoleLabel = "Estudioso dos Monolitos",
                Personality = "Sabio solitario que vagueia pela floresta oeste investigando o Circulo Megalitico e antigas runas.",
                Glyph = 'N',
                ColorHex = "#CC99FF",
                X = townSpawn.X - 28,
                Y = midY - 4,
                WanderRadius = 6,
                IsWildernessNpc = true,
                AllowedActions = ["none", "offer_quest"],
                ShopCatalog = []
            },
            new WorldNpc
            {
                Id = "npc_wild_mirna",
                Name = "Mirna, Batedora do Pantano",
                Role = NpcRole.GuardCaptain,
                RoleLabel = "Rastreadora Selvagem",
                Personality = "Cacadora experiente que patrulha as estradas ao sul da Vila de Slopia vigiando monstros do pantano.",
                Glyph = 'G',
                ColorHex = "#77EE99",
                X = townSpawn.X + 4,
                Y = midY + 28,
                WanderRadius = 6,
                IsWildernessNpc = true,
                AllowedActions = ["none", "offer_quest", "join_party_assist"],
                ShopCatalog = []
            }
        ];
    }

    public static CombatantState CreateGuardAssistCombatant(int referenceLevel)
    {
        var lvl = Math.Clamp(referenceLevel + 1, 2, 100);
        var stats = new PrimaryStats(11 + lvl, 12 + lvl, 6 + (lvl / 2), 9 + (lvl / 2), 10 + (lvl / 2), 8);
        var derived = StatsCalculator.CalculateDerived(lvl, stats, weaponAtk: 8 + lvl, armorDef: 7 + lvl);

        var c = new CombatantState
        {
            Id = "npc_assist_valeria",
            Name = "Capita Valeria (Aliada)",
            Glyph = 'G',
            IsPlayer = false,
            IsNpcAlly = true,
            Side = CombatantSide.Allies,
            Level = lvl,
            Stats = stats,
            Derived = derived,
            Hp = derived.MaxHp,
            MaxHp = derived.MaxHp,
            Mp = derived.MaxMp,
            MaxMp = derived.MaxMp,
            Atb = 350,
            Threat = 25.0
        };

        c.Skills.Add(new SkillDefinition
        {
            Id = "npc_valeria_bastião",
            Name = "Estandarte da Guarda",
            Description = "Golpe disciplinado que provoca inimigos e protege a Capita.",
            Kind = SkillKind.Active,
            Target = SkillTarget.SingleEnemy,
            Element = ElementType.Holy,
            MpCost = 10,
            Effects =
            [
                new EffectOperation { Op = EffectOp.Damage, ScalingStat = StatKind.Str, Multiplier = 1.35, DamageType = DamageType.Physical, Element = ElementType.Holy },
                new EffectOperation { Op = EffectOp.ThreatMod, Multiplier = 1.6, Flat = 15 }
            ]
        });

        return c;
    }

    public static NpcQuestDto CreateDynamicQuest(WorldNpc npc, WorldEventType activeEvent, int playerLevel)
    {
        if (activeEvent == WorldEventType.TownInvasion)
        {
            return new NpcQuestDto(
                $"q_inv_{npc.Id}",
                "Defesa dos Portoes de Slopia",
                "Derrote 2 invasores atacando o portao leste da Vila de Slopia.",
                Progress: 0,
                Goal: 2,
                RewardGold: 160,
                RewardXp: 110 + (playerLevel * 15),
                RewardReputation: 18,
                IsAccepted: false,
                IsCompleted: false);
        }

        if (activeEvent == WorldEventType.MeteorFall)
        {
            return new NpcQuestDto(
                $"q_met_{npc.Id}",
                "Fragmentos do Meteoro",
                "Derrote 2 monstros estelares na cratera do meteoro.",
                Progress: 0,
                Goal: 2,
                RewardGold: 180,
                RewardXp: 130 + (playerLevel * 18),
                RewardReputation: 16,
                IsAccepted: false,
                IsCompleted: false);
        }

        if (activeEvent == WorldEventType.NpcInDistress)
        {
            return new NpcQuestDto(
                $"q_res_{npc.Id}",
                "Resgate da Caravana",
                "Elimine 2 saqueadores da emboscada e salve o viajante.",
                Progress: 0,
                Goal: 2,
                RewardGold: 150,
                RewardXp: 100 + (playerLevel * 14),
                RewardReputation: 20,
                IsAccepted: false,
                IsCompleted: false);
        }

        return npc.Role switch
        {
            NpcRole.Blacksmith => new NpcQuestDto(
                "q_bram_patrulha",
                "Aco e Coragem",
                "Derrote 3 monstros nas terras selvagens para proteger as rotas de minerio.",
                Progress: 0,
                Goal: 3,
                RewardGold: 120,
                RewardXp: 90 + (playerLevel * 12),
                RewardReputation: 12,
                IsAccepted: false,
                IsCompleted: false),
            NpcRole.GuardCaptain => new NpcQuestDto(
                "q_valeria_fronteira",
                "Patrulha das Planicies",
                "Derrote 2 monstros fora da vila para manter o perimetro seguro.",
                Progress: 0,
                Goal: 2,
                RewardGold: 110,
                RewardXp: 85 + (playerLevel * 12),
                RewardReputation: 15,
                IsAccepted: false,
                IsCompleted: false),
            _ => new NpcQuestDto(
                "q_lyra_cronicas",
                "Cronicas da Fronteira",
                "Derrote 2 criaturas selvagens e relate suas descobertas.",
                Progress: 0,
                Goal: 2,
                RewardGold: 100,
                RewardXp: 80 + (playerLevel * 10),
                RewardReputation: 12,
                IsAccepted: false,
                IsCompleted: false)
        };
    }
}
