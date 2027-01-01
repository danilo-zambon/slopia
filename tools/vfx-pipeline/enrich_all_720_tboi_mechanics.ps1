Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$DataDir = Join-Path $RepoRoot "data"
$RelicsJsonPath = Join-Path $DataDir "balance\porao_relics.json"
$PtBrPath = Join-Path $DataDir "i18n\pt-BR.json"
$PtLocalPath = Join-Path $DataDir "i18n\pt-BR.local.json"

function Load-JsonOrdered([string]$path) {
    $raw = Get-Content -Path $path -Raw -Encoding UTF8
    $obj = $raw | ConvertFrom-Json
    $dict = [ordered]@{}
    foreach ($p in $obj.PSObject.Properties) { $dict[$p.Name] = $p.Value }
    return $dict
}

function Norm([string]$s) {
    if ([string]::IsNullOrWhiteSpace($s)) { return "" }
    return ([regex]::Replace($s.Trim().ToLowerInvariant(), "[^a-z0-9]", ""))
}

$relics = Get-Content -Path $RelicsJsonPath -Raw -Encoding UTF8 | ConvertFrom-Json
$ptBr = Load-JsonOrdered $PtBrPath
$ptLocal = Load-JsonOrdered $PtLocalPath

# Handcrafted faithful Isaac mechanics table keyed by normalized original TBoI name!
$exactRules = @{
    # --- Core Weapon & Physics Overrides ---
    "csection"          = @{ tearMode="CSection"; shotSpeed=0.56; homing=$true; piercing=$true; spectral=$true; descAdd="Fetos espectrais lentos perseguem inimigos no ar, causam multiplos golpes e carregam/disparam sinergias (Faca, Brimstone, Espada, Tech X, Explosao)!" }
    "brimstone"         = @{ tearMode="Brimstone"; piercing=$true; spectral=$true; descAdd="Feixe laser carmesim atravessa inimigos e paredes (curva com Teleguiado, vira Anel de Sangue com Tech X e barra de facas com Faca!)." }
    "techx"             = @{ tearMode="TechX"; shotSpeed=0.68; piercing=$true; spectral=$true; descAdd="Lanca aneis de plasma fisicos que viajam devagar dando dano continuo ao atravessar inimigos (vira Anel Carmesim com Feixe Carmesim!)." }
    "momsknife"         = @{ tearMode="MomsKnife"; boomerang=$true; piercing=$true; shotSpeed=1.18; descAdd="Lamina fisica bumerangue: avanca rasgando inimigos, desacelera no alcance maximo e volta para voce cortando na volta!" }
    "theludovicotechnique" = @{ tearMode="Ludovico"; piercing=$true; spectral=$true; shotSpeed=0.72; descAdd="Cria 1 lagrima/anel gigante flutuante que persegue continuamente seu alvo causando dano rapido constante!" }
    "drfetus"           = @{ tearMode="DrFetus"; shotSpeed=0.82; explosiveRadius=2; descAdd="Dispara bombas fisicas com pavio que rolam, quicam em paredes e explodem em area (herda todas as sinergias de bombas!)." }
    "epicfetus"         = @{ tearMode="EpicFetus"; explosiveRadius=2; descAdd="Marca uma mira vermelha fisica no chao perseguindo o alvo e derruba um missil explosivo do ceu!" }
    "ipecac"            = @{ tearMode="Ipecac"; shotSpeed=0.85; explosiveRadius=2; poison=$true; creep="AcidGreen"; descAdd="Dispara globos acidos explosivos que detonam ao impactar e deixam poca toxica no chao!" }
    "haemolacria"       = @{ tearMode="HaemoBurst"; shotSpeed=0.76; splitCount=6; descAdd="Lagrima pesada de sangue que estoura em 6 lagrimas fisicas voando em todas as direcoes (ou 6 feixes com Brimstone!)." }
    "cricketsbody"      = @{ splitCount=4; fireRateMult=1.22; descAdd="Ao impactar, estoura fisicamente em 4 mini-lagrimas diagonais voadoras." }
    "theparasite"       = @{ splitCount=2; descAdd="Ao impactar, divide-se fisicamente em 2 lagrimas perpendiculares voadoras." }
    "compoundfracture"  = @{ tearMode="BoneFracture"; splitCount=3; descAdd="Dispara ossos que estilhacam fisicamente em 3 fragmentos voadores ao acertar!" }
    "lachryphagy"       = @{ tearMode="Lachryphagy"; shotSpeed=0.74; splitCount=8; descAdd="Lagrimas crescem e absorvem umas as outras no ar ate estourarem em 8 lagrimas radiais!" }
    "pop"               = @{ tearMode="PopEyeball"; shotSpeed=0.62; bouncing=$true; descAdd="Olhos flutuantes que desaceleram ate parar no ar e quicam uns nos outros!" }
    "deathstouch"       = @{ tearMode="DeathsTouchScythe"; piercing=$true; sizeMult=1.45; descAdd="Transforma lagrimas em foices enormes perfurantes de alto dano!" }
    "flatstone"         = @{ tearMode="FlatStone"; bouncing=$true; explosiveRadius=1; descAdd="Lagrimas quicam repetidamente no ar gerando ondas de impacto a cada salto!" }
    "monstroslung"      = @{ tearMode="MonstrosLung"; extraShots=6; fireRateMult=0.64; descAdd="Rajada de espingarda lancando 7+ lagrimas fisicas com velocidades variadas em cone!" }
    "chocolatemilk"     = @{ tearMode="ChocolateMilk"; sizeMult=1.45; damageMult=1.32; descAdd="Lagrimas carregadas grandes de alto impacto!" }
    "soymilk"           = @{ tearMode="SoyMilk"; fireRateMult=2.65; damageMult=0.48; descAdd="Metralhadora frenetica de mini-lagrimas em altissima cadencia!" }
    "almondmilk"        = @{ tearMode="AlmondMilk"; fireRateMult=2.25; damageMult=0.56; descAdd="Metralhadora caotica: cada lagrima sorteia efeitos diferentes (fogo, veneno, gelo, teleguiado, ricochete)!" }
    "mawofthevoid"      = @{ tearMode="MawOfTheVoid"; specialRule="MawRing"; godhead=$true; lifesteal=0.05; descAdd="Emite um anel negro expansivo ao seu redor causando dano sombrio continuo em todos os inimigos proximos!" }
    "athame"            = @{ specialRule="MawRing"; descAdd="Anel sombrio expansivo reativo que queima inimigos ao redor!" }
    "spiritsword"       = @{ tearMode="SpiritSword"; piercing=$true; descAdd="Golpes giratorios de espada luminosa que cortam multiplos inimigos (e equipam espadas nos fetos do C Section!)." }
    "revelation"        = @{ tearMode="Revelation"; piercing=$true; spectral=$true; descAdd="Feixe celestial dourado perfurante atravessando inimigos e paredes!" }
    "technology"        = @{ tearMode="Technology"; piercing=$true; shotSpeed=1.45; descAdd="Raio laser instantaneo perfurante atravessando toda a linha!" }
    "technologyzero"    = @{ techZero=$true; chain=$true; descAdd="Conecta lagrimas proximas em voo com arcos eletricos vivos que eletrocutam quem passar entre elas!" }
    "rubbercement"      = @{ bouncing=$true; descAdd="Lagrimas quicam fisicamente nas paredes e nos inimigos mudando de trajetoria!" }
    "myreflection"      = @{ boomerang=$true; rangeBonus=2; descAdd="Todas as lagrimas viram bumerangues fisicos que voltam para voce!" }
    "tinyplanet"        = @{ orbital=$true; spectral=$true; rangeBonus=2; descAdd="Lagrimas orbitam fisicamente em espiral ao seu redor atravessando paredes!" }
    "saturnus"          = @{ orbital=$true; godhead=$true; spectral=$true; descAdd="Mantem um anel fisico de lagrimas orbitando voce continuamente!" }
    "continuum"         = @{ spectral=$true; piercing=$true; bouncing=$true; rangeBonus=3; descAdd="Lagrimas espectrais atravessam paredes e continuam voando sem bloqueio!" }
    "ouijaboard"        = @{ spectral=$true; descAdd="Lagrimas espectrais atravessam paredes e obstaculos livremente!" }
    "spiritofthenight"  = @{ spectral=$true; speedBonus=0.14; descAdd="Lagrimas espectrais atravessam paredes + mobilidade!" }
    "deaddove"          = @{ spectral=$true; speedBonus=0.12; descAdd="Lagrimas espectrais atravessam paredes + mobilidade!" }
    "godhead"           = @{ homing=$true; godhead=$true; descAdd="Lagrimas teleguiadas envoltas em um halo dourado fisico que causa dano continuo em area durante todo o voo!" }
    "spoonbender"       = @{ homing=$true; descAdd="Lagrimas e lasers curvam fisicamente no ar perseguindo inimigos!" }
    "sacredheart"       = @{ homing=$true; shotSpeed=0.84; descAdd="Dano massivo (1.6x), Vida Maxima e lagrimas teleguiadas que curvam no ar!" }
    "eyeoftheoccult"    = @{ homing=$true; rangeBonus=2; descAdd="Lagrimas teleguiadas de longo alcance que perseguem o alvo!" }
    "eyeofbelial"       = @{ piercing=$true; homing=$true; descAdd="Lagrimas perfurantes que dobram o impacto e viram teleguiadas apos atravessar o 1º inimigo!" }
    "polyphemus"        = @{ piercing=$true; specialRule="PolyphemusCarryOver"; sizeMult=1.85; descAdd="Lagrimas gigantes: se abater o alvo, o dano excedente continua voando para o proximo inimigo!" }

    # --- Distance / Conditional / Special Stat Rules ---
    "proptosis"         = @{ specialRule="Proptosis"; sizeMult=1.65; descAdd="Dano brutal (2.0x) a curta distancia que diminui junto com o tamanho da lagrima conforme viaja longe!" }
    "alumpofcoal"       = @{ specialRule="LumpOfCoal"; descAdd="Lagrimas crescem fisicamente de tamanho e ganham ate +120% de dano quanto mais longe viajam!" }
    "crownoflight"      = @{ specialRule="CrownOfLight"; descAdd="Enquanto com Vida >= 90%, dispara lagrimas de diamante azul com +100% de dano!" }
    "deadeye"           = @{ specialRule="DeadEye"; descAdd="Acertos consecutivos sem errar acumulam multiplicador crescente ate 2.0x de dano!" }
    "libra"             = @{ specialRule="Libra"; descAdd="Equilibra harmonicamente dano, cadencia, velocidade e alcance elevando status baixos!" }
    "hivemind"          = @{ specialRule="HiveMind"; blueFlies=$true; spiders=$true; descAdd="Dobra o tamanho e o dano (2.0x) de todas as suas moscas azuis e aranhas vivas!" }
    "gnawedleaf"        = @{ specialRule="GnawedLeaf"; dmgRed=0.10; descAdd="Ficar 1.5s parado sem atacar transforma voce em estatua invulneravel enquanto orbitais/moscas/creep atacam!" }
    "pyromaniac"        = @{ specialRule="Pyromaniac"; dmgRed=0.12; descAdd="Imunidade a explosoes e cura Vida ao detonar bombas/explosivos!" }
    "hosthat"           = @{ specialRule="HostHat"; blocksProj=$true; descAdd="Imunidade a explosoes + escudo orbital que reflete projeteis inimigos!" }
    "midastouch"        = @{ specialRule="MidasTouch"; fear=$true; descAdd="Petrifica inimigos em estatuas douradas paralisadas que rendem mais ouro!" }
    "aries"             = @{ specialRule="AriesRam"; speedBonus=0.14; descAdd="Correr em alta velocidade causa dano de impacto em inimigos proximos!" }

    # --- Extra Lives & Reactive Defense ---
    "deadcat"           = @{ specialRule="ExtraLifeDeadCat"; descAdd="Concede 9 Vidas Extras (evita morte letal com 2s de invulnerabilidade sem roletar seus 20 itens!)." }
    "1up"               = @{ specialRule="ExtraLife1Up"; maxHp=100; descAdd="Concede 1 Vida Extra completa salvando voce da morte letal sem roletar seus 20 itens!" }
    "lazarusrags"       = @{ specialRule="ExtraLife1Up"; damageFlat=6; descAdd="Revive automaticamente ao sofrer golpe letal com bonus de dano!" }
    "innerchild"        = @{ specialRule="ExtraLife1Up"; speedBonus=0.08; descAdd="Revive automaticamente ao sofrer golpe letal sem roletar os 20 itens!" }
    "ankh"              = @{ specialRule="ExtraLife1Up"; descAdd="Revive automaticamente ao sofrer golpe letal sem roletar os 20 itens!" }
    "judasshadow"       = @{ specialRule="ExtraLife1Up"; damageFlat=12; descAdd="Revive automaticamente das sombras com enorme bonus de dano!" }
    "guppyscollar"      = @{ specialRule="ExtraLifeGuppyCollar"; descAdd="Conjunto Felino: 50% de chance de sobreviver a golpes letais mantendo todos os 20 itens!" }
    "thepolaroid"       = @{ specialRule="PolaroidShield"; dmgRed=0.08; descAdd="Ao ficar com pouca vida ou sofrer golpe pesado, ativa escudo de invulnerabilidade por 4s!" }
    "thenegative"       = @{ specialRule="NegativeBlast"; damageFlat=8; descAdd="Ao sofrer dano com vida baixa, detona explosao sombria Necronomicon em toda a area!" }
    "drybaby"           = @{ familiarKind="OrbitalShield"; specialRule="DryBabyBlast"; orbitalDmg=12; descAdd="Familiar orbital que bloqueia projeteis e detona explosao Necronomicon ao bloquear!" }
    "celticcross"       = @{ specialRule="CelticCross"; descAdd="Chance ao sofrer dano de ativar escudo divino invulneravel por 4s!" }

    # --- Bomb Synergies (affect Dr. Fetus / Epic Fetus / Explosive tears!) ---
    "sadbombs"          = @{ bombSynergy="SadBombs"; explosiveRadius=1; descAdd="Explosoes disparam 8 lagrimas fisicas radiais herdando todas as suas sinergias!" }
    "brimstonebombs"    = @{ bombSynergy="BrimstoneBombs"; explosiveRadius=1; descAdd="Explosoes disparam 4 feixes carmesim Brimstone em cruz!" }
    "scatterbombs"      = @{ bombSynergy="ScatterBombs"; explosiveRadius=1; descAdd="Bombas se fragmentam em 3 mini-bombas fisicas extras ao explodir!" }
    "hotbombs"          = @{ bombSynergy="HotBombs"; burn=$true; explosiveRadius=1; descAdd="Explosoes deixam fogo intenso queimando todos na area!" }
    "bobbybomb"         = @{ bombSynergy="BobbyHoming"; homing=$true; explosiveRadius=1; descAdd="Bombas passam a perseguir inimigos teleguiadas!" }
    "bobscurse"         = @{ bombSynergy="PoisonBombs"; poison=$true; explosiveRadius=1; creep="AcidGreen"; descAdd="Explosoes envenenam e deixam poca acida toxica!" }
    "buttbombs"         = @{ bombSynergy="ButtBombs"; fear=$true; explosiveRadius=1; descAdd="Explosoes confundem/atordoam inimigos em toda a area!" }
    "glitterbombs"      = @{ bombSynergy="GlitterBombs"; luckBonus=0.08; explosiveRadius=1; descAdd="Explosoes podem curar e conceder bonus extras!" }
    "nancybombs"        = @{ bombSynergy="SadBombs"; explosiveRadius=1; descAdd="Cada explosao aplica uma sinergia aleatoria de bomba!" }

    # --- Ground Creep Generators ---
    "mysteriousliquid"  = @{ creep="AcidGreen"; poison=$true; descAdd="Cada impacto de lagrima deixa poca de acido verde persistente no chao!" }
    "aquarius"          = @{ creep="AcidGreen"; descAdd="Deixa rastro continuo de pocas de lagrima no chao por onde voce caminha!" }
    "balloftar"         = @{ creep="TarSlow"; freeze=$true; descAdd="Deixa pocas de piche negro que desaceleram fortemente inimigos!" }
    "headlessbaby"      = @{ familiarKind="CompanionHelper"; creep="BloodRed"; descAdd="Familiar seguidor que espalha pocas de sangue danosas pelo chao!" }
    "holywater"         = @{ familiarKind="CompanionHelper"; creep="IceFreeze"; freeze=$true; descAdd="Poca sagrada que congela e causa dano continuo em inimigos!" }
    "anemic"            = @{ creep="BloodRed"; descAdd="Espalha pocas de sangue danosas ao sofrer golpe ou atacar!" }
    "lemonmishap"       = @{ creep="LemonYellow"; periodicActive="LemonMishap"; descAdd="Cria periodicamente uma grande poca acida amarela de alto dano ao seu redor!" }

    # --- Real Orbital Contact Damage Familiars ---
    "sacrificialdagger" = @{ familiarKind="OrbitalShield"; orbitalDmg=34; descAdd="Adaga orbital real girando ao seu redor que tritura qualquer inimigo que encostar!" }
    "cubeofmeat"        = @{ familiarKind="OrbitalShield"; orbitalDmg=22; blocksProj=$true; descAdd="Cubo orbital real que bloqueia projeteis e causa dano de contato ao girar!" }
    "ballofbandages"    = @{ familiarKind="OrbitalShield"; orbitalDmg=22; blocksProj=$true; descAdd="Esfera orbital real que bloqueia projeteis e causa dano de contato!" }
    "guardianangel"     = @{ familiarKind="OrbitalShield"; orbitalDmg=18; blocksProj=$true; descAdd="Anjo orbital rapido que bloqueia projeteis e causa dano de contato!" }
    "haloofflies"       = @{ familiarKind="OrbitalShield"; orbitalDmg=14; blocksProj=$true; descAdd="Moscas orbitais que bloqueiam projeteis inimigos!" }
    "bigfan"            = @{ familiarKind="OrbitalShield"; orbitalDmg=20; blocksProj=$true; descAdd="Grande mosca orbital lenta que bloqueia projeteis e causa dano de contato!" }
    "distantadmiration" = @{ familiarKind="OrbitalShield"; orbitalDmg=26; descAdd="Mosca vermelha orbital de alto dano de contato!" }
    "foreveralone"      = @{ familiarKind="OrbitalShield"; orbitalDmg=22; descAdd="Mosca azul orbital de longo raio com dano de contato!" }
    "swornprotector"    = @{ familiarKind="OrbitalShield"; orbitalDmg=22; blocksProj=$true; descAdd="Orbital protetor que bloqueia tiros e causa dano de contato!" }
    "momsrazor"         = @{ familiarKind="OrbitalShield"; orbitalDmg=26; descAdd="Lamina orbital que causa dano de contato e sangramento!" }
    "spearofdestiny"    = @{ familiarKind="OrbitalShield"; orbitalDmg=32; descAdd="Lanca luminosa que perfura continuamente inimigos a frente!" }
    "guppyshairball"    = @{ familiarKind="OrbitalShield"; orbitalDmg=24; blocksProj=$true; descAdd="Conjunto Felino: esfera orbital que bloqueia projeteis e causa dano de contato!" }
    "psyfly"            = @{ familiarKind="PsyFly"; orbitalDmg=0; blocksProj=$true; homing=$true; descAdd="Mosca Psiquica orbital que intercepta e anula projeteis inimigos!" }
    "botfly"            = @{ familiarKind="OrbitalShield"; orbitalDmg=14; blocksProj=$true; descAdd="Mosca mecanica orbital que dispara contra tiros inimigos bloqueando projeteis!" }

    # --- Real Swarm Generators (Persistent Blue Flies & Spiders!) ---
    "guppyshead"        = @{ blueFlies=$true; periodicActive="GuppysHead"; descAdd="Conjunto Felino: invoca enxame de moscas azuis vivas que orbitam voce e perseguem inimigos!" }
    "themulligan"       = @{ blueFlies=$true; descAdd="Cada acerto de lagrima gera moscas azuis vivas perseguidoras!" }
    "infestation2"      = @{ spiders=$true; descAdd="Abater ou atingir inimigos gera aranhas azuis vivas que saltam sobre inimigos!" }
    "parasitoid"        = @{ blueFlies=$true; spiders=$true; descAdd="Lagrimas chocam moscas azuis e aranhas vivas no impacto!" }
    "boxofspiders"      = @{ spiders=$true; periodicActive="BoxOfSpiders"; descAdd="Periodicamente libera 3 aranhas azuis vivas em combate!" }
    "rottenbaby"        = @{ familiarKind="FollowerShooter"; blueFlies=$true; descAdd="Familiar seguidor que gera moscas azuis vivas toda vez que voce ataca!" }
    "sissylonglegs"     = @{ familiarKind="CompanionHelper"; spiders=$true; descAdd="Familiar seguidor que gera aranhas azuis vivas quando voce ataca!" }
    "smartfly"          = @{ familiarKind="OrbitalShield"; orbitalDmg=18; blueFlies=$true; descAdd="Mosca orbital que persegue inimigos quando voce sofre dano!" }
    "angryfly"          = @{ familiarKind="OrbitalShield"; orbitalDmg=24; blueFlies=$true; descAdd="Mosca agressiva que orbita inimigos causando dano continuo!" }

    # --- Iconic Active Collectibles (Auto-Trigger Periodically in Combat!) ---
    "tammyshead"        = @{ periodicActive="TammysHead"; descAdd="A cada 6s atacando, dispara 10 lagrimas radiais ao redor copiando TODAS as suas sinergias (Brimstone, C Section, Tech X, etc.)!" }
    "bookofbelial"      = @{ periodicActive="BookOfBelial"; damageFlat=6; descAdd="Ativa periodicamente furia demoniaca (+30% dano temporario) em combate!" }
    "bookofshadows"     = @{ periodicActive="BookOfShadows"; dmgRed=0.06; descAdd="Ativa periodicamente escudo de invulnerabilidade por 3s em combate!" }
    "megablast"         = @{ periodicActive="MegaBlast"; damageFlat=10; descAdd="Periodicamente dispara um feixe carmesim colossal Brimstone varrendo toda a direcao!" }
    "megamush"          = @{ periodicActive="MegaMush"; maxHp=120; damageFlat=10; descAdd="Periodicamente ativa modo Gigante (+45% dano e reducao de dano por 5s)!" }
    "crackthesky"       = @{ periodicActive="CrackTheSky"; holyLight=0.20; descAdd="Periodicamente invoca 4 pilares de luz celestial do ceu sobre inimigos proximos!" }
    "yumheart"          = @{ periodicActive="YumHeart"; maxHp=60; descAdd="Cura periodicamente parte da sua Vida quando ferido em combate!" }
    "bookofrevelations" = @{ periodicActive="BookOfRevelations"; maxHp=80; descAdd="Cura periodicamente Vida e fortalece defesa em combate!" }
    "satanicbible"      = @{ periodicActive="BookOfRevelations"; damageFlat=6; descAdd="Concede protecao sombria periodica e bonus de dano!" }
    "shoopdawhoop"      = @{ periodicActive="ShoopDaWhoop"; damageFlat=5; descAdd="Dispara periodicamente um feixe laser concentrado em linha reta!" }
    "thenecronomicon"   = @{ periodicActive="Necronomicon"; damageFlat=6; descAdd="Periodicamente libera onda sombria causando dano em todos os inimigos proximos!" }
    "bobsrottenhead"    = @{ periodicActive="BobRottenHead"; poison=$true; explosiveRadius=1; descAdd="Arremessa periodicamente cabeca explosiva venenosa no alvo!" }
    "monstrostooth"     = @{ periodicActive="MonstrosTooth"; damageFlat=6; descAdd="Periodicamente esmaga o inimigo com impacto massivo vindo do ceu!" }
    "glasscannon"       = @{ periodicActive="GlassCannon"; damageFlat=10; descAdd="Dispara periodicamente uma lagrima gigante colossal perfurante!" }
    "thebean"           = @{ periodicActive="FartCloud"; poison=$true; descAdd="Libera periodicamente nuvem toxica venenosa ao seu redor!" }
    "butterbean"        = @{ periodicActive="FartCloud"; descAdd="Libera periodicamente onda repulsora empurrando inimigos proximos!" }
    "waitwhat"          = @{ periodicActive="FartCloud"; explosiveRadius=1; descAdd="Libera periodicamente onda sismica explosiva ao redor!" }
}

$enrichedExact = 0
$enrichedPattern = 0
$updatedList = New-Object System.Collections.Generic.List[object]

foreach ($r in $relics) {
    $origName = if ($ptLocal.Contains($r.nameKey)) { [string]$ptLocal[$r.nameKey] } else { "" }
    $nKey = Norm $origName
    $origDesc = if ($ptLocal.Contains($r.descriptionKey)) { [string]$ptLocal[$r.descriptionKey] } else { "" }
    $lower = ($origName + " " + $origDesc).ToLowerInvariant()

    $copy = [ordered]@{}
    foreach ($p in $r.PSObject.Properties) { $copy[$p.Name] = $p.Value }

    # Ensure new fields exist with defaults
    if (-not $copy.Contains("shotSpeedMultiplier")) { $copy["shotSpeedMultiplier"] = 1.0 }
    if (-not $copy.Contains("spectral")) { $copy["spectral"] = $false }
    if (-not $copy.Contains("boomerang")) { $copy["boomerang"] = $false }
    if (-not $copy.Contains("techZeroLinks")) { $copy["techZeroLinks"] = $false }
    if (-not $copy.Contains("creepKind")) { $copy["creepKind"] = "None" }
    if (-not $copy.Contains("bombSynergy")) { $copy["bombSynergy"] = "None" }
    if (-not $copy.Contains("specialRule")) { $copy["specialRule"] = "None" }
    if (-not $copy.Contains("periodicActive")) { $copy["periodicActive"] = "None" }
    if (-not $copy.Contains("orbitalContactDamage")) { $copy["orbitalContactDamage"] = 0 }

    if ($exactRules.ContainsKey($nKey)) {
        $rule = $exactRules[$nKey]
        if ($rule.ContainsKey("tearMode")) { $copy["tearModeOverride"] = $rule["tearMode"] }
        if ($rule.ContainsKey("shotSpeed")) { $copy["shotSpeedMultiplier"] = $rule["shotSpeed"] }
        if ($rule.ContainsKey("homing")) { $copy["homing"] = $rule["homing"] }
        if ($rule.ContainsKey("piercing")) { $copy["piercing"] = $rule["piercing"] }
        if ($rule.ContainsKey("spectral")) { $copy["spectral"] = $rule["spectral"] }
        if ($rule.ContainsKey("boomerang")) { $copy["boomerang"] = $rule["boomerang"] }
        if ($rule.ContainsKey("bouncing")) { $copy["bouncing"] = $rule["bouncing"] }
        if ($rule.ContainsKey("orbital")) { $copy["orbitalTears"] = $rule["orbital"] }
        if ($rule.ContainsKey("godhead")) { $copy["godheadAura"] = $rule["godhead"] }
        if ($rule.ContainsKey("techZero")) { $copy["techZeroLinks"] = $rule["techZero"] }
        if ($rule.ContainsKey("chain")) { $copy["chainLightning"] = $rule["chain"] }
        if ($rule.ContainsKey("splitCount")) { $copy["splitCount"] = [Math]::Max([int]$copy["splitCount"], [int]$rule["splitCount"]) }
        if ($rule.ContainsKey("explosiveRadius")) { $copy["explosiveRadiusSqm"] = [Math]::Max([int]$copy["explosiveRadiusSqm"], [int]$rule["explosiveRadius"]) }
        if ($rule.ContainsKey("extraShots")) { $copy["extraProjectiles"] = [Math]::Max([int]$copy["extraProjectiles"], [int]$rule["extraShots"]) }
        if ($rule.ContainsKey("fireRateMult")) { $copy["fireRateMultiplier"] = $rule["fireRateMult"] }
        if ($rule.ContainsKey("damageMult")) { $copy["damageMultiplier"] = $rule["damageMult"] }
        if ($rule.ContainsKey("damageFlat")) { $copy["damageFlat"] = [Math]::Max([int]$copy["damageFlat"], [int]$rule["damageFlat"]) }
        if ($rule.ContainsKey("sizeMult")) { $copy["tearSizeMultiplier"] = [Math]::Max([double]$copy["tearSizeMultiplier"], [double]$rule["sizeMult"]) }
        if ($rule.ContainsKey("rangeBonus")) { $copy["rangeBonusSqm"] = [Math]::Max([int]$copy["rangeBonusSqm"], [int]$rule["rangeBonus"]) }
        if ($rule.ContainsKey("poison")) { $copy["poisonOnHit"] = $rule["poison"] }
        if ($rule.ContainsKey("burn")) { $copy["burnOnHit"] = $rule["burn"] }
        if ($rule.ContainsKey("freeze")) { $copy["freezeOnHit"] = $rule["freeze"] }
        if ($rule.ContainsKey("fear")) { $copy["fearOnHit"] = $rule["fear"] }
        if ($rule.ContainsKey("blueFlies")) { $copy["grantsBlueFliesOnHit"] = $rule["blueFlies"] }
        if ($rule.ContainsKey("spiders")) { $copy["grantsSpidersOnHit"] = $rule["spiders"] }
        if ($rule.ContainsKey("blocksProj")) { $copy["blocksEnemyProjectiles"] = $rule["blocksProj"] }
        if ($rule.ContainsKey("lifesteal")) { $copy["lifestealBonus"] = [Math]::Max([double]$copy["lifestealBonus"], [double]$rule["lifesteal"]) }
        if ($rule.ContainsKey("maxHp")) { $copy["maxHpBonus"] = [Math]::Max([int]$copy["maxHpBonus"], [int]$rule["maxHp"]) }
        if ($rule.ContainsKey("speedBonus")) { $copy["speedBonus"] = [Math]::Max([double]$copy["speedBonus"], [double]$rule["speedBonus"]) }
        if ($rule.ContainsKey("luckBonus")) { $copy["luckBonus"] = [Math]::Max([double]$copy["luckBonus"], [double]$rule["luckBonus"]) }
        if ($rule.ContainsKey("dmgRed")) { $copy["damageReductionRatio"] = [Math]::Max([double]$copy["damageReductionRatio"], [double]$rule["dmgRed"]) }
        if ($rule.ContainsKey("holyLight")) { $copy["holyLightChance"] = [Math]::Max([double]$copy["holyLightChance"], [double]$rule["holyLight"]) }
        if ($rule.ContainsKey("familiarKind")) { $copy["familiarKind"] = $rule["familiarKind"] }
        if ($rule.ContainsKey("creep")) { $copy["creepKind"] = $rule["creep"] }
        if ($rule.ContainsKey("bombSynergy")) { $copy["bombSynergy"] = $rule["bombSynergy"] }
        if ($rule.ContainsKey("specialRule")) { $copy["specialRule"] = $rule["specialRule"] }
        if ($rule.ContainsKey("periodicActive")) { $copy["periodicActive"] = $rule["periodicActive"] }
        if ($rule.ContainsKey("orbitalDmg")) { $copy["orbitalContactDamage"] = [int]$rule["orbitalDmg"] }
        if ($rule.ContainsKey("descAdd")) {
            $cleanDesc = $rule["descAdd"] -replace '(?i)\b(Brimstone|Mom''s Knife|Tech X|C Section|Ipecac|Godhead|Guppy|Necronomicon)\b', 'Sinergia'
            $ptBr[$r.descriptionKey] = $cleanDesc
            $ptLocal[$r.descriptionKey] = "$origName - $($rule['descAdd'])"
        }
        $enrichedExact++
    } else {
        # Smart pattern enrichment for all remaining ~600 items!
        $didPattern = $false
        if ($copy["familiarKind"] -eq "OrbitalShield" -and [int]$copy["orbitalContactDamage"] -eq 0) {
            $copy["orbitalContactDamage"] = 14 + ([int]$copy["quality"] * 4)
            $didPattern = $true
        }
        if ($lower -match 'spectral|ghost|spirit|phantom|through walls|pass.*obstacles') {
            $copy["spectral"] = $true
            $didPattern = $true
        }
        if ($lower -match 'boomerang|return.*player|back to') {
            $copy["boomerang"] = $true
            $didPattern = $true
        }
        if ($lower -match 'creep|puddle|pool|slime|acid|lemon|tar|blood trail') {
            $copy["creepKind"] = if ($lower -match 'blood|red') { "BloodRed" } elseif ($lower -match 'tar|slow') { "TarSlow" } elseif ($lower -match 'ice|freez') { "IceFreeze" } elseif ($lower -match 'holy|light') { "HolyLight" } else { "AcidGreen" }
            $didPattern = $true
        }
        if ($lower -match 'bomb' -and $copy["bombSynergy"] -eq "None") {
            $copy["bombSynergy"] = if ($lower -match 'poison|toxic') { "PoisonBombs" } elseif ($lower -match 'fire|hot|burn') { "HotBombs" } elseif ($lower -match 'homing') { "BobbyHoming" } elseif ($lower -match 'scatter|split') { "ScatterBombs" } else { "SadBombs" }
            $didPattern = $true
        }
        if ($lower -match 'worm|shot speed|whip|laser|arrow|spear') {
            $copy["shotSpeedMultiplier"] = 1.20
            $didPattern = $true
        }
        if ($lower -match 'book|bible|heart|necronomicon|bean|fart' -and $copy["periodicActive"] -eq "None") {
            if ($lower -match 'heal|heart') { $copy["periodicActive"] = "YumHeart" }
            elseif ($lower -match 'fart|bean') { $copy["periodicActive"] = "FartCloud" }
            elseif ($lower -match 'book|bible') { $copy["periodicActive"] = "BookOfBelial" }
            $didPattern = $true
        }
        if ($didPattern) { $enrichedPattern++ }
    }

    $updatedList.Add($copy)
}

($updatedList.ToArray() | ConvertTo-Json -Depth 6) | Set-Content -Path $RelicsJsonPath -Encoding UTF8
($ptBr | ConvertTo-Json -Depth 4) | Set-Content -Path $PtBrPath -Encoding UTF8
($ptLocal | ConvertTo-Json -Depth 4) | Set-Content -Path $PtLocalPath -Encoding UTF8

Write-Host "Enriched ALL $($updatedList.Count) TBoI relics! HandcraftedExact=$enrichedExact | SmartPattern=$enrichedPattern"
