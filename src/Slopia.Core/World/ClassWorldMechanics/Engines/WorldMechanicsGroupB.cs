using Slopia.Core.Models;

namespace Slopia.Core.World.ClassWorldMechanics.Engines;

// === 19..36: Mecânicas Exclusivas de Gameplay Fora de Combate (Overworld) ===

public sealed class BarbaroWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "barbaro";
    public string PassiveName => "Força Bruta de Desbravador";
    public string PassiveDescription => "Esmaga armadilhas no caminho e coleta +20% ouro extra de monstros.";
    public string FieldAbilityName => "Rugido Intimidador";
    public string FieldAbilityDescription => "Afugenta monstros de nível inferior em raio 6 evitando lutas triviais.";
    public int FieldCooldownTicks => 200;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { TrapImmunity = true, ExtraGoldPercent = 0.20 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.IntimidateRoar, "Rugido Intimidador! Monstros mais fracos recuaram aterrorizados!", DropAggroInRadius: true, AggroRadiusEffect: 7, PushMonstersDistance: 3);
}

public sealed class PirataWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "pirata";
    public string PassiveName => "Faro de Tesouro & Bote Corsário";
    public string PassiveDescription => "+25% ouro em baús/saques, atravessa águas e detecta baús de tesouro de longe.";
    public string FieldAbilityName => "Onda do Conquistador";
    public string FieldAbilityDescription => "Atordoa/dispersa monstros fracos no raio 6 limpando o caminho sem iniciar combate.";
    public int FieldCooldownTicks => 240;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { CanWalkWater = true, ExtraGoldPercent = 0.25, RadarFlags = WorldRadarFlags.Chests, RadarRadius = 22 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.ConquerorWave, "Onda do Conquistador! Criaturas inferiores perderam a consciência sob sua vontade.", StunWeakMonstersInRadius: true, DropAggroInRadius: true, AggroRadiusEffect: 7);
}

public sealed class AlquimistaWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "alquimista";
    public string PassiveName => "Alquimia de Campo";
    public string PassiveDescription => "Descontos em reagentes (-12%), ouro extra em transmutações e maior eficiência de elixires.";
    public string FieldAbilityName => "Transmutação Instantânea";
    public string FieldAbilityDescription => "Transmuta 1 item Comum da mochila em Elixir + Ouro OU restaura +30% HP/MP em campo.";
    public int FieldCooldownTicks => 240;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { ShopDiscountPercent = 0.12, ExtraGoldPercent = 0.15, InstantIdentifyRare = true };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.FieldTransmute, "Transmutação Instantânea! Matéria reorganizada em elixir e energia vital.", TransmuteCommonItem: true, HealHpPercent: 30, RestoreMpPercent: 30);
}

public sealed class EspadachimEspiritualWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "espadachim_espiritual";
    public string PassiveName => "Passo Relâmpago (Shunpo)";
    public string PassiveDescription => "Movimentação fluida (ignora penalidade diagonal) e percepção espiritual de chefes.";
    public string FieldAbilityName => "Flash Espiritual";
    public string FieldAbilityDescription => "Desliza 5 tiles atravessando monstros sem acionar emboscadas.";
    public int FieldCooldownTicks => 160;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { IgnoreDiagonalPenalty = true, RadarFlags = WorldRadarFlags.Bosses | WorldRadarFlags.RareMobs, RadarRadius = 18 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.SpiritualFlash, "Shunpo! Você deslizou 5 tiles deixando apenas um rastro espiritual.", DashDistance: 5, IgnoreObstaclesDuringDash: false, StealthTicks: 60);
}

public sealed class CavaleiroDraconicoWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "cavaleiro_draconico";
    public string PassiveName => "Pele de Escamas";
    public string PassiveDescription => "Caminha impune sobre Lava/armadilhas ígneas e recebe +20% ouro/saque de gigantes.";
    public string FieldAbilityName => "Voo Rasante Dracônico";
    public string FieldAbilityDescription => "Salta 4 tiles sobre rios, lava ou cercas aterrissando com escudo dracônico.";
    public int FieldCooldownTicks => 180;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { CanWalkLava = true, TrapImmunity = true, ExtraGoldPercent = 0.20 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.DragonLeap, "Voo Rasante Dracônico! Você cruzou o terreno pelo ar com escamas armadas.", DashDistance: 4, IgnoreObstaclesDuringDash: true, PreBattleShield: Math.Max(35, ctx.PlayerLevel * 9));
}

public sealed class InvocadorEspiritosWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "invocador_espiritos";
    public string PassiveName => "Guardião Astral no Mapa";
    public string PassiveDescription => "Seu Avatar interage com baús/corpos à distância (+3 tiles) e intercepta armadilhas.";
    public string FieldAbilityName => "Projeção Astral";
    public string FieldAbilityDescription => "Estende alcance de interação e revela tesouros/perigos em raio 20.";
    public int FieldCooldownTicks => 200;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { InteractRangeBonus = 3, TrapImmunity = true };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.AstralInteract, "Projeção Astral! Seu Avatar sondou a região e interagiu à distância.", InteractRanged: true, RadarRevealRadius: 20, RadarRevealFlags: WorldRadarFlags.Chests | WorldRadarFlags.Traps | WorldRadarFlags.Bosses);
}

public sealed class GuerreiroKiWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "guerreiro_ki";
    public string PassiveName => "Sentir Ki & Voo Curto";
    public string PassiveDescription => "Detecta aliados da Party e chefes em todo o andar Z e flutua sobre água/armadilhas.";
    public string FieldAbilityName => "Transmissão Instantânea";
    public string FieldAbilityDescription => "Teleporta instantaneamente até um membro da Party no mesmo andar (ou avança 5 tiles solo).";
    public int FieldCooldownTicks => 200;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { CanWalkWater = true, TrapImmunity = true, RadarFlags = WorldRadarFlags.PartyMembers | WorldRadarFlags.Bosses, RadarRadius = 26 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.InstantTransmission, "Transmissão Instantânea! Você travou o Ki e teleportou em um flash.", TeleportToPartyMate: true, DashDistance: 5, IgnoreObstaclesDuringDash: true);
}

public sealed class CavaleiroAntimagiaWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "cavaleiro_antimagia";
    public string PassiveName => "Corpo Sem Mana";
    public string PassiveDescription => "Imune a armadilhas arcanas e movimento acelerado em áreas perigosas.";
    public string FieldAbilityName => "Corte Dissipador";
    public string FieldAbilityDescription => "Limpa armadilhas/perigos no mapa em raio 4 e concede velocidade de caçada.";
    public int FieldCooldownTicks => 180;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { TrapImmunity = true, MoveCooldownDelta = -1 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.DispelField, "Corte Dissipador! Armadilhas e barreiras mágicas próximas foram anuladas.", ClearFieldHazards: true, SpeedBuffTicks: 140);
}

public sealed class CeifadorSerraWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "ceifador_serra";
    public string PassiveName => "Fome de Sangue";
    public string PassiveDescription => "Recupera +25% HP automaticamente após vencer qualquer combate e caça em ritmo frenético.";
    public string FieldAbilityName => "Arranque da Serra";
    public string FieldAbilityDescription => "Avança 4 tiles em velocidade frenética iniciando a próxima batalha com +250 BTA.";
    public int FieldCooldownTicks => 160;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { PostBattleHealPercent = 0.25, InitialBattleAtbBonus = 150 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.ChainsawRush, "VRUMM! Motor ligado — arrancada de 4 tiles (+250 BTA na próxima batalha).", DashDistance: 4, SpeedBuffTicks: 120, PreBattleAtbBonus: 250);
}

public sealed class DuelistaArcanosWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "duelista_arcanos";
    public string PassiveName => "Coração das Cartas";
    public string PassiveDescription => "+18% chance de raridade superior em drops e baús + sorte em ouro.";
    public string FieldAbilityName => "Sacar Carta do Destino";
    public string FieldAbilityDescription => "Sorteia 1 bênção poderosa de campo (Furtividade, Escudo, Radar, Velocidade ou BTA).";
    public int FieldCooldownTicks => 200;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { LootRarityBonus = 0.18, ExtraGoldPercent = 0.12 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) => (Math.Abs(ctx.RandomSeed) % 4) switch
    {
        0 => new(true, FieldAbilityEffectKind.DrawDestinyCard, "Carta do Destino: [Manto Arcano]! Furtividade por 8s.", StealthTicks: 160),
        1 => new(true, FieldAbilityEffectKind.DrawDestinyCard, "Carta do Destino: [Força Espelho]! Escudo massivo pré-batalha.", PreBattleShield: Math.Max(55, ctx.PlayerLevel * 14)),
        2 => new(true, FieldAbilityEffectKind.DrawDestinyCard, "Carta do Destino: [Olho do Milênio]! Radar completo de baús e chefes.", RadarRevealRadius: 24, RadarRevealFlags: WorldRadarFlags.Chests | WorldRadarFlags.Bosses | WorldRadarFlags.RareMobs),
        _ => new(true, FieldAbilityEffectKind.DrawDestinyCard, "Carta do Destino: [Pote da Velocidade]! Corrida +300 BTA inicial.", SpeedBuffTicks: 160, PreBattleAtbBonus: 300)
    };
}

public sealed class BruxoRunicoWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "bruxo_runico";
    public string PassiveName => "Sentidos de Bruxo";
    public string PassiveDescription => "Destaca rastros, baús, armadilhas e fraquezas dos monstros próximos no mapa.";
    public string FieldAbilityName => "Meditação & Alquimia Rúnica";
    public string FieldAbilityDescription => "Restaura +45% HP/MP e prepara Escudo Quen para a próxima batalha.";
    public int FieldCooldownTicks => 260;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { RadarFlags = WorldRadarFlags.Chests | WorldRadarFlags.Traps | WorldRadarFlags.Weaknesses | WorldRadarFlags.RareMobs, RadarRadius = 18 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.WitcherMeditate, "Meditação Rúnica! Óleos aplicados, +45% HP/MP restaurados e Sinal Quen armado.", HealHpPercent: 45, RestoreMpPercent: 45, PreBattleShield: Math.Max(40, ctx.PlayerLevel * 10));
}

public sealed class AndarilhoVazioWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "andarilho_vazio";
    public string PassiveName => "Ecos do Abismo";
    public string PassiveDescription => "Visão nítida nos subsolos (Z=-1..-3) e reduz em -45% a penalidade de morte PvE.";
    public string FieldAbilityName => "Manto de Mariposa (Dash Sombrio)";
    public string FieldAbilityDescription => "Dash invulnerável de 3 tiles atravessando monstros e armadilhas.";
    public int FieldCooldownTicks => 140; // 7s
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { ClearSubsoilVignette = true, DeathPenaltyReduction = 0.45, KeepDeathRecoveryGhost = true, TrapImmunity = true };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.ShadowDash, "Manto de Mariposa! Você atravessou obstáculos em forma sombria (3 tiles).", DashDistance: 3, IgnoreObstaclesDuringDash: true, StealthTicks: 60);
}

public sealed class CacadorCinzasWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "cacador_cinzas";
    public string PassiveName => "Resiliência das Cinzas";
    public string PassiveDescription => "Reduz penalidade de morte PvE (-35%) e restaura +15% HP após cada batalha.";
    public string FieldAbilityName => "Acender Fogueira de Cinzas";
    public string FieldAbilityDescription => "Acende uma fogueira de descanso no mapa curando 80% HP/MP e salvando âncora de retorno.";
    public int FieldCooldownTicks => 400; // 20s
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { DeathPenaltyReduction = 0.35, PostBattleHealPercent = 0.15 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.AshBonfire, "FOGUEIRA ACESA! Vitalidade restaurada (+80% HP/MP) e ponto de retorno marcado.", PlaceAshBonfire: true, HealHpPercent: 80, RestoreMpPercent: 80, SaveOrToggleAnchor: true);
}

public sealed class LancaAereaWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "lanca_aerea";
    public string PassiveName => "Mobilidade Vertical";
    public string PassiveDescription => "Alcança escadas/objetos a +2 tiles, ignora penalidade diagonal e ganha +200 BTA inicial.";
    public string FieldAbilityName => "Disparo de Gancho";
    public string FieldAbilityDescription => "Puxa você instantaneamente 6 tiles sobre água, armadilhas e desníveis.";
    public int FieldCooldownTicks => 160;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { InteractRangeBonus = 2, IgnoreDiagonalPenalty = true, InitialBattleAtbBonus = 200 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.GrappleHook, "Disparo de Gancho! Você cortou o ar avançando 6 tiles!", DashDistance: 6, IgnoreObstaclesDuringDash: true);
}

public sealed class EngenheiroArcanoWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "engenheiro_arcano";
    public string PassiveName => "Oficina Portátil";
    public string PassiveDescription => "Desarma armadilhas colhendo +60g em peças e ganha -12% de desconto em ferreiros/lojas.";
    public string FieldAbilityName => "Implantar Torreta Hextec";
    public string FieldAbilityDescription => "Posiciona torreta/radar no mapa: escaneia a área e entra lutando na próxima batalha.";
    public int FieldCooldownTicks => 240;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { TrapImmunity = true, ExtraTrapYieldGold = 60, ShopDiscountPercent = 0.12 };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.DeployTurret, "Torreta Hextec implantada! Radar ativo e suporte automático pronto para a próxima luta.", DeploySupportTurret: true, RadarRevealRadius: 18, RadarRevealFlags: WorldRadarFlags.Traps | WorldRadarFlags.Chests | WorldRadarFlags.RareMobs);
}

public sealed class CampeaoOlimpoWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "campeao_olimpo";
    public string PassiveName => "Vigor de Semideus";
    public string PassiveDescription => "Recupera +20% HP após vitórias e recebe +20% ouro/saque em batalhas de elite.";
    public string FieldAbilityName => "Salto Sísmico";
    public string FieldAbilityDescription => "Salta 3 tiles com onda de choque afastando mobs fracos e iniciando luta com +220 BTA.";
    public int FieldCooldownTicks => 180;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { PostBattleHealPercent = 0.20, ExtraGoldPercent = 0.20, TrapImmunity = true };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.SeismicLeap, "Salto Sísmico! Impacto abalou o chão (+220 BTA inicial).", DashDistance: 3, PushMonstersDistance: 2, PreBattleAtbBonus: 220);
}

public sealed class PsionicoEsperWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "psionico_esper";
    public string PassiveName => "Telecinese de Campo";
    public string PassiveDescription => "Interage com baús, corpos e objetos a até 4 tiles de distância e flutua sobre armadilhas.";
    public string FieldAbilityName => "Pulso Telecinético";
    public string FieldAbilityDescription => "Empurra todos os monstros agressivos 4 tiles para longe e zera perseguição.";
    public int FieldCooldownTicks => 180;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { InteractRangeBonus = 4, TrapImmunity = true, CanWalkWater = true };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.TelekineticPush, "Pulso Telecinético! Monstros próximos foram arremessados para longe.", PushMonstersDistance: 4, DropAggroInRadius: true, AggroRadiusEffect: 6);
}

public sealed class MestreAlmasWorldMechanic : IWorldClassMechanic
{
    public string ClassId => "mestre_almas";
    public string PassiveName => "Vontade Inabalável";
    public string PassiveDescription => "Aura de coragem para a Party, movimento mais veloz em grupo e -40% penalidade de morte.";
    public string FieldAbilityName => "Broca Perfuradora";
    public string FieldAbilityDescription => "Perfura terreno avançando 4 tiles, limpa armadilhas e arma Escudo Espiral.";
    public int FieldCooldownTicks => 200;
    public WorldPassiveModifiers ComputePassiveModifiers(WorldMechanicContext ctx) => new() { MoveCooldownDelta = ctx.IsInParty ? -1 : 0, DeathPenaltyReduction = 0.40, OverworldPartyRegenBonus = true };
    public FieldAbilityResult ExecuteFieldAbility(WorldFieldActionContext ctx) =>
        new(true, FieldAbilityEffectKind.SpiralDrill, "BROCA PERFURADORA! Nada bloqueia a Espiral (avançou 4 tiles + Escudo armado).", DashDistance: 4, IgnoreObstaclesDuringDash: true, ClearFieldHazards: true, PreBattleShield: Math.Max(45, ctx.PlayerLevel * 11));
}
