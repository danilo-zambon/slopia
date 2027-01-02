$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$skillsPath = Join-Path $repoRoot "data\skills\arconte_origem_skills.json"
$creaturesPath = Join-Path $repoRoot "data\balance\archon_creation_creatures.json"
$variantPath = Join-Path $repoRoot "data\customization\individualities\variants\arconte_origem_variants.json"
$catalogPath = Join-Path $repoRoot "data\customization\individualities\catalog.json"
$ptBrPath = Join-Path $repoRoot "data\i18n\pt-BR.json"
$ptLocalPath = Join-Path $repoRoot "data\i18n\pt-BR.local.json"

function Save-Utf8NoBom([string]$path, [string]$content) {
    $dir = Split-Path -Parent $path
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [System.IO.File]::WriteAllText($path, $content, (New-Object System.Text.UTF8Encoding($false)))
}

# ==============================================================================
# 1. AS 20 SKILLS DO ARCONTE DA ORIGEM (0 custo, 0 CD, 0 castTime, poder maximo)
# ==============================================================================
$skillSpecs = @(
    @{
        id = "arconte_fonte_inesgotavel"; num = 1; toggle = $true; kind = "ArchonInfiniteSourceToggle"
        targeting = "Self"; range = 0; vfx = "vfx_archon_infinite_source"; anchor = "AttachedToActor"; blend = "Additive"; scale = 3.0
        arch = "AuraPulse"; c1 = "#FFFDF5"; c2 = "#FACC15"; c3 = "#60A5FA"; out = "#1E1B4B"; sfx = "GiantBell"; seed = 95001
        op = "SpeedModifier"; elem = "Radiant"; pot = 2.0; dur = 60000
        namePub = "Fonte Inesgotavel"
        descPub = "Passiva (Ligar/Desligar, 0 custo, 0s CD): enquanto ativa, todos os 24 atributos ficam travados no cap maximo do jogo (exibidos como infinito na ficha), imunes a debuffs, dispel, silencio ou anulacao."
        nameLoc = "Fonte Inesgotavel"
        descLoc = "Passiva (Ligar/Desligar, 0 custo, 0s CD): todos os 24 atributos ficam travados no valor maximo (mostrados como infinito na ficha), imunes a debuffs, dispel, silencio ou qualquer reducao."
    },
    @{
        id = "arconte_decreto_submissao"; num = 2; toggle = $true; kind = "ArchonSubmissionDecreeToggle"
        targeting = "Self"; range = 12; vfx = "vfx_archon_submission_decree"; anchor = "AttachedToActor"; blend = "Additive"; scale = 5.0
        arch = "GravityVortex"; c1 = "#FDE047"; c2 = "#B45309"; c3 = "#FEF9C3"; out = "#291807"; sfx = "GravityCrush"; seed = 95002
        op = "MovementControl"; elem = "Astral"; pot = 1.5; dur = 2000
        namePub = "Decreto de Submissao"
        descPub = "Passiva (Ligar/Desligar, 0 custo, 0s CD): aura de pressao absoluta na tela inteira que forca todos os hostis (inclusive chefes) a se ajoelhar — imoveis e incapazes de agir — e derruba projeteis inimigos no chao."
        nameLoc = "Decreto de Submissao"
        descLoc = "Passiva (Ligar/Desligar, 0 custo, 0s CD): emite aura de pressao absoluta na tela inteira forcando todos os hostis e chefes a se ajoelhar (imoveis e sem reagir) e anulando projeteis inimigos."
    },
    @{
        id = "arconte_heranca_seis_caminhos"; num = 3; toggle = $true; kind = "ArchonSixPathsHeritageToggle"
        targeting = "Self"; range = 12; vfx = "vfx_archon_six_paths"; anchor = "AttachedToActor"; blend = "Additive"; scale = 3.4
        arch = "RunicSeal"; c1 = "#FB923C"; c2 = "#A855F7"; c3 = "#FEF08A"; out = "#1F102E"; sfx = "RunicBell"; seed = 95003
        op = "DirectHeal"; elem = "Radiant"; pot = 3.0; dur = 60000
        namePub = "Heranca dos Seis Caminhos"
        descPub = "Passiva (Ligar/Desligar, 0 custo, 0s CD): concede Sol (9 Esferas da Verdade auto-defensivas/ofensivas, Toque Solar que cura 100%, limpa debuffs e salva/revive, voo, percepcao absoluta e golpes ignorando imunidades) e Lua (Olho dos Seis Aneis, Troca Espaco-Tempo, Ilusao, 6 Caminhos, Colosso Purpura e Selo Planetario Sol-Lua). Abre a barra Seis Caminhos (Alt+1..9)."
        nameLoc = "Heranca dos Seis Caminhos"
        descLoc = "Passiva (Ligar/Desligar, 0 custo, 0s CD): concede Poder Yang (9 Gudodama, Cura Solar que salva/revive, Senjutsu dos Seis Caminhos, voo e percepcao absoluta) e Poder Yin (Rinnegan 6 tomoe, Amenotejikara, Genjutsu, Deva/Preta/Naraka/Humano/Animal/Asura, Susanoo Perfeito + Flecha de Indra e Chibaku Tensei). Abre a barra Seis Caminhos (Alt+1..9)."
    },
    @{
        id = "arconte_portoes_criacao"; num = 4; toggle = $false; kind = "ArchonGatesOfCreation"
        targeting = "Self"; range = 10; vfx = "vfx_archon_creation_portal"; anchor = "CenterpieceWorld"; blend = "Additive"; scale = 3.6
        arch = "DomainBarrier"; c1 = "#FBBF24"; c2 = "#6366F1"; c3 = "#FFFBEB"; out = "#111827"; sfx = "DomainHum"; seed = 95004
        op = "SummonEntity"; elem = "Astral"; pot = 4.0; dur = 60000
        namePub = "Portoes da Criacao"
        descPub = "Ativa instantanea (60s, 0 custo, 0s CD, empilhavel): abre 5 portais dimensionais e invoca 5 criaturas colossais diferentes sorteadas entre 25 especies lendarias, imortais e imunes a controle, cada uma com habilidade propria devastadora."
        nameLoc = "Portoes da Criacao"
        descLoc = "Ativa instantanea (60s, 0 custo, 0s CD, empilhavel): abre 5 portais dourados e invoca 5 criaturas colossais distintas dentre 25 especies, imortais e imunes a controle, com habilidades proprias devastadoras."
    },
    @{
        id = "arconte_micelio_primordial"; num = 5; toggle = $false; kind = "ArchonPrimordialMycelium"
        targeting = "TargetLock"; range = 14; vfx = "vfx_archon_mycelium_spores"; anchor = "CenterpieceWorld"; blend = "Additive"; scale = 2.8
        arch = "ShadowTendrils"; c1 = "#4ADE80"; c2 = "#9333EA"; c3 = "#D9F99D"; out = "#14261B"; sfx = "OrganicSpore"; seed = 95005
        op = "PeriodicDamage"; elem = "Corrosive"; pot = 2.5; dur = 30000
        namePub = "Micelio Primordial"
        descPub = "Ativa instantanea (0 custo, 0s CD): contamina o inimigo alvo com fungo inteligente (amplifica atributos, converte para o seu lado, anda pelo mapa contaminando inimigos e flora em ninhos fungicos, drena Biomassa ao morrer e reproduz fauna nativa contaminada). Usar novamente com qualquer contaminado ativo cancela e dissolve todo o surto."
        nameLoc = "Micelio Primordial"
        descLoc = "Ativa instantanea (0 custo, 0s CD): contamina o alvo com fungo inteligente que converte inimigos, cria ninhos na flora, coleta Biomassa ao morrer e reproduz fauna nativa contaminada. Usar de novo cancela tudo."
    },
    @{
        id = "arconte_dominio_panteao"; num = 6; toggle = $false; kind = "ArchonDomainAbsolutePantheon"
        targeting = "SpatialDomain"; range = 12; vfx = "vfx_archon_pantheon_domain"; anchor = "FullDomainOverlay"; blend = "AlphaBlend"; scale = 6.0
        arch = "DomainBarrier"; c1 = "#FDE047"; c2 = "#312E81"; c3 = "#E0E7FF"; out = "#0B0A1F"; sfx = "DomainHum"; seed = 95006
        op = "ExpandSpatialDomain"; elem = "Astral"; pot = 4.0; dur = 60000
        namePub = "Expansao de Dominio: Panteao Absoluto"
        descPub = "Ativa instantanea (Barreira Fechada 60s, 0 custo, 0s CD, renova ao reusar): prende inimigos na tela inteira e executa em fila sequencial (1 efeito a cada 0,5s, sem repeticao): Ataque (qualquer skill de dano do jogo) -> Buff (qualquer buff, acumulavel) -> Invocacao (a cada 5s, qualquer invocacao do jogo)."
        nameLoc = "Expansao de Dominio: Panteao Absoluto"
        descLoc = "Ativa instantanea (Barreira Fechada 60s, 0 custo, 0s CD, renova ao reusar): ceu de constelacoes douradas e mandala de todas as classes; executa 1 efeito a cada 0,5s sem repeticao: Ataque -> Buff acumulavel -> Invocacao (a cada 5s)."
    },
    @{
        id = "arconte_juizo_ceus"; num = 7; toggle = $false; kind = "ArchonHeavensJudgment"
        targeting = "Self"; range = 12; vfx = "vfx_archon_heavens_judgment"; anchor = "SkyToGround"; blend = "Additive"; scale = 4.5
        arch = "FlameBurst"; c1 = "#EF4444"; c2 = "#F97316"; c3 = "#A855F7"; out = "#260808"; sfx = "FlameWave"; seed = 95007
        op = "DirectDamage"; elem = "Thermal"; pot = 4.5; dur = 30000
        namePub = "Juizo dos Ceus"
        descPub = "Ativa instantanea (30s, 0 custo, 0s CD, empilhavel): tempestade apocaliptica ancorada em voce despejando continuamente 10 calamidades reais sobre inimigos na tela (meteoros, furacoes, raios, terremotos, erupcoes, tsunamis, nevascas, fogo, mini buracos negros e avalanches)."
        nameLoc = "Juizo dos Ceus"
        descLoc = "Ativa instantanea (30s, 0 custo, 0s CD, empilhavel): 10 calamidades naturais caem sem parar sobre inimigos na tela (meteoros, tornados, raios, terremotos, lava, tsunamis, granizo, fogo, mini buracos negros e avalanches), acompanhando o Arconte."
    },
    @{
        id = "arconte_legiao_reflexos"; num = 8; toggle = $false; kind = "ArchonLegionOfReflections"
        targeting = "Self"; range = 10; vfx = "vfx_archon_reflection_clone"; anchor = "AttachedToActor"; blend = "Additive"; scale = 3.0
        arch = "PiercingLance"; c1 = "#38BDF8"; c2 = "#F472B6"; c3 = "#FEF08A"; out = "#11162B"; sfx = "AstralBeam"; seed = 95008
        op = "SummonEntity"; elem = "Astral"; pot = 3.8; dur = 60000
        namePub = "Legiao dos Reflexos"
        descPub = "Ativa instantanea (60s, 0 custo, 0s CD, empilhavel): cria 5 clones do Arconte, cada um com uma individualidade diferente do jogo (sem repeticao), usando todas as skills da classe sorteada sem custo e com seus atributos atuais."
        nameLoc = "Legiao dos Reflexos"
        descLoc = "Ativa instantanea (60s, 0 custo, 0s CD, empilhavel): divide-se em 5 clones, cada um sorteado com uma classe diferente do jogo, usando todas as skills da classe sem custo e com os atributos do Arconte."
    },
    @{
        id = "arconte_existencia_inviolavel"; num = 9; toggle = $true; kind = "ArchonInviolableExistenceToggle"
        targeting = "Self"; range = 0; vfx = "vfx_archon_inviolable_film"; anchor = "AttachedToActor"; blend = "Additive"; scale = 2.8
        arch = "CrystalShards"; c1 = "#FFFBEB"; c2 = "#FDE68A"; c3 = "#EF4444"; out = "#2B1D08"; sfx = "CrystalShatter"; seed = 95009
        op = "ShieldBarrier"; elem = "Radiant"; pot = 5.0; dur = 60000
        namePub = "Existencia Inviolavel"
        descPub = "Passiva (Ligar/Desligar, 0 custo, 0s CD — PRIORIDADE MAXIMA ABSOLUTA): imortalidade total (imune a todo dano, debuff, CC, execucao/OHKO e dispel; devolve ao ponto seguro em zonas letais) + Retaliacao x7 que devolve 7x todo dano recebido ao atacante (e ao dono de invocacoes) ignorando defesas, escudos e imunidades."
        nameLoc = "Existencia Inviolavel"
        descLoc = "Passiva (Ligar/Desligar, 0 custo, 0s CD — PRIORIDADE MAXIMA ABSOLUTA): imune a qualquer dano, debuff, controle, morte instantanea ou dispel + Retaliacao x7 devolvendo 7x todo dano que receberia ao atacante (e dono de invocacao) ignorando qualquer defesa ou imunidade."
    },
    @{
        id = "arconte_chuva_dragoes"; num = 10; toggle = $true; kind = "ArchonCelestialDragonDiveToggle"
        targeting = "Self"; range = 12; vfx = "vfx_archon_dragon_dive"; anchor = "SkyToGround"; blend = "Additive"; scale = 4.2
        arch = "FlameBurst"; c1 = "#FACC15"; c2 = "#F59E0B"; c3 = "#FFFBEB"; out = "#2E1C04"; sfx = "DragonRoar"; seed = 95010
        op = "DirectDamage"; elem = "Radiant"; pot = 3.5; dur = 60000
        namePub = "Chuva de Dragoes Celestiais"
        descPub = "Passiva (Ligar/Desligar, 0 custo, 0s CD): invoca um dragao celestial colossal nos ceus que se divide continuamente em chuvas de dragoes dourados teleguiados que mergulham e explodem nos inimigos da tela, movendo-se com voce e ignorando defesas e imunidades."
        nameLoc = "Chuva de Dragoes Celestiais (Dragon Dive)"
        descLoc = "Passiva (Ligar/Desligar, 0 custo, 0s CD): inspirado no Dragon Dive (Ryusei Korin) — um dragao oriental colossal de aura dourada sobe as nuvens e chove continuamente milhares de pequenos dragoes teleguiados sobre todos os inimigos ao redor, ignorando defesas e imunidades."
    },
    @{
        id = "arconte_roleta_destino"; num = 11; toggle = $false; kind = "ArchonRouletteOfDestiny"
        targeting = "TargetLock"; range = 14; vfx = "vfx_archon_roulette_wheel"; anchor = "AttachedToActor"; blend = "Additive"; scale = 3.2
        arch = "ExpandingWave"; c1 = "#FDE047"; c2 = "#EC4899"; c3 = "#22D3EE"; out = "#21112B"; sfx = "RouletteTick"; seed = 95011
        op = "DirectDamage"; elem = "Astral"; pot = 3.2; dur = 1000
        namePub = "Roleta do Destino"
        descPub = "Ativa instantanea (0 custo, 0s CD, empilhavel): gira uma roleta holografica dourada (0,3s visual sem atraso) sorteando qualquer skill de qualquer classe do jogo (exceto ela mesma) e disparando-a na hora sem custo com seus atributos."
        nameLoc = "Roleta do Destino"
        descLoc = "Ativa instantanea (0 custo, 0s CD, empilhavel): dispara na hora uma skill sorteada entre todas as classes do jogo (exceto ela mesma) sem custo e multiplicada pelos atributos do Arconte (roleta visual rapida em paralelo)."
    },
    @{
        id = "arconte_veu_inexistente"; num = 12; toggle = $true; kind = "ArchonVeilOfNonexistenceToggle"
        targeting = "Self"; range = 0; vfx = "vfx_archon_nonexistence_veil"; anchor = "AttachedToActor"; blend = "Additive"; scale = 2.6
        arch = "EnergyBeam"; c1 = "#E2E8F0"; c2 = "#94A3B8"; c3 = "#FEF08A"; out = "#0F172A"; sfx = "ShadowWhisper"; seed = 95012
        op = "ApplyMark"; elem = "Umbral"; pot = 2.0; dur = 60000
        namePub = "Veu do Inexistente"
        descPub = "Passiva (Ligar/Desligar, 0 custo, 0s CD): invisibilidade REAL no servidor — nenhum outro jogador ou criatura recebe dados seus (sem nome, barra, minimapa, Battle List ou aggro), imune a visao verdadeira/revelacao e nunca quebra ao atacar. Apenas voce ve seu contorno fantasma."
        nameLoc = "Veu do Inexistente"
        descLoc = "Passiva (Ligar/Desligar, 0 custo, 0s CD): invisibilidade REAL server-side (zero pacotes enviados a outros clientes, zero aggro de monstros/chefes, imune a qualquer revelacao, atacar nao quebra). So voce ve seu contorno branco-dourado."
    },
    @{
        id = "arconte_vontade_soberana"; num = 13; toggle = $false; kind = "ArchonSovereignWill"
        targeting = "Self"; range = 12; vfx = "vfx_archon_sovereign_will"; anchor = "CenterpieceWorld"; blend = "Additive"; scale = 4.2
        arch = "SlashArc"; c1 = "#C084FC"; c2 = "#7E22CE"; c3 = "#EF4444"; out = "#1B072E"; sfx = "PuppetWhisper"; seed = 95013
        op = "MovementControl"; elem = "Umbral"; pot = 3.0; dur = 15000
        namePub = "Vontade Soberana"
        descPub = "Ativa instantanea (0 custo, 0s CD, empilhavel): toma o controle mental de todas as criaturas e jogadores na tela (inclusive chefes), designando outro alvo para cada um atacar sem parar ate um dos dois morrer. Players controlados tem mira/perseguicao travadas e comandos bloqueados."
        nameLoc = "Vontade Soberana"
        descLoc = "Ativa instantanea (0 custo, 0s CD, empilhavel): controla a mente de todas criaturas, chefes e players na tela como marionetes com fios roxos, forcando ataque e perseguicao incessantes ate um dos dois morrer."
    },
    @{
        id = "arconte_sentenca_absoluta"; num = 14; toggle = $false; kind = "ArchonAbsoluteSentence"
        targeting = "TargetLock"; range = 14; vfx = "vfx_archon_absolute_sentence"; anchor = "CenterpieceWorld"; blend = "DualCoreAndGlow"; scale = 3.4
        arch = "ShadowTendrils"; c1 = "#DC2626"; c2 = "#111827"; c3 = "#FACC15"; out = "#190505"; sfx = "ChainsSentence"; seed = 95014
        op = "PeriodicDamage"; elem = "Umbral"; pot = 4.0; dur = 60000
        namePub = "Sentenca Absoluta"
        descPub = "Ativa instantanea (60s/alvo, 0 custo, 0s CD): aplica TODOS os debuffs e DoTs do jogo no maximo por 60s incuraveis/indispelaveis (ignora imunidades e chefes). Ao morrer, propaga na hora para os 2 inimigos mais proximos reiniciando 60s em cadeia exponencial. Usar de novo cancela toda a cadeia."
        nameLoc = "Sentenca Absoluta"
        descLoc = "Ativa instantanea (60s/alvo, 0 custo, 0s CD): aplica todos os debuffs e DoTs do jogo no maximo por 60s incuraveis (cadeado dourado). Ao morrer, se espalha para os 2 inimigos mais proximos (1->2->4->8...). Usar de novo cancela toda a cadeia."
    },
    @{
        id = "arconte_horizonte_eventos"; num = 15; toggle = $false; kind = "ArchonEventHorizon"
        targeting = "CrosshairTileMask"; range = 14; vfx = "vfx_archon_black_hole"; anchor = "CenterpieceWorld"; blend = "DualCoreAndGlow"; scale = 4.4
        arch = "GravityVortex"; c1 = "#F97316"; c2 = "#09090B"; c3 = "#C084FC"; out = "#050507"; sfx = "BlackHoleRumble"; seed = 95015
        op = "Displacement"; elem = "Astral"; pot = 5.0; dur = 60000
        namePub = "Horizonte de Eventos"
        descPub = "Ativa instantanea (60s, 0 custo, 0s CD, empilhavel): cria um buraco negro que puxa continuamente todos os inimigos e projeteis da tela sem escapatoria (resistir apenas desacelera) e mata instantaneamente qualquer inimigo ou chefe ao contato, concedendo XP e drops."
        nameLoc = "Horizonte de Eventos"
        descLoc = "Ativa instantanea (60s, 0 custo, 0s CD, empilhavel): cria um buraco negro com disco de acrecao e lente gravitacional que arrasta todos os inimigos e chefes da tela sem escapatoria e mata instantaneamente ao contato."
    },
    @{
        id = "arconte_chama_eterna"; num = 16; toggle = $true; kind = "ArchonEternalFlameToggle"
        targeting = "Self"; range = 12; vfx = "vfx_archon_eternal_flame"; anchor = "AttachedToActor"; blend = "Additive"; scale = 3.8
        arch = "FlameBurst"; c1 = "#F97316"; c2 = "#38BDF8"; c3 = "#FACC15"; out = "#120906"; sfx = "FlameWave"; seed = 95016
        op = "PeriodicDamage"; elem = "Thermal"; pot = 3.0; dur = 60000
        namePub = "Chama Eterna"
        descPub = "Passiva (Ligar/Desligar, 0 custo, 0s CD): aura de calor que incendeia todo inimigo que entrar nela. O fogo jamais se apaga (nem ao desligar ou fugir) e cresce +15% por segundo exponencialmente sem teto (Laranja -> Vermelho -> Azul -> Branco -> Negro-Dourado), ignorando defesas e escudos ate matar."
        nameLoc = "Chama Eterna"
        descLoc = "Passiva (Ligar/Desligar, 0 custo, 0s CD): aura de calor que acende fogo inextinguivel em todo inimigo. Dano cresce +15%/s exponencialmente sem limite em 5 estagios (Laranja, Vermelho, Azul, Branco, Negro-Dourado) ate o alvo virar cinzas."
    },
    @{
        id = "arconte_bencao_panteoes"; num = 17; toggle = $false; kind = "ArchonAllPantheonsBlessing"
        targeting = "Self"; range = 0; vfx = "vfx_archon_pantheon_blessing"; anchor = "SkyToGround"; blend = "Additive"; scale = 4.2
        arch = "LightningChain"; c1 = "#FEF08A"; c2 = "#38BDF8"; c3 = "#4ADE80"; out = "#1A1E36"; sfx = "CelestialChoir"; seed = 95017
        op = "ShieldBarrier"; elem = "Radiant"; pot = 4.5; dur = 300000
        namePub = "Bencao de Todos os Panteoes"
        descPub = "Ativa instantanea (5 minutos, 0 custo, 0s CD, renova ao reusar): aplica TODOS os buffs do jogo no maximo ao mesmo tempo em voce e em todas as suas invocacoes (inclusive as futuras durante os 5 min), sem efeitos colaterais e indispelaveis."
        nameLoc = "Bencao de Todos os Panteoes"
        descLoc = "Ativa instantanea (5:00, 0 custo, 0s CD, renova ao reusar): centenas de colunas de luz aplicam todos os buffs do jogo no teto maximo em voce e em todas as suas invocacoes atuais e futuras, indispelaveis e sem efeitos colaterais."
    },
    @{
        id = "arconte_tempo_zero"; num = 18; toggle = $false; kind = "ArchonTimeZero"
        targeting = "Self"; range = 14; vfx = "vfx_archon_time_zero"; anchor = "CenterpieceWorld"; blend = "Additive"; scale = 5.0
        arch = "ExpandingWave"; c1 = "#93C5FD"; c2 = "#1E293B"; c3 = "#F8FAFC"; out = "#0B1120"; sfx = "TimeStopTick"; seed = 95018
        op = "MovementControl"; elem = "Cryo"; pot = 4.0; dur = 15000
        namePub = "Tempo Zero"
        descPub = "Ativa instantanea (15s, 0 custo, 0s CD, renova ao reusar): para o tempo completamente para todo o mundo (inimigos, players, chefes, projeteis e timers congelados; ninguem e imune). Apenas voce e suas invocacoes/skills agem; todo dano acumula e explode junto quando o tempo volta."
        nameLoc = "Tempo Zero"
        descLoc = "Ativa instantanea (15s, 0 custo, 0s CD, renova ao reusar): congela o tempo do mundo inteiro (tela cinza-azul e relogio gigante). Apenas voce e seus efeitos agem; todo dano causado acumula e detona de uma vez ao retomar o tempo."
    },
    @{
        id = "arconte_reversao"; num = 19; toggle = $false; kind = "ArchonTimeReversal"
        targeting = "Self"; range = 14; vfx = "vfx_archon_time_reversal"; anchor = "CenterpieceWorld"; blend = "Additive"; scale = 4.6
        arch = "RunicSeal"; c1 = "#F59E0B"; c2 = "#78350F"; c3 = "#FEF3C7"; out = "#1F1206"; sfx = "TimeRewind"; seed = 95019
        op = "DirectHeal"; elem = "Astral"; pot = 4.0; dur = 1000
        namePub = "Reversao"
        descPub = "Ativa instantanea (0 custo, 0s CD): volta o mundo 10s no tempo seletivamente a seu favor — desfaz curas, escudos, buffs, invocacoes, fugas e posicoes dos inimigos, revive aliados mortos nos ultimos 10s e preserva todos os seus ganhos. Segure Shift ao ativar para voltar sua propria posicao tambem."
        nameLoc = "Reversao"
        descLoc = "Ativa instantanea (0 custo, 0s CD): rebobina seletivamente 10s no tempo — desfaz curas, buffs, escudos, invocacoes e movimentos inimigos, revive aliados mortos e mantem seus ganhos. Use Shift+tecla para voltar sua posicao tambem."
    },
    @{
        id = "arconte_juizo_final_big_bang"; num = 20; toggle = $false; kind = "ArchonFinalJudgmentBigBang"
        targeting = "Self"; range = 18; vfx = "vfx_archon_big_bang"; anchor = "FullDomainOverlay"; blend = "Additive"; scale = 6.5
        arch = "EnergyBeam"; c1 = "#FFFFFF"; c2 = "#A855F7"; c3 = "#FACC15"; out = "#090414"; sfx = "BigBangBoom"; seed = 95020
        op = "DirectDamage"; elem = "Radiant"; pot = 10.0; dur = 2000
        namePub = "Juizo Final: Big Bang"
        descPub = "Ativa instantanea (0 custo, 0s CD): colapsa toda a luz e explode o mapa inteiro — todo inimigo vivo no mapa (monstros, elites, chefes, invocacoes e hostis PvP) morre instantaneamente ignorando vida, escudos, imortalidade e fases, entregando XP, drops e abates ao Arconte."
        nameLoc = "Juizo Final: Big Bang"
        descLoc = "Ativa instantanea (0 custo, 0s CD): silencio total, colapso num ponto branco e explosao cosmica no mapa inteiro — mata instantaneamente todos os inimigos e chefes do mapa ignorando qualquer protecao, entregando XP, drops e abates."
    }
)

$skillsList = @()
foreach ($s in $skillSpecs) {
    $step = [ordered]@{
        kind = $s.kind
        delayMs = 0
        durationMs = $s.dur
        intervalMs = 500
        radiusSqm = [Math]::Max(1, $s.range)
        distanceSqm = [Math]::Max(4, $s.range)
        hitCount = 1
        potencyMultiplier = $s.pot
        element = $s.elem
        scalingStat = "Focus"
        vfxAssetId = $s.vfx
        anchorMode = $s.anchor
        blendMode = $s.blend
        worldScaleTiles = $s.scale
        bypassesShields = $true
    }
    $chor = [ordered]@{
        canMoveWhileChanneling = $true
        interruptibleByHardCc = $false
        steps = @($step)
    }
    if ($s.toggle) {
        $chor.sustainedToggle = [ordered]@{
            resourceDrainPerSecond = 0.0
            hpDrainPerSecond = 0.0
            toggleOffCooldownMs = 0
            auraWorldScaleTiles = $s.scale
        }
        $chor.persistentAura = [ordered]@{
            auraAssetId = $s.vfx
            durationMs = 60000
            grantsAfterimageTrail = ($s.num -eq 1 -or $s.num -eq 3)
            grantsInfinityBarrier = ($s.num -eq 9)
            grantsZoneState = ($s.num -eq 1)
            speedMultiplier = 1.0
            outputDamageMultiplier = 1.0
        }
    }
    if ($s.num -eq 6) {
        $chor.domainBehavior = [ordered]@{
            domainThemeId = "ArchonAbsolutePantheon"
            centerpieceAssetId = "vfx_archon_pantheon_mandala"
            backdropAssetId = "vfx_archon_pantheon_domain"
            primaryColorHex = "#FDE047"
            radiusSqm = 12
            durationMs = 60000
            tickIntervalMs = 500
            paralyzesNonImmuneEnemies = $false
            rainOfSlashesPerTick = $false
            tickPotencyMultiplier = 2.0
            tickElement = "Astral"
        }
    }

    $maskId = if ($s.targeting -eq "CrosshairTileMask") { "adjacent_ring_3x3" } else { $null }

    $skillObj = [ordered]@{
        id = $s.id
        nameKey = "skill.$($s.id).name"
        descriptionKey = "skill.$($s.id).desc"
        powerSourceId = "astral_lexicon"
        grade = "Anomaly"
        targeting = $s.targeting
        exhaustGroupId = "support"
        tileMaskId = $maskId
        rangeSqm = $s.range
        requiresLineOfSight = $false
        cooldownMs = 0
        castTimeMs = 0
        resourceCost = 0
        hpPercentCost = 0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{
                op = $s.op
                scalingStat = "Focus"
                potencyMultiplier = $s.pot
                element = $s.elem
                durationMs = $s.dur
                tickIntervalMs = 500
                radiusSqm = [Math]::Max(1, $s.range)
                displacementSqm = 3
                sureHitInsideDomain = $true
            }
        )
        visual = [ordered]@{
            archetype = $s.arch
            primaryColorHex = $s.c1
            secondaryColorHex = $s.c2
            accentColorHex = $s.c3
            seed = $s.seed
            frameCount = 4
            scale = 1.0
            outlineColorHex = $s.out
            frameDurationMs = 70
            sound = [ordered]@{
                primarySfx = $s.sfx
                pitchSemitones = 0
                seed = $s.seed
            }
            vfxAssetId = $s.vfx
            anchorMode = $s.anchor
            blendMode = $s.blend
            worldScaleTiles = $s.scale
        }
        scope = "Tree"
        choreography = $chor
        isUnrestrictedZeroCooldown = $true
    }
    $skillsList += $skillObj
}

Save-Utf8NoBom $skillsPath ($skillsList | ConvertTo-Json -Depth 12)
Write-Host "[Archon] Gerado $skillsPath ($($skillsList.Count) skills)"

# ==============================================================================
# 2. AS 25 CRIATURAS COLOSSAIS (SKILL 4 — PORTOES DA CRIACAO)
# ==============================================================================
$creatureSpecs = @(
    @{ idx=1;  id="archon_leviata_abissal";       name="Leviata Abissal";                  app="Serpente marinha colossal de escamas negras e olhos azuis abissais";       ab="Invoca tsunamis e prende inimigos em redemoinhos";            kind="AbyssalTsunamiWhirlpool";    c1="#0EA5E9"; c2="#0F172A"; elem="Cryo";      rad=5 }
    @{ idx=2;  id="archon_dragao_solar";          name="Dragao Solar Primordial";          app="Dragao dourado de asas de fogo branco, corpo como um sol vivo";            ab="Sopro solar que derrete tudo em linha reta";                  kind="SolarLineBreath";            c1="#FACC15"; c2="#FFFBEB"; elem="Radiant";   rad=6 }
    @{ idx=3;  id="archon_tita_obsidiana";        name="Tita de Obsidiana";                app="Gigante de rocha vulcanica negra com lava nas rachaduras";                 ab="Socos que criam terremotos e colunas de magma";               kind="ObsidianMagmaQuake";         c1="#EA580C"; c2="#1C1917"; elem="Thermal";   rad=4 }
    @{ idx=4;  id="archon_fenix_do_fim";          name="Fenix do Fim";                     app="Ave gigantesca de chamas azul-violeta";                                    ab="Renasce explodindo em fogo e cura aliados";                   kind="PhoenixRebirthHealNova";     c1="#8B5CF6"; c2="#38BDF8"; elem="Thermal";   rad=5 }
    @{ idx=5;  id="archon_quimera_vazio";         name="Quimera do Vazio";                 app="Leao, serpente e cabra feitos de escuridao estrelada";                     ab="Tres sopros simultaneos: vazio, veneno e trevas";             kind="VoidTripleBreath";           c1="#6366F1"; c2="#1E1B4B"; elem="Umbral";    rad=5 }
    @{ idx=6;  id="archon_colosso_celestial";     name="Colosso Celestial";                app="Anjo-armadura gigantesco com seis pares de asas de luz";                   ab="Chuva de lancas de luz divina";                               kind="CelestialSpearRain";         c1="#FEF08A"; c2="#E0F2FE"; elem="Radiant";   rad=6 }
    @{ idx=7;  id="archon_behemoth_sismico";      name="Behemoth Sismico";                 app="Besta quadrupede do tamanho de uma montanha, com chifres de cristal";      ab="Investidas que racham o mapa inteiro";                        kind="SeismicMapCharge";           c1="#D97706"; c2="#38BDF8"; elem="Physical";  rad=5 }
    @{ idx=8;  id="archon_hidra_elemental";       name="Hidra Elemental";                  app="Hidra de nove cabecas, cada uma de um elemento";                           ab="Nove sopros elementais; cabecas regeneram em dobro";          kind="HydraNineElementBreath";     c1="#10B981"; c2="#EF4444"; elem="Astral";    rad=5 }
    @{ idx=9;  id="archon_fenrir_estrelas";       name="Fenrir Devorador de Estrelas";     app="Lobo cosmico negro com galaxias na pelagem";                               ab="Devora inimigos inteiros e acelera a cada devorada";          kind="FenrirStarDevour";           c1="#A855F7"; c2="#09090B"; elem="Umbral";    rad=3 }
    @{ idx=10; id="archon_kraken_dimensional";    name="Kraken Dimensional";               app="Polvo gigante com tentaculos saindo de fendas no espaco";                  ab="Tentaculos surgem de qualquer ponto da tela";                 kind="KrakenRiftTentacles";        c1="#7C3AED"; c2="#22D3EE"; elem="Astral";    rad=7 }
    @{ idx=11; id="archon_golem_runico";          name="Golem Runico Ancestral";           app="Golem de pedra branca coberto de runas douradas brilhantes";               ab="Canhoes runicos e barreiras indestrutiveis";                  kind="RunicCannonAndBarrier";      c1="#FDE047"; c2="#E2E8F0"; elem="Radiant";   rad=5 }
    @{ idx=12; id="archon_serafim_carmesim";      name="Serafim Carmesim";                 app="Anjo de armadura vermelha com asas de laminas";                            ab="Cortes que atravessam defesas e dimensoes";                   kind="CrimsonDimensionalSlash";    c1="#DC2626"; c2="#FCA5A5"; elem="Physical";  rad=5 }
    @{ idx=13; id="archon_ceifador_espectral";    name="Ceifador Espectral";               app="Figura encapuzada gigante com foice de almas";                             ab="Ceifa instantanea de inimigos com pouca vida";                kind="SpectralReaperExecute";      c1="#475569"; c2="#A855F7"; elem="Umbral";    rad=4 }
    @{ idx=14; id="archon_raiju_tempestade";      name="Raiju Tempestade";                 app="Fera felina gigantesca feita de relampagos";                               ab="Corre na velocidade de um raio, eletrocutando tudo";          kind="RaijuLightningBlitz";        c1="#38BDF8"; c2="#FEF08A"; elem="Voltaic";   rad=5 }
    @{ idx=15; id="archon_arquidemonio_infernal"; name="Arquidemonio Infernal";            app="Demonio de quatro bracos, chifres e coroa de fogo negro";                  ab="Portais do inferno que queimam continuamente";                kind="InfernalHellPortals";        c1="#B91C1C"; c2="#18181B"; elem="Thermal";   rad=5 }
    @{ idx=16; id="archon_basilisco_petrificante";name="Basilisco Petrificante";           app="Serpente-rei com coroa de espinhos e olhos dourados";                      ab="Olhar que petrifica todos a frente";                          kind="BasiliskPetrifyGaze";        c1="#65A30D"; c2="#FACC15"; elem="Corrosive"; rad=5 }
    @{ idx=17; id="archon_elemental_cosmico";     name="Elemental Cosmico";                app="Nebulosa viva em forma humanoide, cheia de estrelas";                      ab="Cria mini buracos negros e supernovas";                       kind="CosmicBlackHoleSupernova";   c1="#818CF8"; c2="#F472B6"; elem="Astral";    rad=6 }
    @{ idx=18; id="archon_treant_primevo";        name="Treant Primevo";                   app="Arvore-mundo ambulante com raizes gigantes";                               ab="Raizes prendem e drenam a vida de todos no mapa";             kind="PrimevalRootsDrain";         c1="#22C55E"; c2="#713F12"; elem="Corrosive"; rad=7 }
    @{ idx=19; id="archon_rei_escorpiao";         name="Rei Escorpiao das Areias";         app="Escorpiao colossal dourado com ferrao de cristal";                         ab="Tempestades de areia e veneno que derrete armaduras";         kind="SandstormArmorMeltVenom";    c1="#EAB308"; c2="#10B981"; elem="Corrosive"; rad=5 }
    @{ idx=20; id="archon_minotauro_titanico";    name="Minotauro Titanico";               app="Minotauro gigante com machado de duas laminas flamejante";                 ab="Golpes em area que destroem o terreno";                       kind="TitanicAxeTerrainShatter";   c1="#EF4444"; c2="#7C2D12"; elem="Physical";  rad=4 }
    @{ idx=21; id="archon_wyrm_glacial";          name="Wyrm Glacial";                     app="Dragao serpentino de gelo azul-cristalino";                                ab="Congela a tela inteira por instantes";                        kind="GlacialScreenFreeze";        c1="#67E8F9"; c2="#1D4ED8"; elem="Cryo";      rad=8 }
    @{ idx=22; id="archon_gargula_eclipse";       name="Gargula do Eclipse";               app="Gargula colossal de pedra negra com olhos de eclipse";                     ab="Escurece a area e ataca de dentro das sombras";               kind="EclipseShadowStrike";        c1="#334155"; c2="#F97316"; elem="Umbral";    rad=5 }
    @{ idx=23; id="archon_enxame_primordial";     name="Enxame Primordial";                app="Nuvem de milhoes de insetos de luz dourada";                               ab="Consome inimigos por dentro; impossivel de acertar";          kind="PrimordialSwarmConsume";     c1="#FDE047"; c2="#CA8A04"; elem="Radiant";   rad=5 }
    @{ idx=24; id="archon_cavaleiro_sem_fim";     name="Cavaleiro Sem Fim";                app="Cavaleiro esqueletico gigante montado em cavalo de chamas";                ab="Cavalgadas que atravessam a tela deixando rastro de fogo";    kind="EndlessFlameCavalry";        c1="#F97316"; c2="#DC2626"; elem="Thermal";   rad=6 }
    @{ idx=25; id="archon_aspidochelone";         name="Aspidochelone (Tartaruga-Continente)"; app="Tartaruga colossal com uma ilha e montanhas no casco";                 ab="Escudo absoluto para aliados e esmagamento em area";          kind="ContinentTurtleShieldCrush"; c1="#14B8A6"; c2="#84CC16"; elem="Physical";  rad=6 }
)

$creaturesOut = @()
foreach ($c in $creatureSpecs) {
    $creaturesOut += [ordered]@{
        index = $c.idx
        id = $c.id
        nameKey = "creature.$($c.id).name"
        appearanceKey = "creature.$($c.id).app"
        abilityKey = "creature.$($c.id).ability"
        abilityKind = $c.kind
        outfitId = 9200 + $c.idx
        primaryColorHex = $c.c1
        secondaryColorHex = $c.c2
        vfxAssetId = "vfx_archon_creation_portal"
        attackElement = $c.elem
        abilityRadiusSqm = $c.rad
        abilityCooldownMs = 2200
    }
}
Save-Utf8NoBom $creaturesPath ($creaturesOut | ConvertTo-Json -Depth 6)
Write-Host "[Archon] Gerado $creaturesPath ($($creaturesOut.Count) criaturas)"

# ==============================================================================
# 3. ARVORE PURA DE 20 NOS (APENAS AS 20 SKILLS, ZERO MELHORIAS, ZERO PONTES)
# ==============================================================================
# Estrutura planar em 2 bracos equilibrados partindo da Skill 1 (raiz):
# Raiz: sk1 -> Braco A (Passivas/Fundacao): sk2 -> sk3 -> sk9 -> sk10 -> sk12 -> sk16 -> sk17 -> sk18 -> sk19
#           -> Braco B (Ativas/Dominacao):  sk4 -> sk5 -> sk6 -> sk7 -> sk8 -> sk11 -> sk13 -> sk14 -> sk15 -> sk20
$parentMap = @{
    1  = @()
    2  = @("var_arconte_origem_v1_sk_1")
    3  = @("var_arconte_origem_v1_sk_2")
    9  = @("var_arconte_origem_v1_sk_3")
    10 = @("var_arconte_origem_v1_sk_9")
    12 = @("var_arconte_origem_v1_sk_10")
    16 = @("var_arconte_origem_v1_sk_12")
    17 = @("var_arconte_origem_v1_sk_16")
    18 = @("var_arconte_origem_v1_sk_17")
    19 = @("var_arconte_origem_v1_sk_18")
    4  = @("var_arconte_origem_v1_sk_1")
    5  = @("var_arconte_origem_v1_sk_4")
    6  = @("var_arconte_origem_v1_sk_5")
    7  = @("var_arconte_origem_v1_sk_6")
    8  = @("var_arconte_origem_v1_sk_7")
    11 = @("var_arconte_origem_v1_sk_8")
    13 = @("var_arconte_origem_v1_sk_11")
    14 = @("var_arconte_origem_v1_sk_13")
    15 = @("var_arconte_origem_v1_sk_14")
    20 = @("var_arconte_origem_v1_sk_15")
}

$tierMap = @{
    1=1; 2=2; 4=2; 3=3; 5=3; 9=4; 6=4; 10=5; 7=5; 12=6; 8=6; 16=7; 11=7; 17=8; 13=8; 18=9; 14=9; 19=10; 15=10; 20=11
}

$nodes = @()
foreach ($s in $skillSpecs) {
    $n = $s.num
    $tier = $tierMap[$n]
    $stage = if ($tier -le 3) { "Early" } elseif ($tier -le 7) { "Mid" } else { "Late" }
    $nodeKind = if ($n -eq 20 -or $n -eq 6) { "Supreme" } elseif ($s.toggle) { "Keystone" } else { "Active" }
    $nodes += [ordered]@{
        nodeId = "var_arconte_origem_v1_sk_$n"
        nameKey = "skill.$($s.id).name"
        descriptionKey = "skill.$($s.id).desc"
        kind = $nodeKind
        stage = $stage
        tier = $tier
        parentNodeIds = $parentMap[$n]
        requiredLevel = 1
        pointCost = 1
        grantedSkillId = $s.id
        targetModifierTag = "skill:$($s.id)|primary_unlock"
        bonusMaxHp = 0
        bonusMaxResource = 0
        bonusAttackPower = 0
        bonusDefense = 0
        damageMultiplierBonus = 0.0
        cooldownReductionMs = 0
        producedMarkers = @("mk_archon_origin")
        consumedMarkers = @()
    }
}

$variantDoc = @(
    [ordered]@{
        variantId = "var_arconte_origem_v1"
        individualityId = "ind_arconte_origem"
        nameKey = "var.var_arconte_origem_v1.name"
        playstyleSummaryKey = "var.var_arconte_origem_v1.summary"
        evolutionArcKey = "var.var_arconte_origem_v1.arc"
        playstyleArchetype = "PrimordialEnergySovereign"
        isApproved = $true
        signatureMarkers = @("mk_archon_origin", "mk_absolute_dominion")
        nodes = $nodes
        bridges = @()
        isPureSkillsOnlyTree = $true
    }
)
Save-Utf8NoBom $variantPath ("[" + ($variantDoc[0] | ConvertTo-Json -Depth 10) + "]")
Write-Host "[Archon] Gerado $variantPath (20 nos puros de skills, 0 melhorias)"

# ==============================================================================
# 4. REGISTRAR INDIVIDUALIDADE EM catalog.json (IDEMPOTENTE)
# ==============================================================================
$catalog = Get-Content $catalogPath -Raw -Encoding UTF8 | ConvertFrom-Json
$catalogList = @($catalog | Where-Object { $_.id -ne "ind_arconte_origem" })
$catalogList += [ordered]@{
    id = "ind_arconte_origem"
    nameKey = "ind.arconte_origem.name"
    fantasySummaryKey = "ind.arconte_origem.desc"
    powerSourceId = "astral_lexicon"
    grade = "Anomaly"
    rollWeight = 0.0001
    priorityTier = 1
    variantIds = @("var_arconte_origem_v1")
    fixedRollChance = 0.0001
}
Save-Utf8NoBom $catalogPath ($catalogList | ConvertTo-Json -Depth 8)
Write-Host "[Archon] Atualizado $catalogPath ($($catalogList.Count) individualidades)"

# ==============================================================================
# 5. ATUALIZAR pt-BR.json (ANTI-IP = 0) E pt-BR.local.json (NOMES FIEIS)
# ==============================================================================
function Load-Dict([string]$path) {
    $d = [ordered]@{}
    if (Test-Path $path) {
        $obj = Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json
        foreach ($p in $obj.PSObject.Properties) {
            $d[$p.Name] = [string]$p.Value
        }
    }
    return $d
}

$ptBr = Load-Dict $ptBrPath
$ptLoc = Load-Dict $ptLocalPath

$ptBr["ind.arconte_origem.name"] = "Arconte da Origem (Soberano Primordial)"
$ptBr["ind.arconte_origem.desc"] = "A classe mais forte do jogo: controla absoluta e irrestritamente toda forma de energia existente. 20 skills ja no poder maximo, sem custo, sem cooldown e sem canalizacao."
$ptBr["var.var_arconte_origem_v1.name"] = "Arconte da Origem — Soberano Primordial"
$ptBr["var.var_arconte_origem_v1.summary"] = "Arvore pura com 20 nos das proprias skills ja no poder maximo (sem nos de melhoria). Controle absoluto sobre todas as formas de energia, tempo, espaco, vida e realidade."
$ptBr["var.var_arconte_origem_v1.arc"] = "Todas as 20 expressoes do Soberano Primordial prontas no apice absoluto."

$ptLoc["ind.arconte_origem.name"] = "Arconte da Origem (Soberano Primordial)"
$ptLoc["ind.arconte_origem.desc"] = "Soberano Primordial de toda forma de energia (energia amaldicoada, chakra, nen, mana, ki, aura, energia espiritual, vital e cosmica). 20 skills no poder maximo, sem custo, sem cooldown e sem canalizacao."
$ptLoc["var.var_arconte_origem_v1.name"] = "Arconte da Origem — Soberano Primordial"
$ptLoc["var.var_arconte_origem_v1.summary"] = "Arvore pura com apenas os 20 nos das skills no poder absoluto (zero melhorias, zero cooldown, zero canalizacao, zero custo)."
$ptLoc["var.var_arconte_origem_v1.arc"] = "Onipotencia energetica absoluta: 20 skills supremas."

foreach ($s in $skillSpecs) {
    $ptBr["skill.$($s.id).name"] = $s.namePub
    $ptBr["skill.$($s.id).desc"] = $s.descPub
    $ptLoc["skill.$($s.id).name"] = $s.nameLoc
    $ptLoc["skill.$($s.id).desc"] = $s.descLoc
}

foreach ($c in $creatureSpecs) {
    $ptBr["creature.$($c.id).name"] = $c.name
    $ptBr["creature.$($c.id).app"] = $c.app
    $ptBr["creature.$($c.id).ability"] = $c.ab
    $ptLoc["creature.$($c.id).name"] = $c.name
    $ptLoc["creature.$($c.id).app"] = $c.app
    $ptLoc["creature.$($c.id).ability"] = $c.ab
}

Save-Utf8NoBom $ptBrPath ($ptBr | ConvertTo-Json -Depth 4)
Save-Utf8NoBom $ptLocalPath ($ptLoc | ConvertTo-Json -Depth 4)
Write-Host "[Archon] Atualizados pt-BR.json ($($ptBr.Count) chaves) e pt-BR.local.json ($($ptLoc.Count) chaves)"
