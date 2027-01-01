param(
    [switch]$SkipSpriteDownload
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$DataDir = Join-Path $RepoRoot "data"
$RelicsDir = Join-Path $DataDir "sprites\relics"
New-Item -ItemType Directory -Force -Path $RelicsDir | Out-Null

# Helper to construct each of the 100 iconic TBoI items (including Repentance / Afterbirth+ / Afterbirth DLCs + TMTRAINER & C Section)
function New-Relic {
    param(
        [int]$Num,
        [string]$WikiName,
        [string]$OriginalName,
        [string]$AdaptedName,
        [string]$Desc,
        [int]$Quality = 2,
        [string[]]$Tags = @(),
        [string]$Color = "#60C8FF",
        [int]$DamageFlat = 0,
        [double]$DamageMult = 1.0,
        [double]$FireRateMult = 1.0,
        [int]$ExtraShots = 0,
        [int]$RangeBonus = 0,
        [double]$SizeMult = 1.0,
        [string]$TearMode = "None",
        [bool]$Homing = $false,
        [bool]$Piercing = $false,
        [bool]$Bouncing = $false,
        [int]$SplitCount = 0,
        [int]$ExplosiveRadius = 0,
        [bool]$ChainLightning = $false,
        [bool]$GodheadAura = $false,
        [bool]$OrbitalTears = $false,
        [double]$HolyLightChance = 0.0,
        [bool]$FreezeOnHit = $false,
        [bool]$PoisonOnHit = $false,
        [bool]$BurnOnHit = $false,
        [bool]$FearOnHit = $false,
        [double]$Lifesteal = 0.0,
        [int]$MaxHpBonus = 0,
        [double]$SpeedBonus = 0.0,
        [double]$LuckBonus = 0.0,
        [double]$CritBonus = 0.0,
        [double]$DmgReduction = 0.0,
        [bool]$GrantsHolyMantle = $false,
        [bool]$BlueFliesOnHit = $false,
        [bool]$SpidersOnHit = $false,
        [bool]$BlocksProjectiles = $false,
        [bool]$IsTmTrainer = $false,
        [bool]$IsCSection = $false,
        [bool]$IsRockBottom = $false,
        [bool]$IsSacredOrb = $false,
        [bool]$IsGlitchedCrown = $false
    )
    $id = "relic_{0:D3}" -f $Num
    return [ordered]@{
        id = $id
        wikiTitle = "File:Collectible_$($WikiName)_icon.png"
        originalName = $OriginalName
        adaptedName = $AdaptedName
        desc = $Desc
        spriteFile = "$id.png"
        nameKey = "relic.$id.name"
        descriptionKey = "relic.$id.desc"
        quality = $Quality
        tags = @($Tags)
        tearColorHex = $Color
        damageFlat = $DamageFlat
        damageMultiplier = $DamageMult
        fireRateMultiplier = $FireRateMult
        extraProjectiles = $ExtraShots
        rangeBonusSqm = $RangeBonus
        tearSizeMultiplier = $SizeMult
        tearModeOverride = $TearMode
        homing = $Homing
        piercing = $Piercing
        bouncing = $Bouncing
        splitCount = $SplitCount
        explosiveRadiusSqm = $ExplosiveRadius
        chainLightning = $ChainLightning
        godheadAura = $GodheadAura
        orbitalTears = $OrbitalTears
        holyLightChance = $HolyLightChance
        freezeOnHit = $FreezeOnHit
        poisonOnHit = $PoisonOnHit
        burnOnHit = $BurnOnHit
        fearOnHit = $FearOnHit
        lifestealBonus = $Lifesteal
        maxHpBonus = $MaxHpBonus
        speedBonus = $SpeedBonus
        luckBonus = $LuckBonus
        critChanceBonus = $CritBonus
        damageReductionRatio = $DmgReduction
        grantsHolyMantle = $GrantsHolyMantle
        grantsBlueFliesOnHit = $BlueFliesOnHit
        grantsSpidersOnHit = $SpidersOnHit
        blocksEnemyProjectiles = $BlocksProjectiles
        isTmTrainer = $IsTmTrainer
        isCSection = $IsCSection
        isRockBottom = $IsRockBottom
        isSacredOrb = $IsSacredOrb
        isGlitchedCrown = $IsGlitchedCrown
    }
}

$Relics = @(
    # --- 1..20: Iconic Quality 4 & Core Run-Definers (incl. C Section & TMTRAINER!) ---
    (New-Relic 1  "Brimstone"          "Brimstone"          "Feixe Carmesim"         "Substitui lagrimas por um feixe laser de sangue perfurante em linha reta." 4 @("devil","leviathan") "#E11D48" -DamageFlat 12 -DamageMult 1.35 -FireRateMult 0.72 -RangeBonus 3 -SizeMult 1.4 -TearMode "Brimstone" -Piercing $true)
    (New-Relic 2  "C_Section"          "C Section"          "Embriao Espectral"      "Dispara fetos espectrais teleguiados e perfurantes que grudam no inimigo causando multiplos golpes e herdando todas as sinergias!" 4 @("treasure","mom") "#F472B6" -DamageFlat 8 -DamageMult 1.25 -FireRateMult 0.90 -RangeBonus 2 -TearMode "CSection" -Homing $true -Piercing $true -IsCSection $true)
    (New-Relic 3  "TMTRAINER"          "TMTRAINER"          "Nucleo Corrompido"      "Corrompe e muta caoticamente novas reliquias e lagrimas com efeitos glitch aleatorios (explosoes, raios, lasers, enxames e cores distorcidas)!" 3 @("secret","glitch") "#00FFAA" -DamageFlat 6 -LuckBonus 0.08 -CritBonus 0.06 -IsTmTrainer $true)
    (New-Relic 4  "Sacred_Heart"       "Sacred Heart"       "Coracao Sagrado"        "Multiplica drasticamente o dano (1.6x), torna lagrimas teleguiadas e aumenta Vida Maxima." 4 @("angel","seraphim") "#FDE047" -DamageFlat 14 -DamageMult 1.60 -FireRateMult 0.85 -RangeBonus 1 -SizeMult 1.25 -Homing $true -MaxHpBonus 140)
    (New-Relic 5  "Godhead"            "Godhead"            "Aura Divina"            "Lagrimas teleguiadas envoltas em uma aura luminosa que causa dano continuo em area." 4 @("angel","seraphim") "#FEF08A" -DamageFlat 10 -DamageMult 1.25 -FireRateMult 0.92 -SizeMult 1.35 -Homing $true -GodheadAura $true)
    (New-Relic 6  "Tech_X"             "Tech X"             "Anel de Plasma"         "Substitui lagrimas por aneis de laser expansivos perfurantes em area." 4 @("treasure","tech") "#38BDF8" -DamageFlat 8 -DamageMult 1.22 -FireRateMult 0.88 -RangeBonus 2 -SizeMult 1.5 -TearMode "TechX" -Piercing $true)
    (New-Relic 7  "Polyphemus"         "Polyphemus"         "Olho do Ciclope"        "Lagrimas colossais perfurantes com dano massivo (1.65x) e cadencia reduzida." 4 @("treasure") "#93C5FD" -DamageFlat 22 -DamageMult 1.65 -FireRateMult 0.62 -SizeMult 1.8 -Piercing $true)
    (New-Relic 8  "20_20"              "20/20"              "Lentes Duplas"          "Dispara 2 lagrimas simultaneas a cada ataque." 4 @("treasure") "#BAE6FD" -DamageMult 0.92 -ExtraShots 1)
    (New-Relic 9  "Mutant_Spider"      "Mutant Spider"      "Visao Quadrupla"        "Dispara 4 lagrimas em leque a cada ataque." 3 @("treasure","spider") "#A855F7" -FireRateMult 0.70 -ExtraShots 3)
    (New-Relic 10 "The_Inner_Eye"      "The Inner Eye"      "Terceiro Olho"          "Dispara 3 lagrimas em leque a cada ataque." 3 @("treasure") "#C084FC" -FireRateMult 0.78 -ExtraShots 2)
    (New-Relic 11 "Spoon_Bender"       "Spoon Bender"       "Colher Psiquica"        "Todas as suas lagrimas e lasers passam a ser teleguiados." 3 @("treasure") "#C026D3" -Homing $true -RangeBonus 1)
    (New-Relic 12 "Ipecac"             "Ipecac"             "Frasco Explosivo"       "Lagrimas viram bombas acidas explosivas em area com veneno continuo." 4 @("treasure") "#84CC16" -DamageFlat 24 -DamageMult 1.35 -FireRateMult 0.68 -ExplosiveRadius 2 -PoisonOnHit $true -TearMode "Ipecac")
    (New-Relic 13 "Mom's_Knife"        "Mom's Knife"        "Lamina Bumerangue"      "Lanca uma lamina perfurante brutal que rasga multiplos inimigos em linha." 4 @("devil","mom") "#E2E8F0" -DamageFlat 18 -DamageMult 1.50 -FireRateMult 0.80 -TearMode "MomsKnife" -Piercing $true)
    (New-Relic 14 "Magic_Mushroom"     "Magic Mushroom"     "Cogumelo Arcano"        "Aumenta todos os atributos: +35% dano, Vida Maxima, velocidade e alcance." 4 @("treasure","boss") "#FB7185" -DamageFlat 10 -DamageMult 1.35 -RangeBonus 1 -SizeMult 1.2 -MaxHpBonus 120 -SpeedBonus 0.12)
    (New-Relic 15 "Cricket's_Head"     "Cricket's Head"     "Mascara do Cao"         "Concede +12 dano base e multiplicador de 1.35x nas lagrimas." 4 @("treasure") "#FDBA74" -DamageFlat 12 -DamageMult 1.35)
    (New-Relic 16 "Cricket's_Body"     "Cricket's Body"     "Fragmentacao Quadrupla" "Ao acertar, cada lagrima estoura em 4 mini-lagrimas + grande bonus de cadencia." 3 @("treasure") "#FDE68A" -FireRateMult 1.22 -SplitCount 4)
    (New-Relic 17 "The_Parasite"       "The Parasite"       "Divisao Parasita"       "Ao acertar um inimigo, a lagrima se divide em 2 lagrimas perpendiculares." 3 @("treasure") "#F97316" -SplitCount 2 -DamageFlat 4)
    (New-Relic 18 "Rock_Bottom"        "Rock Bottom"        "Fundo do Poco"          "Trava o pico de dano e cadencia das lagrimas para que redutores negativos nunca piorem seu DPS!" 4 @("secret") "#94A3B8" -DamageFlat 6 -FireRateMult 1.08 -IsRockBottom $true)
    (New-Relic 19 "Holy_Mantle"        "Holy Mantle"        "Manto Sagrado"          "Gera um escudo sagrado periodico que bloqueia completamente 1 golpe inteiro." 4 @("angel","seraphim") "#E0F2FE" -GrantsHolyMantle $true -DmgReduction 0.08)
    (New-Relic 20 "Psy_Fly"            "Psy Fly"            "Mosca Psiquica"         "Familiar orbital que intercepta e anula projeteis inimigos automaticamente." 4 @("treasure") "#D946EF" -BlocksProjectiles $true -Homing $true)

    # --- 21..40: Major DLC & Repentance Tear Modifiers ---
    (New-Relic 21 "Twisted_Pair"       "Twisted Pair"       "Gemeos Sombrios"        "Dois familiares disparam copias sincronizadas das suas lagrimas (+2 tiros)." 4 @("devil","conjoined") "#991B1B" -ExtraShots 2 -DamageMult 0.90)
    (New-Relic 22 "Incubus"            "Incubus"            "Familiar Demoniaco"     "Invoca um familiar que dispara copias exatas das suas lagrimas (+1 tiro)." 4 @("devil","conjoined") "#DC2626" -ExtraShots 1 -DamageFlat 5)
    (New-Relic 23 "Crown_Of_Light"     "Crown of Light"     "Coroa Radiante"         "Enquanto com vida cheia/alta, lagrimas azuis brilhantes causam dano massivo (+45%)." 4 @("angel","seraphim") "#38BDF8" -DamageFlat 10 -DamageMult 1.45 -MaxHpBonus 90)
    (New-Relic 24 "Revelation"         "Revelation"         "Feixe Celestial"        "Dispara um feixe de luz sagrada perfurante + velocidade e Vida Maxima." 4 @("angel","seraphim") "#FEF9C3" -DamageFlat 12 -DamageMult 1.25 -RangeBonus 3 -TearMode "Revelation" -Piercing $true -MaxHpBonus 100 -SpeedBonus 0.10)
    (New-Relic 25 "Spirit_Sword"       "Spirit Sword"       "Espada Espiritual"      "Adiciona cortes giratorios luminosos de curta/media distancia ao ataque." 3 @("angel","treasure") "#67E8F9" -DamageFlat 14 -DamageMult 1.22 -FireRateMult 1.20 -TearMode "SpiritSword" -Piercing $true)
    (New-Relic 26 "Haemolacria"        "Haemolacria"        "Chuva Escarlate"        "Lagrimas pesadas de sangue que explodem em 5 gotas ao impactar." 4 @("treasure") "#BE123C" -DamageFlat 14 -DamageMult 1.32 -FireRateMult 0.80 -SizeMult 1.45 -SplitCount 5 -TearMode "HaemoBurst")
    (New-Relic 27 "Death's_Touch"      "Death's Touch"      "Foices Espectrais"      "Transforma lagrimas em foices grandes e perfurantes de alto dano." 3 @("devil") "#CBD5E1" -DamageFlat 12 -DamageMult 1.18 -FireRateMult 0.90 -SizeMult 1.4 -Piercing $true)
    (New-Relic 28 "Cupid's_Arrow"      "Cupid's Arrow"      "Flecha Perfurante"      "Lagrimas atravessam multiplos inimigos em linha reta." 2 @("treasure") "#FDA4AF" -Piercing $true -RangeBonus 1)
    (New-Relic 29 "Rubber_Cement"      "Rubber Cement"      "Cola Elastica"          "Lagrimas ricocheteiam em inimigos atingindo outro alvo proximo." 3 @("treasure") "#F472B6" -Bouncing $true -FireRateMult 1.06)
    (New-Relic 30 "Jacob's_Ladder"     "Jacob's Ladder"     "Arco Voltaico"          "Ao acertar, dispara arcos eletricos em cadeia entre inimigos proximos." 3 @("treasure","tech") "#22D3EE" -ChainLightning $true -DamageFlat 5)
    (New-Relic 31 "Holy_Light"         "Holy Light"         "Luz Celestial"          "Chance (escalada por Sorte) de invocar um pilar de luz sagrada do ceu ao acertar!" 3 @("angel","seraphim") "#FEF08A" -HolyLightChance 0.28 -DamageFlat 5)
    (New-Relic 32 "Soy_Milk"           "Soy Milk"           "Cadencia Frenetica"     "Multiplica absurdamente a velocidade de disparo (2.6x) reduzindo dano por tiro." 2 @("treasure") "#F8FAFC" -DamageMult 0.48 -FireRateMult 2.60)
    (New-Relic 33 "Almond_Milk"        "Almond Milk"        "Cadencia Caotica"       "Disparo ultra-rapido (2.2x) aplicando efeitos aleatorios de fogo, gelo ou veneno." 2 @("treasure") "#FDE68A" -DamageMult 0.56 -FireRateMult 2.20 -PoisonOnHit $true -BurnOnHit $true)
    (New-Relic 34 "Proptosis"          "Proptosis"          "Impacto Brutal"         "Lagrimas enormes de alto dano (+45%), ideais em alcance curto/medio." 4 @("treasure") "#FCA5A5" -DamageFlat 14 -DamageMult 1.45 -SizeMult 1.55)
    (New-Relic 35 "Dr._Fetus"          "Dr. Fetus"          "Bombas do Cartola"      "Dispara bombas explosivas em area a cada ataque basico." 4 @("treasure") "#475569" -DamageFlat 20 -DamageMult 1.38 -FireRateMult 0.72 -ExplosiveRadius 2 -TearMode "DrFetus")
    (New-Relic 36 "Epic_Fetus"         "Epic Fetus"         "Misseis Aereos"         "Chama explosoes precisas de alto impacto sobre o alvo." 4 @("treasure") "#F97316" -DamageFlat 24 -DamageMult 1.45 -FireRateMult 0.68 -ExplosiveRadius 2)
    (New-Relic 37 "Technology"         "Technology"         "Laser Ocular"           "Substitui lagrimas por um raio laser instantaneo e perfurante." 3 @("treasure","tech") "#EF4444" -DamageFlat 8 -RangeBonus 3 -TearMode "Technology" -Piercing $true)
    (New-Relic 38 "Technology_2"       "Technology 2"       "Feixe Continuo"         "Adiciona um feixe laser continuo extra de altissima cadencia." 2 @("treasure","tech") "#F87171" -DamageMult 0.88 -FireRateMult 1.45 -Piercing $true)
    (New-Relic 39 "Tech.5"             "Tech.5"             "Disparo Auxiliar"       "Dispara lasers extras periodicamente com dano bonus." 3 @("treasure","tech") "#FB7185" -DamageFlat 9 -ExtraShots 1 -Piercing $true)
    (New-Relic 40 "Technology_Zero"    "Technology Zero"    "Rede Eletrica"          "Conecta lagrimas com fios eletricos que eletrocutam inimigos proximos." 3 @("treasure","tech") "#38BDF8" -ChainLightning $true -FireRateMult 1.10)

    # --- 41..60: Planetarium (Repentance DLC) & Advanced Tear Physics ---
    (New-Relic 41 "Uranus"             "Uranus"             "Orbe de Urano"          "Lagrimas gelidas que desaceleram/congelam inimigos e estilhacam gelo ao matar." 3 @("planetarium") "#67E8F9" -FreezeOnHit $true -DamageFlat 6)
    (New-Relic 42 "Terra"              "Terra"              "Pedras de Terra"        "Lagrimas viram rochas perfurantes com dano variavel elevado." 3 @("planetarium") "#A16207" -DamageFlat 12 -DamageMult 1.18 -Piercing $true -SizeMult 1.3)
    (New-Relic 43 "Neptunus"           "Neptunus"           "Mare de Netuno"         "Aumenta drasticamente a cadencia em rajadas de agua." 3 @("planetarium") "#0284C7" -FireRateMult 1.35 -RangeBonus 1)
    (New-Relic 44 "Pluto"              "Pluto"              "Anel de Plutao"         "Aumenta esquiva/velocidade de disparo e mobilidade." 3 @("planetarium") "#94A3B8" -FireRateMult 1.22 -SpeedBonus 0.14 -DmgReduction 0.10)
    (New-Relic 45 "Mercurius"          "Mercurius"          "Asas de Mercurio"       "Grande aumento de velocidade de movimento e cadencia agil." 2 @("planetarium") "#CBD5E1" -SpeedBonus 0.22 -FireRateMult 1.12)
    (New-Relic 46 "Venus"              "Venus"              "Encanto de Venus"       "Aumenta Vida Maxima e desorienta inimigos atingidos." 2 @("planetarium") "#F472B6" -MaxHpBonus 110 -FearOnHit $true)
    (New-Relic 47 "Mars"               "Mars"               "Furia de Marte"         "Aumenta poder ofensivo e chance critica das lagrimas." 2 @("planetarium") "#DC2626" -DamageFlat 10 -CritBonus 0.08 -SpeedBonus 0.08)
    (New-Relic 48 "Jupiter"            "Jupiter"            "Nuvem de Jupiter"       "Vida Maxima alta + nuvem toxica que envenena inimigos proximos." 2 @("planetarium") "#A3E635" -MaxHpBonus 180 -PoisonOnHit $true)
    (New-Relic 49 "Saturnus"           "Saturnus"           "Aneis de Saturno"       "Cria lagrimas orbitais ao seu redor com aura de dano continuo." 3 @("planetarium") "#FACC15" -OrbitalTears $true -GodheadAura $true -ExtraShots 1)
    (New-Relic 50 "Sol"                "Sol"                "Brilho Solar"           "Aumenta dano, sorte e chance de raio solar." 2 @("planetarium") "#FDE047" -DamageFlat 9 -LuckBonus 0.10 -HolyLightChance 0.15)
    (New-Relic 51 "Luna"               "Luna"               "Luz Lunar"              "Aumenta cadencia de lagrimas e concessao de poder mistico." 3 @("planetarium") "#BFDBFE" -FireRateMult 1.28 -RangeBonus 1 -LuckBonus 0.06)
    (New-Relic 52 "Monstro's_Lung"     "Monstro's Lung"     "Rajada Dispersa"        "Dispara uma salva de 5 lagrimas em cone (espingarda)." 2 @("treasure") "#FB7185" -ExtraShots 4 -FireRateMult 0.65 -DamageFlat 6)
    (New-Relic 53 "Chocolate_Milk"     "Chocolate Milk"     "Carga Concentrada"      "Aumenta dano das lagrimas (+28%) e cadencia." 3 @("treasure") "#92400E" -DamageFlat 9 -DamageMult 1.28 -SizeMult 1.25)
    (New-Relic 54 "Tiny_Planet"        "Tiny Planet"        "Orbita Planetaria"      "Lagrimas orbitam em espiral atingindo inimigos ao redor + alcance extra." 1 @("treasure") "#60A5FA" -OrbitalTears $true -RangeBonus 2 -FireRateMult 1.12)
    (New-Relic 55 "Lachryphagy"        "Lachryphagy"        "Lagrima Faminta"        "Lagrimas crescem e estouram em 3 fragmentos ao acertar." 3 @("treasure") "#38BDF8" -FireRateMult 1.14 -SplitCount 3 -SizeMult 1.2)
    (New-Relic 56 "Ocular_Rift"        "Ocular Rift"        "Fenda Ocular"           "Chance de abrir fendas gravitacionais que puxam e queimam inimigos." 3 @("devil") "#7E22CE" -DamageFlat 8 -GodheadAura $true -FearOnHit $true)
    (New-Relic 57 "Eye_of_the_Occult"  "Eye of the Occult"  "Olho Oculto"            "Aumenta dano, alcance e torna lagrimas teleguiadas." 3 @("devil") "#A855F7" -DamageFlat 8 -RangeBonus 2 -Homing $true)
    (New-Relic 58 "Flat_Stone"         "Flat Stone"         "Pedra Saltitante"       "Lagrimas quicam causando ondas de impacto repetidas." 3 @("treasure") "#94A3B8" -Bouncing $true -ExplosiveRadius 1 -DamageFlat 5)
    (New-Relic 59 "Pop!"               "Pop!"               "Olhos Flutuantes"       "Lagrimas flutuam e ricocheteiam acertando varios inimigos." 2 @("treasure") "#E2E8F0" -Bouncing $true -SplitCount 2)
    (New-Relic 60 "Continuum"          "Continuum"          "Espectro Continuo"      "Grande alcance extra, lagrimas espectrais perfurantes e ricochete." 3 @("treasure") "#818CF8" -RangeBonus 3 -Piercing $true -Bouncing $true)

    # --- 61..80: Status Effects, Crits, Guppy & Transformations ---
    (New-Relic 61 "Guppy's_Head"       "Guppy's Head"       "Cabeca Felina"          "Conjunto Felino: ataques geram moscas azuis teleguiadas!" 3 @("devil","guppy") "#60A5FA" -BlueFliesOnHit $true -DamageFlat 4)
    (New-Relic 62 "Guppy's_Paw"        "Guppy's Paw"        "Pata Felina"            "Conjunto Felino: aumenta protecao e Vida Maxima." 2 @("devil","guppy") "#93C5FD" -MaxHpBonus 130 -DmgReduction 0.06)
    (New-Relic 63 "Guppy's_Collar"     "Guppy's Collar"     "Coleira Felina"         "Conjunto Felino: aumenta resistencia e sorte." 2 @("devil","guppy") "#FCA5A5" -LuckBonus 0.08 -DmgReduction 0.08)
    (New-Relic 64 "Guppy's_Tail"       "Guppy's Tail"       "Cauda Felina"           "Conjunto Felino: grande bonus de sorte e cadencia." 2 @("devil","guppy") "#CBD5E1" -LuckBonus 0.12 -FireRateMult 1.10)
    (New-Relic 65 "Guppy's_Eye"        "Guppy's Eye"        "Olho Felino"            "Conjunto Felino: aumenta alcance e critico." 2 @("devil","guppy") "#FDE047" -RangeBonus 2 -CritBonus 0.08)
    (New-Relic 66 "Guppy's_Hairball"   "Guppy's Hairball"   "Esfera Felina"          "Conjunto Felino: esfera orbital que bloqueia projeteis e aumenta dano." 2 @("devil","guppy") "#9CA3AF" -BlocksProjectiles $true -DamageFlat 6)
    (New-Relic 67 "Abaddon"            "Abaddon"            "Selo Abissal"           "Grande dano (+14), velocidade e medo ao acertar." 3 @("devil","leviathan") "#1E293B" -DamageFlat 14 -SpeedBonus 0.12 -FearOnHit $true -MaxHpBonus 100)
    (New-Relic 68 "Maw_Of_The_Void"    "Maw of the Void"    "Boca do Vazio"          "Aura sombria ao redor das lagrimas + dano e roubo de vida." 4 @("devil","leviathan") "#4C1D95" -DamageFlat 12 -GodheadAura $true -Lifesteal 0.05)
    (New-Relic 69 "Pentagram"          "Pentagram"          "Estrela Escarlate"      "Bonus solido de dano (+10) e poder do conjunto Leviata." 3 @("devil","leviathan") "#DC2626" -DamageFlat 10 -DamageMult 1.12)
    (New-Relic 70 "Dark_Matter"        "Dark Matter"        "Materia Escura"         "Aumenta dano e amedronta inimigos atingidos." 2 @("devil") "#334155" -DamageFlat 9 -FearOnHit $true)
    (New-Relic 71 "Eye_of_Belial"      "Eye of Belial"      "Olho Carmesim"          "Lagrimas perfurantes que ficam teleguiadas e ganham dano ao atravessar!" 3 @("devil") "#EF4444" -DamageFlat 8 -Piercing $true -Homing $true)
    (New-Relic 72 "Compound_Fracture"  "Compound Fracture"  "Fratura Ossea"          "Lagrimas de osso que estouram em 3 estilhacos ao acertar." 3 @("treasure") "#F1F5F9" -SplitCount 3 -FireRateMult 1.12 -DamageFlat 5)
    (New-Relic 73 "Tough_Love"         "Tough Love"         "Dente Critico"          "Chance alta de disparar um dente critico de dano elevado." 3 @("treasure") "#F8FAFC" -CritBonus 0.16 -LuckBonus 0.08 -DamageFlat 5)
    (New-Relic 74 "Apple!"             "Apple!"             "Maca Laminada"          "Chance de disparar laminas criticas com alto dano + cadencia." 3 @("treasure") "#EF4444" -CritBonus 0.14 -FireRateMult 1.10 -LuckBonus 0.06)
    (New-Relic 75 "8_Inch_Nails"       "8 Inch Nails"       "Pregos Pesados"         "Transforma lagrimas em pregos perfurantes com dano e critico elevados." 3 @("treasure") "#94A3B8" -DamageFlat 11 -CritBonus 0.08 -Piercing $true)
    (New-Relic 76 "Euthanasia"         "Euthanasia"         "Agulha Letal"           "Chance de disparar agulhas negras que estouram o alvo em lagrimas!" 3 @("treasure") "#1E293B" -CritBonus 0.12 -SplitCount 2 -DamageFlat 6)
    (New-Relic 77 "Fire_Mind"          "Fire Mind"          "Mente Flamejante"       "Lagrimas flamejantes que queimam e causam explosoes de fogo." 2 @("treasure") "#F97316" -BurnOnHit $true -ExplosiveRadius 1 -DamageFlat 6)
    (New-Relic 78 "Ghost_Pepper"       "Ghost Pepper"       "Chama Azul"             "Dispara chamas azuis que queimam inimigos e bloqueiam projeteis." 3 @("treasure") "#38BDF8" -BurnOnHit $true -BlocksProjectiles $true -LuckBonus 0.08)
    (New-Relic 79 "Bird's_Eye"         "Bird's Eye"         "Chama Escarlate"        "Dispara labaredas vermelhas extras de alto dano." 3 @("treasure") "#EF4444" -BurnOnHit $true -DamageFlat 8 -ExtraShots 1)
    (New-Relic 80 "Scorpio"            "Scorpio"            "Veneno de Escorpiao"    "Todas as lagrimas envenenam os inimigos continuamente." 3 @("treasure") "#4ADE80" -PoisonOnHit $true -DamageFlat 6)

    # --- 81..100: Classic Icons, Defense, Scaling & Repentance Gems ---
    (New-Relic 81 "Sinus_Infection"    "Sinus Infection"    "Lagrima Adesiva"        "Lagrimas adesivas venenosas que causam dano continuo no alvo." 3 @("treasure") "#84CC16" -PoisonOnHit $true -DamageFlat 7)
    (New-Relic 82 "Mucormycosis"       "Mucormycosis"       "Esporos Explosivos"     "Lagrimas de esporos que explodem em nuvens venenosas." 3 @("treasure") "#A3E635" -PoisonOnHit $true -ExplosiveRadius 1 -SplitCount 2)
    (New-Relic 83 "Explosivo"          "Explosivo"          "Semente Explosiva"      "Lagrimas explosivas de alto impacto em area." 2 @("treasure") "#FB923C" -ExplosiveRadius 1 -DamageFlat 9)
    (New-Relic 84 "Parasitoid"         "Parasitoid"         "Ovos Parasitas"         "Lagrimas geram moscas azuis e aranhas que atacam inimigos!" 3 @("treasure") "#E2E8F0" -BlueFliesOnHit $true -SpidersOnHit $true)
    (New-Relic 85 "Infestation_2"      "Infestation 2"      "Ninho de Aranhas"       "Gera aranhas ofensivas ao atingir inimigos." 3 @("treasure","spider") "#475569" -SpidersOnHit $true -DamageFlat 5)
    (New-Relic 86 "Dead_Eye"           "Dead Eye"           "Olho Certeiro"          "Aumenta dano e chance critica quanto mais acertos consecutivos." 3 @("treasure") "#EF4444" -DamageFlat 10 -DamageMult 1.18 -CritBonus 0.10)
    (New-Relic 87 "A_Lump_of_Coal"     "A Lump of Coal"     "Carvao Crescente"       "Lagrimas crescem e causam muito mais dano em longa distancia." 3 @("devil") "#334155" -DamageFlat 11 -RangeBonus 2 -SizeMult 1.35)
    (New-Relic 88 "Lead_Pencil"        "Lead Pencil"        "Rajada de Grafite"      "Aumenta dano e adiciona disparo extra em leque." 3 @("treasure") "#64748B" -DamageFlat 7 -ExtraShots 1)
    (New-Relic 89 "Eve's_Mascara"      "Eve's Mascara"      "Mascara Sombria"        "Grande multiplicador de dano (1.45x) com cadencia mais cadenciada." 2 @("treasure") "#1E1B4B" -DamageFlat 10 -DamageMult 1.45 -FireRateMult 0.78)
    (New-Relic 90 "Playdough_Cookie"   "Playdough Cookie"   "Biscoito Arco-Iris"     "Cada lagrima aplica efeitos aleatorios de fogo, gelo, veneno ou medo!" 3 @("treasure") "#F472B6" -BurnOnHit $true -FreezeOnHit $true -PoisonOnHit $true -FearOnHit $true)
    (New-Relic 91 "Fruit_Cake"         "Fruit Cake"         "Bolo Caotico"           "Lagrimas aleatorias combinando choque, explosao e raio sagrado!" 3 @("treasure") "#FB7185" -ChainLightning $true -HolyLightChance 0.15 -ExplosiveRadius 1)
    (New-Relic 92 "The_Wafer"          "The Wafer"          "Hostia Protetora"       "Reduz drasticamente todo dano recebido (-28%) + Vida Maxima." 4 @("angel","seraphim") "#F8FAFC" -DmgReduction 0.28 -MaxHpBonus 100)
    (New-Relic 93 "Stop_Watch"         "Stop Watch"         "Cronometro Parado"      "Desacelera inimigos ao acertar + grande bonus de velocidade." 4 @("shop") "#FACC15" -FreezeOnHit $true -SpeedBonus 0.18 -FireRateMult 1.15)
    (New-Relic 94 "Sacred_Orb"         "Sacred Orb"         "Orbe Sagrado"           "Impede que novas reliquias venham com Qualidade baixa (0 ou 1)!" 4 @("angel","seraphim") "#FEF08A" -LuckBonus 0.15 -IsSacredOrb $true)
    (New-Relic 95 "Glitched_Crown"     "Glitched Crown"     "Coroa Alternada"        "Roleta 3 opcoes internamente e sempre entrega a de maior Qualidade!" 4 @("secret") "#38BDF8" -LuckBonus 0.12 -IsGlitchedCrown $true)
    (New-Relic 96 "The_Sad_Onion"      "The Sad Onion"      "Cebola Lacrimosa"       "Grande aumento puro de cadencia das lagrimas (+24%)." 3 @("treasure") "#FDE68A" -FireRateMult 1.24)
    (New-Relic 97 "Wire_Coat_Hanger"   "Wire Coat Hanger"   "Arame Retorcido"        "Aumenta fortemente a velocidade de disparo (+24%)." 3 @("boss") "#CBD5E1" -FireRateMult 1.24)
    (New-Relic 98 "Charm_of_the_Vampire" "Charm of the Vampire" "Amuleto Vampirico"  "Aumenta dano e concede roubo de vida em cada lagrima." 2 @("treasure") "#991B1B" -DamageFlat 6 -Lifesteal 0.06)
    (New-Relic 99 "The_Soul"           "The Soul"           "Alma Repulsora"         "Aumenta Vida Maxima e desvia/bloqueia projeteis inimigos." 3 @("angel","seraphim") "#E0F2FE" -MaxHpBonus 120 -BlocksProjectiles $true)
    (New-Relic 100 "Roid_Rage"         "Roid Rage"          "Seringa Veloz"          "Conjunto Quimico: velocidade, alcance e cadencia aumentados." 2 @("boss","spun") "#4ADE80" -SpeedBonus 0.16 -RangeBonus 2 -FireRateMult 1.12)
)

Write-Host "Total relics defined: $($Relics.Count)"
if ($Relics.Count -ne 100) { throw "Expected exactly 100 relics, got $($Relics.Count)" }

# 1. Save data/balance/porao_relics.json (100% Anti-IP clean!)
$cleanRelics = $Relics | ForEach-Object {
    $copy = [ordered]@{}
    foreach ($k in $_.Keys) {
        if ($k -notin @("wikiTitle", "originalName", "adaptedName", "desc")) {
            $copy[$k] = $_[$k]
        }
    }
    $copy
}
$relicsJsonPath = Join-Path $DataDir "balance\porao_relics.json"
($cleanRelics | ConvertTo-Json -Depth 6) | Set-Content -Path $relicsJsonPath -Encoding UTF8
Write-Host "Wrote $relicsJsonPath"

# 2. Update data/i18n/pt-BR.json (adapted names) and data/i18n/pt-BR.local.json (original TBoI names!)
function Load-JsonOrdered([string]$path) {
    $raw = Get-Content -Path $path -Raw -Encoding UTF8
    $obj = $raw | ConvertFrom-Json
    $dict = [ordered]@{}
    foreach ($p in $obj.PSObject.Properties) { $dict[$p.Name] = $p.Value }
    return $dict
}

$ptBrPath = Join-Path $DataDir "i18n\pt-BR.json"
$ptLocalPath = Join-Path $DataDir "i18n\pt-BR.local.json"
$ptBr = Load-JsonOrdered $ptBrPath
$ptLocal = if (Test-Path $ptLocalPath) { Load-JsonOrdered $ptLocalPath } else { [ordered]@{} }

# Individuality + 5 Skills + 15 Variant Nodes i18n
$ptBr["ind.porao_lagrimas.name"] = "Crianca do Porao"
$ptBr["ind.porao_lagrimas.desc"] = "Individualidade focada em ataques basicos a distancia de lagrimas que herdam e combinam sinergias reais de ate 15 reliquias imaginarias."
$ptLocal["ind.porao_lagrimas.name"] = "The Binding of Isaac"
$ptLocal["ind.porao_lagrimas.desc"] = "Foco total em ataques basicos de lagrimas modificadas por sinergias reais de 100 itens iconicos de The Binding of Isaac (incl. DLC Repentance, C Section e TMTRAINER)."

$ptBr["var.var_porao_lagrimas_v1.name"] = "Caminho das Lagrimas Infinitas"
$ptBr["var.var_porao_lagrimas_v1.summary"] = "Ataques basicos a distancia moldados por 15 reliquias acumulaveis com sinergias reais, Manto Sagrado, familiares e o Dado D6."
$ptBr["var.var_porao_lagrimas_v1.arc"] = "Lagrima Basica -> Sinergias de 15 Reliquias -> Transformacoes & Caos"
$ptLocal["var.var_porao_lagrimas_v1.name"] = "The Binding of Isaac — Run Infinita"

$ptBr["skill.porao_lagrimas_base.name"] = "Lagrimas do Porao"
$ptBr["skill.porao_lagrimas_base.desc"] = "Passiva Permanente (0 Mana): transforma permanentemente seu ataque basico em disparos de lagrimas a distancia (6 SQMs) modificadas por todas as sinergias das ate 15 reliquias no Inventario Imaginario (libera a aba especial Porao)."
$ptLocal["skill.porao_lagrimas_base.name"] = "Isaac's Tears (Lagrimas)"

$ptBr["skill.porao_sala_tesouro.name"] = "Sala do Tesouro"
$ptBr["skill.porao_sala_tesouro.desc"] = "Ativa Passiva (Liga/Desliga, 0 Mana): enquanto ligada, concede automaticamente 1 reliquia aleatoria do catalogo de 100 itens a cada 30s (ate 15; ao lotar substitui da primeira para a ultima em FIFO). Ao morrer, todas as reliquias sao roletadas."
$ptLocal["skill.porao_sala_tesouro.name"] = "Treasure Room (Gerador 30s)"

$ptBr["skill.porao_manto_transformacoes.name"] = "Manto e Transformacoes"
$ptBr["skill.porao_manto_transformacoes.desc"] = "Passiva Permanente (0 Mana): gera um Manto Sagrado a cada 18s (reduzido por CDR) que anula 1 golpe inteiro, e ativa automaticamente Transformacoes (Felino, Serafim, Leviata) ao juntar 3+ reliquias do mesmo conjunto."
$ptLocal["skill.porao_manto_transformacoes.name"] = "Holy Mantle & Transformacoes"

$ptBr["skill.porao_familiares.name"] = "Familiares do Porao"
$ptBr["skill.porao_familiares.desc"] = "Passiva Permanente (0 Mana): invoca um familiar que dispara copias das suas proprias lagrimas modificadas, outro que intercepta projeteis inimigos periodicamente e converte 35% do Poder de Skill em dano de ataque basico."
$ptLocal["skill.porao_familiares.name"] = "Incubus & Psy Fly"

$ptBr["skill.porao_dado_d6.name"] = "Dado do Destino"
$ptBr["skill.porao_dado_d6.desc"] = "Ativa Utilitaria (0 Mana): roleta a reliquia selecionada na aba Porao (ou a ultima gerada) trocando-a por uma nova reliquia aleatoria do catalogo de 100 itens (influenciada por Sorte)."
$ptLocal["skill.porao_dado_d6.name"] = "The D6"

$nodeTexts = @(
    @("var_porao_lagrimas_v1_upg_1", "Alcance Lacrimoso", "Aumenta dano e alcance das Lagrimas do Porao (+8% dano, +1 SQM)."),
    @("var_porao_lagrimas_v1_sub_1", "Torrente de Lagrimas", "Aumenta cadencia e chance critica dos ataques basicos de lagrimas."),
    @("var_porao_lagrimas_v1_upg_2", "Pedestal Acelerado", "Acelera a geracao da Sala do Tesouro (30s -> 24s) e aumenta chance de Qualidade 3-4."),
    @("var_porao_lagrimas_v1_sub_2", "Bencao da Sala Dourada", "Aumenta o peso de reliquias raras e melhora a sorte nos sorteios."),
    @("var_porao_lagrimas_v1_upg_3", "Manto Renovado", "Reduz a recarga do Manto Sagrado e fortalece as moscas da transformacao Felina."),
    @("var_porao_lagrimas_v1_sub_3", "Graca Imaculada", "Amplia o poder das transformacoes Serafim, Leviata e Felina."),
    @("var_porao_lagrimas_v1_upg_4", "Eco do Familiar", "Aumenta o dano das lagrimas copiadas pelo Familiar e a conversao de Poder de Skill."),
    @("var_porao_lagrimas_v1_sub_4", "Barreira Psiquica", "Aumenta a frequencia de interceptacao de projeteis inimigos."),
    @("var_porao_lagrimas_v1_upg_5", "Dado Viciado", "Reduz a recarga do Dado do Destino (-5s) e favorece Qualidade mais alta."),
    @("var_porao_lagrimas_v1_sub_5", "Rolagem Dupla", "Ao usar o Dado do Destino, compara 2 opcoes e entrega a de maior Qualidade.")
)
foreach ($nt in $nodeTexts) {
    $ptBr["node.$($nt[0]).name"] = $nt[1]
    $ptBr["node.$($nt[0]).desc"] = $nt[2]
}

foreach ($r in $Relics) {
    $ptBr[$r.nameKey] = $r.adaptedName
    $ptBr[$r.descriptionKey] = $r.desc
    $ptLocal[$r.nameKey] = $r.originalName
}

($ptBr | ConvertTo-Json -Depth 4) | Set-Content -Path $ptBrPath -Encoding UTF8
($ptLocal | ConvertTo-Json -Depth 4) | Set-Content -Path $ptLocalPath -Encoding UTF8
Write-Host "Updated pt-BR.json and pt-BR.local.json with 100 relics + individuality keys."

# 3. Write data/skills/porao_relics_skills.json (5 skills — 3 Pure Passives, 1 Free Toggle, 1 Utility Active)
$poraoSkills = @(
    [ordered]@{
        id = "porao_lagrimas_base"
        nameKey = "skill.porao_lagrimas_base.name"
        descriptionKey = "skill.porao_lagrimas_base.desc"
        powerSourceId = "astral_lexicon"
        grade = "Grade4"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 6
        requiresLineOfSight = $false
        cooldownMs = 1000
        castTimeMs = 0
        resourceCost = 0
        hpPercentCost = 0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Might"; potencyMultiplier = 1.0; element = "Astral" }
        )
        composablePieces = @(
            [ordered]@{
                kind = "P01_TriggerAndGate"
                triggerGate = [ordered]@{ trigger = "OnHitDealt"; maxRecursionDepth = 1 }
            }
        )
        visual = [ordered]@{
            archetype = "AuraPulse"
            primaryColorHex = "#60C8FF"
            secondaryColorHex = "#1D4ED8"
            accentColorHex = "#E0F2FE"
            seed = 91001
            frameCount = 4
            scale = 1.0
            outlineColorHex = "#0F172A"
            frameDurationMs = 75
            sound = [ordered]@{ primarySfx = "AstralBeam"; pitchSemitones = 2; seed = 91001 }
            vfxAssetId = "vfx_blue_vortex"
            anchorMode = "AttachedToActor"
            blendMode = "Additive"
            worldScaleTiles = 2.0
        }
        scope = "Tree"
    },
    [ordered]@{
        id = "porao_sala_tesouro"
        nameKey = "skill.porao_sala_tesouro.name"
        descriptionKey = "skill.porao_sala_tesouro.desc"
        powerSourceId = "astral_lexicon"
        grade = "Grade4"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 0
        requiresLineOfSight = $false
        cooldownMs = 1000
        castTimeMs = 0
        resourceCost = 0
        hpPercentCost = 0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "SpeedModifier"; scalingStat = "Focus"; potencyMultiplier = 1.02; element = "Astral"; durationMs = 1000 }
        )
        composablePieces = @()
        visual = [ordered]@{
            archetype = "RunicSeal"
            primaryColorHex = "#FACC15"
            secondaryColorHex = "#A16207"
            accentColorHex = "#FEF9C3"
            seed = 91002
            frameCount = 4
            scale = 1.0
            outlineColorHex = "#1C1917"
            frameDurationMs = 75
            sound = [ordered]@{ primarySfx = "DomainHum"; pitchSemitones = 4; seed = 91002 }
            vfxAssetId = "vfx_jajanken_charge_aura"
            anchorMode = "AttachedToActor"
            blendMode = "Additive"
            worldScaleTiles = 2.2
        }
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $false
            steps = @()
            sustainedToggle = [ordered]@{
                resourceDrainPerSecond = 0.0
                resourceDrainRampPerSecond = 0.0
                maxResourceDrainPerSecond = 0.0
                hpDrainPerSecond = 0.0
                hpDrainRampPerSecond = 0.0
                maxHpDrainPerSecond = 0.0
                maxHpReserveRatio = 0.0
                maxResourceReserveRatio = 0.0
                resourceCostPerProc = 0
                auraAssetId = "vfx_jajanken_charge_aura"
                auraColorHex = "#FACC15"
                minResourceToKeepActive = 0
                minHpToKeepActive = 1
            }
        }
    },
    [ordered]@{
        id = "porao_manto_transformacoes"
        nameKey = "skill.porao_manto_transformacoes.name"
        descriptionKey = "skill.porao_manto_transformacoes.desc"
        powerSourceId = "astral_lexicon"
        grade = "Grade4"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 0
        requiresLineOfSight = $false
        cooldownMs = 18000
        castTimeMs = 0
        resourceCost = 0
        hpPercentCost = 0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ShieldBarrier"; scalingStat = "Fortitude"; potencyMultiplier = 1.0; element = "Astral"; durationMs = 4000 }
        )
        composablePieces = @(
            [ordered]@{
                kind = "P01_TriggerAndGate"
                triggerGate = [ordered]@{ trigger = "OnDamageTaken"; maxRecursionDepth = 1 }
            }
        )
        visual = [ordered]@{
            archetype = "AuraPulse"
            primaryColorHex = "#E0F2FE"
            secondaryColorHex = "#38BDF8"
            accentColorHex = "#FFFFFF"
            seed = 91003
            frameCount = 4
            scale = 1.1
            outlineColorHex = "#0C4A6E"
            frameDurationMs = 70
            sound = [ordered]@{ primarySfx = "ParryClang"; pitchSemitones = 3; seed = 91003 }
            vfxAssetId = "vfx_infinity_dome"
            anchorMode = "AttachedToActor"
            blendMode = "Additive"
            worldScaleTiles = 2.4
        }
        scope = "Tree"
    },
    [ordered]@{
        id = "porao_familiares"
        nameKey = "skill.porao_familiares.name"
        descriptionKey = "skill.porao_familiares.desc"
        powerSourceId = "astral_lexicon"
        grade = "Grade4"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 6
        requiresLineOfSight = $false
        cooldownMs = 1000
        castTimeMs = 0
        resourceCost = 0
        hpPercentCost = 0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 0.8; element = "Astral" }
        )
        composablePieces = @(
            [ordered]@{
                kind = "P01_TriggerAndGate"
                triggerGate = [ordered]@{ trigger = "OnHitDealt"; maxRecursionDepth = 1 }
            }
        )
        visual = [ordered]@{
            archetype = "AuraPulse"
            primaryColorHex = "#E879F9"
            secondaryColorHex = "#7E22CE"
            accentColorHex = "#FAE8FF"
            seed = 91004
            frameCount = 4
            scale = 1.0
            outlineColorHex = "#1E1B4B"
            frameDurationMs = 75
            sound = [ordered]@{ primarySfx = "AstralBeam"; pitchSemitones = -2; seed = 91004 }
            vfxAssetId = "vfx_yuta_rika_aura"
            anchorMode = "AttachedToActor"
            blendMode = "Additive"
            worldScaleTiles = 2.2
        }
        scope = "Tree"
    },
    [ordered]@{
        id = "porao_dado_d6"
        nameKey = "skill.porao_dado_d6.name"
        descriptionKey = "skill.porao_dado_d6.desc"
        powerSourceId = "astral_lexicon"
        grade = "Grade4"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 0
        requiresLineOfSight = $false
        cooldownMs = 25000
        castTimeMs = 0
        resourceCost = 0
        hpPercentCost = 0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "SpeedModifier"; scalingStat = "Focus"; potencyMultiplier = 1.05; element = "Astral"; durationMs = 1500 }
        )
        composablePieces = @()
        visual = [ordered]@{
            archetype = "RunicSeal"
            primaryColorHex = "#EF4444"
            secondaryColorHex = "#991B1B"
            accentColorHex = "#FFFFFF"
            seed = 91005
            frameCount = 4
            scale = 1.0
            outlineColorHex = "#1C1917"
            frameDurationMs = 75
            sound = [ordered]@{ primarySfx = "AstralBeam"; pitchSemitones = 5; seed = 91005 }
            vfxAssetId = "vfx_shu_cards_fan"
            anchorMode = "AttachedToActor"
            blendMode = "Additive"
            worldScaleTiles = 2.4
        }
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $false
            steps = @(
                [ordered]@{
                    kind = "PoraoRerollRelicD6"
                    durationMs = 450
                    vfxAssetId = "vfx_shu_cards_fan"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 2.4
                }
            )
        }
    }
)
$poraoSkillsPath = Join-Path $DataDir "skills\porao_relics_skills.json"
($poraoSkills | ConvertTo-Json -Depth 8) | Set-Content -Path $poraoSkillsPath -Encoding UTF8
Write-Host "Wrote $poraoSkillsPath"

# 4. Write data/customization/individualities/variants/porao_variants.json & add to catalog.json
$poraoVariant = @(
    [ordered]@{
        variantId = "var_porao_lagrimas_v1"
        individualityId = "ind_porao_lagrimas"
        nameKey = "var.var_porao_lagrimas_v1.name"
        playstyleArchetype = "RelicTearMarksman"
        playstyleSummaryKey = "var.var_porao_lagrimas_v1.summary"
        evolutionArcKey = "var.var_porao_lagrimas_v1.arc"
        isApproved = $true
        signatureMarkers = @("mk_tears", "mk_relics")
        nodes = @(
            [ordered]@{ nodeId="var_porao_lagrimas_v1_sk_1"; nameKey="skill.porao_lagrimas_base.name"; descriptionKey="skill.porao_lagrimas_base.desc"; kind="Passive"; stage="Early"; tier=1; requiredLevel=1; pointCost=1; parentNodeIds=@(); grantedSkillId="porao_lagrimas_base"; targetModifierTag="skill:porao_lagrimas_base|primary_unlock"; damageMultiplierBonus=0; cooldownReductionMs=0; producedMarkers=@("mk_tears") },
            [ordered]@{ nodeId="var_porao_lagrimas_v1_upg_1"; nameKey="node.var_porao_lagrimas_v1_upg_1.name"; descriptionKey="node.var_porao_lagrimas_v1_upg_1.desc"; kind="Modifier"; stage="Early"; tier=1; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_sk_1"); grantedSkillId=$null; targetModifierTag="skill:porao_lagrimas_base|effect_porao_tear_power"; damageMultiplierBonus=0.08; cooldownReductionMs=0; producedMarkers=@("mk_relics") },
            [ordered]@{ nodeId="var_porao_lagrimas_v1_sub_1"; nameKey="node.var_porao_lagrimas_v1_sub_1.name"; descriptionKey="node.var_porao_lagrimas_v1_sub_1.desc"; kind="Passive"; stage="Early"; tier=2; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_upg_1"); grantedSkillId=$null; targetModifierTag="skill:porao_lagrimas_base|subupgrade:var_porao_lagrimas_v1_upg_1|effect_crit_focus"; damageMultiplierBonus=0.06; cooldownReductionMs=0; producedMarkers=@() },

            [ordered]@{ nodeId="var_porao_lagrimas_v1_sk_2"; nameKey="skill.porao_sala_tesouro.name"; descriptionKey="skill.porao_sala_tesouro.desc"; kind="Active"; stage="Early"; tier=2; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_sk_1"); grantedSkillId="porao_sala_tesouro"; targetModifierTag="skill:porao_sala_tesouro|primary_unlock"; damageMultiplierBonus=0; cooldownReductionMs=0; producedMarkers=@("mk_relics") },
            [ordered]@{ nodeId="var_porao_lagrimas_v1_upg_2"; nameKey="node.var_porao_lagrimas_v1_upg_2.name"; descriptionKey="node.var_porao_lagrimas_v1_upg_2.desc"; kind="Modifier"; stage="Mid"; tier=2; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_sk_2"); grantedSkillId=$null; targetModifierTag="skill:porao_sala_tesouro|effect_porao_faster_gen"; damageMultiplierBonus=0; cooldownReductionMs=0; producedMarkers=@() },
            [ordered]@{ nodeId="var_porao_lagrimas_v1_sub_2"; nameKey="node.var_porao_lagrimas_v1_sub_2.name"; descriptionKey="node.var_porao_lagrimas_v1_sub_2.desc"; kind="Passive"; stage="Mid"; tier=3; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_upg_2"); grantedSkillId=$null; targetModifierTag="skill:porao_sala_tesouro|subupgrade:var_porao_lagrimas_v1_upg_2|effect_porao_better_quality"; damageMultiplierBonus=0; cooldownReductionMs=0; producedMarkers=@() },

            [ordered]@{ nodeId="var_porao_lagrimas_v1_sk_3"; nameKey="skill.porao_manto_transformacoes.name"; descriptionKey="skill.porao_manto_transformacoes.desc"; kind="Passive"; stage="Mid"; tier=3; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_sk_2"); grantedSkillId="porao_manto_transformacoes"; targetModifierTag="skill:porao_manto_transformacoes|primary_unlock"; damageMultiplierBonus=0; cooldownReductionMs=0; producedMarkers=@("mk_tears") },
            [ordered]@{ nodeId="var_porao_lagrimas_v1_upg_3"; nameKey="node.var_porao_lagrimas_v1_upg_3.name"; descriptionKey="node.var_porao_lagrimas_v1_upg_3.desc"; kind="Modifier"; stage="Mid"; tier=3; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_sk_3"); grantedSkillId=$null; targetModifierTag="skill:porao_manto_transformacoes|effect_shield_on_cast"; damageMultiplierBonus=0.04; cooldownReductionMs=2000; producedMarkers=@() },
            [ordered]@{ nodeId="var_porao_lagrimas_v1_sub_3"; nameKey="node.var_porao_lagrimas_v1_sub_3.name"; descriptionKey="node.var_porao_lagrimas_v1_sub_3.desc"; kind="Passive"; stage="Late"; tier=4; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_upg_3"); grantedSkillId=$null; targetModifierTag="skill:porao_manto_transformacoes|subupgrade:var_porao_lagrimas_v1_upg_3|effect_lifesteal"; damageMultiplierBonus=0.05; cooldownReductionMs=0; producedMarkers=@() },

            [ordered]@{ nodeId="var_porao_lagrimas_v1_sk_4"; nameKey="skill.porao_familiares.name"; descriptionKey="skill.porao_familiares.desc"; kind="Passive"; stage="Mid"; tier=4; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_sk_3"); grantedSkillId="porao_familiares"; targetModifierTag="skill:porao_familiares|primary_unlock"; damageMultiplierBonus=0; cooldownReductionMs=0; producedMarkers=@("mk_relics") },
            [ordered]@{ nodeId="var_porao_lagrimas_v1_upg_4"; nameKey="node.var_porao_lagrimas_v1_upg_4.name"; descriptionKey="node.var_porao_lagrimas_v1_upg_4.desc"; kind="Modifier"; stage="Late"; tier=4; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_sk_4"); grantedSkillId=$null; targetModifierTag="skill:porao_familiares|effect_aoe_amp"; damageMultiplierBonus=0.06; cooldownReductionMs=0; producedMarkers=@() },
            [ordered]@{ nodeId="var_porao_lagrimas_v1_sub_4"; nameKey="node.var_porao_lagrimas_v1_sub_4.name"; descriptionKey="node.var_porao_lagrimas_v1_sub_4.desc"; kind="Passive"; stage="Late"; tier=5; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_upg_4"); grantedSkillId=$null; targetModifierTag="skill:porao_familiares|subupgrade:var_porao_lagrimas_v1_upg_4|effect_speed_burst"; damageMultiplierBonus=0.05; cooldownReductionMs=0; producedMarkers=@() },

            [ordered]@{ nodeId="var_porao_lagrimas_v1_sk_5"; nameKey="skill.porao_dado_d6.name"; descriptionKey="skill.porao_dado_d6.desc"; kind="Active"; stage="Late"; tier=5; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_sk_4"); grantedSkillId="porao_dado_d6"; targetModifierTag="skill:porao_dado_d6|primary_unlock"; damageMultiplierBonus=0; cooldownReductionMs=0; producedMarkers=@("mk_relics") },
            [ordered]@{ nodeId="var_porao_lagrimas_v1_upg_5"; nameKey="node.var_porao_lagrimas_v1_upg_5.name"; descriptionKey="node.var_porao_lagrimas_v1_upg_5.desc"; kind="Modifier"; stage="Late"; tier=5; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_sk_5"); grantedSkillId=$null; targetModifierTag="skill:porao_dado_d6|effect_cdr"; damageMultiplierBonus=0; cooldownReductionMs=5000; producedMarkers=@() },
            [ordered]@{ nodeId="var_porao_lagrimas_v1_sub_5"; nameKey="node.var_porao_lagrimas_v1_sub_5.name"; descriptionKey="node.var_porao_lagrimas_v1_sub_5.desc"; kind="Keystone"; stage="Late"; tier=6; requiredLevel=1; pointCost=1; parentNodeIds=@("var_porao_lagrimas_v1_upg_5"); grantedSkillId=$null; targetModifierTag="skill:porao_dado_d6|subupgrade:var_porao_lagrimas_v1_upg_5|effect_porao_d6_double_roll"; damageMultiplierBonus=0; cooldownReductionMs=1000; producedMarkers=@() }
        )
        bridges = @(
            [ordered]@{
                bridgeId = "br_porao_tears_crit"
                nameKey = "node.var_porao_lagrimas_v1_sub_1.name"
                descriptionKey = "node.var_porao_lagrimas_v1_sub_1.desc"
                anchorNodeId = "var_porao_lagrimas_v1_sk_1"
                requiredLeftMarkers = @("mk_tears")
                requiredRightMarkers = @("mk_impact")
                emittedMarkers = @("mk_porao_tear_combo")
                internalCooldownMs = 1500
                maxChainDepth = 2
                comboBonusMultiplier = 1.20
                triggeredSkillId = $null
            },
            [ordered]@{
                bridgeId = "br_porao_relics_domain"
                nameKey = "node.var_porao_lagrimas_v1_sub_2.name"
                descriptionKey = "node.var_porao_lagrimas_v1_sub_2.desc"
                anchorNodeId = "var_porao_lagrimas_v1_sk_2"
                requiredLeftMarkers = @("mk_relics")
                requiredRightMarkers = @("mk_spatial")
                emittedMarkers = @("mk_porao_relic_combo")
                internalCooldownMs = 1500
                maxChainDepth = 2
                comboBonusMultiplier = 1.20
                triggeredSkillId = $null
            }
        )
    }
)
$poraoVarPath = Join-Path $DataDir "customization\individualities\variants\porao_variants.json"
(ConvertTo-Json -InputObject $poraoVariant -Depth 8) | Set-Content -Path $poraoVarPath -Encoding UTF8
Write-Host "Wrote $poraoVarPath"

# Add ind_porao_lagrimas to catalog.json if not present
$catPath = Join-Path $DataDir "customization\individualities\catalog.json"
$catList = [System.Collections.ArrayList]@((Get-Content -Path $catPath -Raw -Encoding UTF8 | ConvertFrom-Json))
if (-not ($catList | Where-Object { $_.id -eq "ind_porao_lagrimas" })) {
    [void]$catList.Add([ordered]@{
        id = "ind_porao_lagrimas"
        nameKey = "ind.porao_lagrimas.name"
        fantasySummaryKey = "ind.porao_lagrimas.desc"
        powerSourceId = "astral_lexicon"
        rollWeight = 1
        variantIds = @("var_porao_lagrimas_v1")
    })
    ($catList | ConvertTo-Json -Depth 6) | Set-Content -Path $catPath -Encoding UTF8
    Write-Host "Added ind_porao_lagrimas to $catPath"
}

# 5. Download original 32x32 TBoI item sprites from bindingofisaacrebirth.wiki.gg via MediaWiki api.php (with crisp procedural fallback if any fail)
Add-Type -AssemblyName System.Drawing

function New-FallbackRelicPng([string]$outPath, [string]$hexColor, [int]$seed, [int]$quality, [bool]$isGlitch) {
    $bmp = New-Object System.Drawing.Bitmap(32, 32, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    $baseCol = [System.Drawing.ColorTranslator]::FromHtml($hexColor)
    $darkCol = [System.Drawing.Color]::FromArgb(255, [Math]::Max(12, [int]($baseCol.R * 0.35)), [Math]::Max(12, [int]($baseCol.G * 0.35)), [Math]::Max(12, [int]($baseCol.B * 0.35)))
    $hiCol = [System.Drawing.Color]::FromArgb(255, [Math]::Min(255, $baseCol.R + 70), [Math]::Min(255, $baseCol.G + 70), [Math]::Min(255, $baseCol.B + 70))
    $outline = [System.Drawing.Color]::FromArgb(255, 18, 16, 22)

    $rng = New-Object System.Random($seed * 997 + 13)
    $shape = $seed % 5
    for ($y = 4; $y -lt 28; $y++) {
        for ($x = 4; $x -lt 28; $x++) {
            $dx = ($x - 15.5) / 10.5
            $dy = ($y - 15.5) / 10.5
            $d = [Math]::Sqrt($dx * $dx + $dy * $dy)
            $inside = switch ($shape) {
                0 { $d -le 0.92 }
                1 { ([Math]::Abs($dx) + [Math]::Abs($dy)) -le 1.05 }
                2 { ($dy -gt -0.85 -and $dy -lt 0.90) -and ([Math]::Abs($dx) -le (0.35 + ($dy + 0.85) * 0.45)) }
                3 { ([Math]::Abs($dx) -le 0.78 -and [Math]::Abs($dy) -le 0.78) }
                default { ($d -le 0.96) -and ($d -ge 0.42 -or ([Math]::Abs($dx) -le 0.25)) }
            }
            if ($inside) {
                if ($isGlitch -and ($rng.Next(0, 4) -eq 0)) {
                    $bmp.SetPixel($x, $y, [System.Drawing.Color]::FromArgb(255, $rng.Next(60, 255), $rng.Next(60, 255), $rng.Next(60, 255)))
                } elseif ($dx + $dy -lt -0.45) {
                    $bmp.SetPixel($x, $y, $hiCol)
                } elseif ($dx + $dy -gt 0.45) {
                    $bmp.SetPixel($x, $y, $darkCol)
                } else {
                    $bmp.SetPixel($x, $y, $baseCol)
                }
            }
        }
    }
    # Crisp 1px dark outline
    $clone = $bmp.Clone()
    for ($y = 1; $y -lt 31; $y++) {
        for ($x = 1; $x -lt 31; $x++) {
            if ($clone.GetPixel($x, $y).A -eq 0) {
                if ($clone.GetPixel($x - 1, $y).A -gt 0 -or $clone.GetPixel($x + 1, $y).A -gt 0 -or $clone.GetPixel($x, $y - 1).A -gt 0 -or $clone.GetPixel($x, $y + 1).A -gt 0) {
                    $bmp.SetPixel($x, $y, $outline)
                }
            }
        }
    }
    $clone.Dispose()
    $g.Dispose()
    $bmp.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

$downloaded = 0
$fallbacks = 0
$missingWiki = @()

if (-not $SkipSpriteDownload) {
    $headers = @{ "User-Agent" = "SlopiaGameSpriteFetcher/1.0 (local dev)" }
    $urlByTitle = @{}
    for ($i = 0; $i -lt $Relics.Count; $i += 25) {
        $batch = $Relics[$i..([Math]::Min($Relics.Count - 1, $i + 24))]
        $titlesParam = ($batch | ForEach-Object { [Uri]::EscapeDataString($_.wikiTitle) }) -join "|"
        $apiUrl = "https://bindingofisaacrebirth.wiki.gg/api.php?action=query&titles=$titlesParam&prop=imageinfo&iiprop=url&format=json"
        try {
            $resp = Invoke-RestMethod -Uri $apiUrl -Headers $headers -TimeoutSec 25
            $normMap = @{}
            if ($resp.query.normalized) {
                foreach ($n in $resp.query.normalized) { $normMap[$n.to] = $n.from }
            }
            foreach ($p in $resp.query.pages.PSObject.Properties) {
                $pg = $p.Value
                if ($pg.imageinfo -and $pg.imageinfo.Count -gt 0 -and $pg.imageinfo[0].url) {
                    $t = $pg.title
                    $urlByTitle[$t] = $pg.imageinfo[0].url
                    if ($normMap.ContainsKey($t)) { $urlByTitle[$normMap[$t]] = $pg.imageinfo[0].url }
                }
            }
        } catch {
            Write-Warning "Wiki API batch $i failed: $($_.Exception.Message)"
        }
    }

    foreach ($r in $Relics) {
        $outPath = Join-Path $RelicsDir $r.spriteFile
        $altTitle = $r.wikiTitle -replace "_", " "
        $imgUrl = if ($urlByTitle.ContainsKey($r.wikiTitle)) { $urlByTitle[$r.wikiTitle] } elseif ($urlByTitle.ContainsKey($altTitle)) { $urlByTitle[$altTitle] } else { $null }
        if ($imgUrl) {
            try {
                Invoke-WebRequest -Uri $imgUrl -Headers $headers -OutFile $outPath -TimeoutSec 20
                if ((Get-Item $outPath).Length -gt 80) {
                    $downloaded++
                    continue
                }
            } catch {
                Write-Warning "Download failed for $($r.id) ($imgUrl): $($_.Exception.Message)"
            }
        }
        $missingWiki += "$($r.id): $($r.wikiTitle)"
        New-FallbackRelicPng -outPath $outPath -hexColor $r.tearColorHex -seed ([int]($r.id.Substring(6))) -quality $r.quality -isGlitch $r.isTmTrainer
        $fallbacks++
    }
} else {
    foreach ($r in $Relics) {
        $outPath = Join-Path $RelicsDir $r.spriteFile
        if (-not (Test-Path $outPath)) {
            New-FallbackRelicPng -outPath $outPath -hexColor $r.tearColorHex -seed ([int]($r.id.Substring(6))) -quality $r.quality -isGlitch $r.isTmTrainer
            $fallbacks++
        }
    }
}

Write-Host "Sprites complete! DownloadedOriginal=$downloaded | Fallback=$fallbacks"
if ($missingWiki.Count -gt 0) {
    Write-Host "Missing wiki titles ($($missingWiki.Count)):"
    $missingWiki | ForEach-Object { Write-Host "  $_" }
}
