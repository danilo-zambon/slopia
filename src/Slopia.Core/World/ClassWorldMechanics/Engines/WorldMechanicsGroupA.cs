using Slopia.Core.Models;

namespace Slopia.Core.World.ClassWorldMechanics.Engines;

// === 1..18: Mecânicas Exclusivas de Gameplay Fora de Combate (Overworld) ===

public sealed class GuerreiroWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "guerreiro";
    public string PassiveName => "Passo Disciplinado";
    public string PassiveDescription => "Ignora armadilhas leves de piso e inicia combates frontais com +150 BTA.";
    public string FieldAbilityName => "Investida de Corte";
    public string FieldAbilityDescription => "Avança 3 tiles em linha reta preparando +200 BTA para emboscada.";
    public int FieldCooldownTicks => 160; // 8s
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { TrapImmunity = true, InitialBattleAtbBonus = 150 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.Dash, "Investida de Corte! Avançou com lâmina em riste (+200 BTA na próxima luta).", DashDistance: 3, PreBattleAtbBonus: 200);
}

public sealed class LadinoWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "ladino";
    public string PassiveName => "Passos Silenciosos & Arrombamento";
    public string PassiveDescription => "Reduz raio de aggro inimigo em -40% e abre baús sem despertar Guardiões.";
    public string FieldAbilityName => "Manto de Furtividade";
    public string FieldAbilityDescription => "Fica invisível contra monstros por 10s e zera perseguição próxima.";
    public int FieldCooldownTicks => 240; // 12s
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { AggroRadiusMultiplier = 0.60, BypassChestGuards = true, FleeBonusChance = 0.25 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.Stealth, "Manto de Furtividade! Você desapareceu nas sombras (10s de furtividade).", StealthTicks: 200, DropAggroInRadius: true, AggroRadiusEffect: 8);
}

public sealed class MagoWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "mago";
    public string PassiveName => "Leitura Arcana Instantânea";
    public string PassiveDescription => "Detecta baús/auras mágicas através de paredes e identifica itens raros com agilidade.";
    public string FieldAbilityName => "Salto Arcano (Blink)";
    public string FieldAbilityDescription => "Teleporta 4 tiles atravessando fendas, cercas ou rios estreitos.";
    public int FieldCooldownTicks => 180; // 9s
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { RadarFlags = WorldRadarFlags.Chests | WorldRadarFlags.ThroughWalls, RadarRadius = 14, InstantIdentifyRare = true };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.Blink, "Salto Arcano! Você dobrou o espaço avançando 4 tiles.", DashDistance: 4, IgnoreObstaclesDuringDash: true);
}

public sealed class ClerigoWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "clerigo";
    public string PassiveName => "Aura de Bênção de Viagem";
    public string PassiveDescription => "Regenera HP/MP de todo o grupo fora de cidades e corta penalidade de morte PvE pela metade.";
    public string FieldAbilityName => "Farol de Consagração";
    public string FieldAbilityDescription => "Cura +35% HP/MP do grupo próximo e afasta monstros agressivos.";
    public int FieldCooldownTicks => 300; // 15s
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { OverworldPartyRegenBonus = true, DeathPenaltyReduction = 0.50 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.Consecrate, "Farol de Consagração! Luz sagrada curou o grupo (+35% HP/MP) e afastou agressores.", HealHpPercent: 35, RestoreMpPercent: 35, HealParty: true, DropAggroInRadius: true, AggroRadiusEffect: 7);
}

public sealed class GuardiaoWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "guardiao";
    public string PassiveName => "Vanguarda de Escolta";
    public string PassiveDescription => "Impede que monstros extras sejam puxados ao iniciar lutas e concede imunidade a armadilhas.";
    public string FieldAbilityName => "Baluarte de Marcha";
    public string FieldAbilityDescription => "Ergue escudo pré-batalha (+35% HP) e protege contra emboscadas.";
    public int FieldCooldownTicks => 240;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { PreventExtraMobPull = true, TrapImmunity = true };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.VanguardWard, "Baluarte de Marcha! Escudo protetor armado para a próxima batalha.", PreBattleShield: Math.Max(45, ctx.PlayerLevel * 12));
}

public sealed class CacadorWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "cacador";
    public string PassiveName => "Rastreio de Presa";
    public string PassiveDescription => "Revela no radar monstros raros, chefes da Hunt, armadilhas ocultas e baús no andar Z.";
    public string FieldAbilityName => "Armadilha de Campo";
    public string FieldAbilityDescription => "Planta armadilha física no terreno; o próximo monstro entra na luta Atordoado e Marcado.";
    public int FieldCooldownTicks => 220;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new()
    {
        RadarFlags = WorldRadarFlags.RareMobs | WorldRadarFlags.Bosses | WorldRadarFlags.Traps | WorldRadarFlags.Chests,
        RadarRadius = 20,
        TrapImmunity = true
    };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.PlaceWorldTrap, "Armadilha de Campo armada! O próximo combate iniciará com a presa atordoada.", PlantOverworldTrap: true, RadarRevealRadius: 22, RadarRevealFlags: WorldRadarFlags.RareMobs | WorldRadarFlags.Bosses | WorldRadarFlags.Traps);
}

public sealed class NecromanteWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "necromante";
    public string PassiveName => "Soberania sobre Mortos";
    public string PassiveDescription => "Reduz aggro em áreas sombrias/subsolos (-35%) e regenera vitais após abates.";
    public string FieldAbilityName => "Passo das Sombras";
    public string FieldAbilityDescription => "Marca uma sombra-âncora no mapa; reativar troca de posição instantaneamente (até 16 tiles).";
    public int FieldCooldownTicks => 200;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { AggroRadiusMultiplier = ctx.Z < 0 ? 0.55 : 0.78, PostBattleHealPercent = 0.12 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.ShadowAnchorSwap, ctx.HasSavedAnchor ? "Passo das Sombras! Você trocou de posição com sua âncora sombria." : "Âncora Sombria fincada neste tile! Pressione novamente para retornar.", SaveOrToggleAnchor: true);
}

public sealed class CronomanteWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "cronomante";
    public string PassiveName => "Aceleração de Fluxo";
    public string PassiveDescription => "Teleporte remoto por Waystones é 100% gratuito (0g) e movimento ganha fluidez.";
    public string FieldAbilityName => "Âncora Cronológica";
    public string FieldAbilityDescription => "Salva sua posição (X,Y,Z) e vitais; reativar rebobina seu corpo de volta à âncora.";
    public int FieldCooldownTicks => 220;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { RemoteWaystoneFree = true, MoveCooldownDelta = -1 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.ChronoAnchorRewind, ctx.HasSavedAnchor ? "Âncora Cronológica! Seu corpo rebobinou no tempo para o ponto salvo." : "Instante salvo na Âncora Cronológica! Reative para voltar no tempo.", SaveOrToggleAnchor: true, HealHpPercent: ctx.HasSavedAnchor ? 25 : 0);
}

public sealed class TreinadorBestasWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "treinador_bestas";
    public string PassiveName => "Escolta Bestial";
    public string PassiveDescription => "Sua equipe bestial acalma feras selvagens (-30% aggro) e localiza criaturas capturáveis.";
    public string FieldAbilityName => "Instinto de Montaria";
    public string FieldAbilityDescription => "Acelera drasticamente a exploração por 12s e revela feras raras próximas.";
    public int FieldCooldownTicks => 240;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new()
    {
        AggroRadiusMultiplier = ctx.CapturedCompanionsCount > 0 ? 0.70 : 0.85,
        RadarFlags = WorldRadarFlags.RareMobs,
        RadarRadius = 16
    };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.MountSprint, "Instinto de Montaria! Velocidade de exploração ampliada por 12s e faro ativo.", SpeedBuffTicks: 240, RadarRevealRadius: 20, RadarRevealFlags: WorldRadarFlags.RareMobs);
}

public sealed class PaladinoWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "paladino";
    public string PassiveName => "Autoridade Templária";
    public string PassiveDescription => "-15% preços em lojas de cidades e imunidade visual à escuridão de subsolos.";
    public string FieldAbilityName => "Juramento de Luz";
    public string FieldAbilityDescription => "Ilumina cavernas (Z=-1..-3), revela armadilhas e concede Escudo pré-batalha.";
    public int FieldCooldownTicks => 220;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { ShopDiscountPercent = 0.15, ClearSubsoilVignette = true };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.IlluminateSubsoil, "Juramento de Luz! As trevas recuaram, armadilhas reveladas e Escudo armado.", PreBattleShield: Math.Max(40, ctx.PlayerLevel * 10), RadarRevealRadius: 18, RadarRevealFlags: WorldRadarFlags.Traps | WorldRadarFlags.Bosses);
}

public sealed class MongeWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "monge";
    public string PassiveName => "Percepção de Aura (En)";
    public string PassiveDescription => "Detecta inimigos e chefes através de paredes e andares Z adjacentes + diagonal fluida.";
    public string FieldAbilityName => "Passo Relâmpago";
    public string FieldAbilityDescription => "Suprime sua aura (6s furtivo) com corrida acrobática instantânea.";
    public int FieldCooldownTicks => 200;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new()
    {
        IgnoreDiagonalPenalty = true,
        RadarFlags = WorldRadarFlags.ThroughWalls | WorldRadarFlags.AdjacentZ | WorldRadarFlags.Bosses,
        RadarRadius = 16
    };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.AuraStep, "Passo Relâmpago! Presença suprimida (6s) e velocidade corporal maximizada.", StealthTicks: 120, SpeedBuffTicks: 120);
}

public sealed class FeiticeiroWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "feiticeiro";
    public string PassiveName => "Véu de Barreira";
    public string PassiveDescription => "Impede invasões indesejadas de mobs extras ao iniciar combates em masmorras e mundo aberto.";
    public string FieldAbilityName => "Troca Espacial";
    public string FieldAbilityDescription => "Salto espacial instantâneo de 5 tiles ignorando barreiras físicas.";
    public int FieldCooldownTicks => 180;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { PreventExtraMobPull = true, RadarFlags = WorldRadarFlags.Weaknesses, RadarRadius = 12 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.SpatialSwap, "Troca Espacial! Você permutou sua posição no espaço (5 tiles).", DashDistance: 5, IgnoreObstaclesDuringDash: true);
}

public sealed class BardoWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "bardo";
    public string PassiveName => "Carisma de Estalagem";
    public string PassiveDescription => "-15% em lojas de NPC, +20% ouro de recompensas e regeneração para a Party ao explorar.";
    public string FieldAbilityName => "Canção de Acampamento";
    public string FieldAbilityDescription => "Permite descansar fora de cidades restaurando 100% HP e MP de todo o grupo próximo.";
    public int FieldCooldownTicks => 600; // 30s
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { ShopDiscountPercent = 0.15, ExtraGoldPercent = 0.20, OverworldPartyRegenBonus = true };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.CampfireRest, "Canção de Acampamento! A melodia restaurou 100% de HP e MP do grupo!", HealHpPercent: 100, RestoreMpPercent: 100, HealParty: true);
}

public sealed class ArqueiroWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "arqueiro";
    public string PassiveName => "Olho de Águia";
    public string PassiveDescription => "Amplia alcance de interação/engajamento (+3 tiles) e inicia combates com +220 BTA.";
    public string FieldAbilityName => "Disparo de Reconhecimento";
    public string FieldAbilityDescription => "Escaneia um raio amplo revelando baús, chefes e fraquezas elementais.";
    public int FieldCooldownTicks => 180;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { InteractRangeBonus = 3, InitialBattleAtbBonus = 220, RadarFlags = WorldRadarFlags.Chests | WorldRadarFlags.Weaknesses, RadarRadius = 18 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.ScoutCone, "Disparo de Reconhecimento! Inimigos, fraquezas e tesouros revelados no radar.", RadarRevealRadius: 24, RadarRevealFlags: WorldRadarFlags.Chests | WorldRadarFlags.Bosses | WorldRadarFlags.RareMobs | WorldRadarFlags.Weaknesses, PreBattleAtbBonus: 200);
}

public sealed class AssassinoWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "assassino";
    public string PassiveName => "Emboscador Letal";
    public string PassiveDescription => "Reduz aggro em -35% e inicia combates com emboscada (+350 BTA inicial).";
    public string FieldAbilityName => "Bomba de Fumaça";
    public string FieldAbilityDescription => "Zera aggro de todos os monstros em raio 6 e concede 8s de furtividade.";
    public int FieldCooldownTicks => 220;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { AggroRadiusMultiplier = 0.65, InitialBattleAtbBonus = 350, FleeBonusChance = 0.30 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.SmokeBomb, "Bomba de Fumaça! Monstros perderam seu rastro e você entrou em furtividade (8s).", StealthTicks: 160, DropAggroInRadius: true, AggroRadiusEffect: 7);
}

public sealed class XamaWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "xama";
    public string PassiveName => "Comunhão com os Biomas";
    public string PassiveDescription => "Caminha livremente sobre água rasa/pântanos e regenera vitais na natureza.";
    public string FieldAbilityName => "Totem Guia Espiritual";
    public string FieldAbilityDescription => "Revela escadas/chefes no andar e restaura +30% HP/MP do grupo.";
    public int FieldCooldownTicks => 260;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { CanWalkWater = true, OverworldPartyRegenBonus = true };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.GuideTotem, "Totem Guia Espiritual! Espíritos curaram a equipe (+30%) e iluminaram objetivos.", HealHpPercent: 30, RestoreMpPercent: 30, HealParty: true, RadarRevealRadius: 24, RadarRevealFlags: WorldRadarFlags.Bosses | WorldRadarFlags.Chests);
}

public sealed class IlusionistaWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "ilusionista";
    public string PassiveName => "Miragem de Caminho";
    public string PassiveDescription => "Distorce a visão de monstros (-35% aggro) e aumenta chance de fuga em +30%.";
    public string FieldAbilityName => "Isca Ilusória";
    public string FieldAbilityDescription => "Projeta um clone que desvia o aggro de todos os monstros ao redor por 9s.";
    public int FieldCooldownTicks => 220;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { AggroRadiusMultiplier = 0.65, FleeBonusChance = 0.30 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.IllusionDecoy, "Isca Ilusória! Um duplo caminhante atraiu a atenção dos monstros liberando passagem.", StealthTicks: 180, DropAggroInRadius: true, AggroRadiusEffect: 8);
}

public sealed class NinjaWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "ninja";
    public string PassiveName => "Mobilidade Shinobi";
    public string PassiveDescription => "Caminha sobre água com Chakra, salta armadilhas e foge com +40% sucesso.";
    public string FieldAbilityName => "Marca de Teleporte (Kunai)";
    public string FieldAbilityDescription => "Finca Kunai marcada no tile; reativar teleporta instantaneamente até ela.";
    public int FieldCooldownTicks => 160;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { CanWalkWater = true, TrapImmunity = true, IgnoreDiagonalPenalty = true, FleeBonusChance = 0.40 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.KunaiTeleport, ctx.HasSavedAnchor ? "Relâmpago Amarelo! Você teleportou instantaneamente para a Kunai marcada." : "Kunai marcada neste tile! Reative para retornar em um piscar de olhos.", SaveOrToggleAnchor: true);
}
