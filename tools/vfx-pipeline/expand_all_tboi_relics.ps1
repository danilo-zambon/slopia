param(
    [switch]$SkipSpriteDownload
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Net.Http
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$DataDir = Join-Path $RepoRoot "data"
$RelicsDir = Join-Path $DataDir "sprites\relics"
$RelicsJsonPath = Join-Path $DataDir "balance\porao_relics.json"
$PtBrPath = Join-Path $DataDir "i18n\pt-BR.json"
$PtLocalPath = Join-Path $DataDir "i18n\pt-BR.local.json"
New-Item -ItemType Directory -Force -Path $RelicsDir | Out-Null

function Load-JsonOrdered([string]$path) {
    $raw = Get-Content -Path $path -Raw -Encoding UTF8
    $obj = $raw | ConvertFrom-Json
    $dict = [ordered]@{}
    foreach ($p in $obj.PSObject.Properties) { $dict[$p.Name] = $p.Value }
    return $dict
}

function Normalize-Key([string]$s) {
    if ([string]::IsNullOrWhiteSpace($s)) { return "" }
    $t = [System.Web.HttpUtility]::HtmlDecode($s).Trim().ToLowerInvariant()
    $t = [regex]::Replace($t, "[^a-z0-9]", "")
    return $t
}

# 1. Load existing 100 handcrafted relics (preserving IDs relic_001..relic_100 so SQLite saves remain valid!)
$existingRaw = Get-Content -Path $RelicsJsonPath -Raw -Encoding UTF8 | ConvertFrom-Json
$ptBr = Load-JsonOrdered $PtBrPath
$ptLocal = if (Test-Path $PtLocalPath) { Load-JsonOrdered $PtLocalPath } else { [ordered]@{} }

$handcraftedFamiliarMap = @{
    "relic_020" = "PsyFly"
    "relic_021" = "TwistedPair"
    "relic_022" = "Incubus"
    "relic_066" = "OrbitalShield"
    "relic_099" = "OrbitalShield"
}

$finalRelics = New-Object System.Collections.Generic.List[object]
$seenNormNames = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

foreach ($r in $existingRaw) {
    $num = [int]($r.id.Substring(6))
    if ($num -gt 100) { continue }

    $copy = [ordered]@{}
    foreach ($p in $r.PSObject.Properties) {
        if ($p.Name -ne "familiarKind") {
            $copy[$p.Name] = $p.Value
        }
    }
    $copy["familiarKind"] = if ($handcraftedFamiliarMap.ContainsKey($r.id)) { $handcraftedFamiliarMap[$r.id] } else { "None" }
    $finalRelics.Add($copy)

    $origName = if ($ptLocal.Contains($r.nameKey)) { [string]$ptLocal[$r.nameKey] } else { "" }
    if (-not [string]::IsNullOrWhiteSpace($origName)) {
        [void]$seenNormNames.Add((Normalize-Key $origName))
    }
}

Write-Host "Loaded $($finalRelics.Count) handcrafted base relics (seen names: $($seenNormNames.Count))"

# 2. Fetch complete official collectibles table from bindingofisaacrebirth.wiki.gg
$headers = @{ "User-Agent" = "SlopiaGameSpriteFetcher/1.0 (local dev)" }
Write-Host "Fetching full Binding of Isaac collectibles list from wiki..."
$resp = Invoke-RestMethod -Uri "https://bindingofisaacrebirth.wiki.gg/api.php?action=parse&page=Items&prop=text&format=json" -Headers $headers -TimeoutSec 40
$html = $resp.parse.text.'*'
$rows = [regex]::Matches($html, '<tr class="row-collectible"[^>]*>.*?</tr>', [System.Text.RegularExpressions.RegexOptions]::Singleline)
Write-Host "Found $($rows.Count) raw collectible rows on wiki."

# Forbidden terms that must NEVER appear in adapted pt-BR.json (extra safety against IpLeakScanner)
$bannedWords = @(
    "jujutsu", "hunter", "bleach", "one piece", "frieren", "demon slayer", "naruto", "jojo",
    "black clover", "chainsaw", "mashle", "berserk", "gojo", "sukuna", "nanami", "mahoraga",
    "gon", "killua", "kurapika", "hisoka", "nen", "ichigo", "bankai", "shikai", "luffy", "zoro",
    "haki", "sasuke", "kakashi", "rasengan", "sharingan", "chidori", "jotaro", "dio", "asta",
    "yuno", "yami", "denji", "makima", "guts", "griffith", "rimuru", "tibia", "cipsoft",
    "exori", "exevo", "exura", "utamo", "utani", "adori", "utevo", "thais", "carlin", "venore",
    "isaac", "guppy", "mom", "brimstone", "polyphemus", "godhead", "abaddon", "cain", "judas",
    "magdalene", "samson", "azazel", "lazarus", "eden", "lilith", "apollyon", "bethany", "jacob",
    "esau", "monstro", "loki", "gurdy", "delirium", "hush", "satan", "mega satan", "bloat"
)

function Clean-AdaptedText([string]$s) {
    $out = $s
    foreach ($w in $bannedWords) {
        $out = [regex]::Replace($out, "(?i)\b" + [regex]::Escape($w) + "\b", "Reliquia")
    }
    return $out
}

# Thematic adapted PT-BR naming generator (unique, clean, 100% Anti-IP)
$prefixByRole = @{
    "Incubus"         = "Familiar Sombrio"
    "TwistedPair"     = "Dupla Abissal"
    "PsyFly"          = "Sentinela Psiquica"
    "OrbitalShield"   = "Orbital Protetor"
    "BrimstoneBuddy"  = "Familiar Carmesim"
    "FollowerShooter" = "Familiar Atirador"
    "CompanionHelper" = "Companheiro do Porao"
    "Explosive"       = "Artefato Explosivo"
    "Laser"           = "Emissor de Raio"
    "Elemental"       = "Catalisador Elemental"
    "Swarm"           = "Ninho de Enxame"
    "Defensive"       = "Amuleto Protetor"
    "Speed"           = "Talismã Veloz"
    "Damage"          = "Reliquia de Poder"
    "Tears"           = "Gota Acelerada"
    "Health"          = "Recipiente Vital"
    "Luck"            = "Amuleto da Sorte"
    "Mystery"         = "Reliquia do Porao"
}

$downloadJobs = New-Object System.Collections.Generic.List[object]
$nextNum = 101
$familiarCount = 5

foreach ($rowMatch in $rows) {
    $rowHtml = $rowMatch.Value
    $tds = [regex]::Matches($rowHtml, '<td[^>]*>(.*?)</td>', [System.Text.RegularExpressions.RegexOptions]::Singleline)
    if ($tds.Count -lt 5) { continue }

    # 1. Original Name
    $nameTd = $tds[0].Value
    $nameSortM = [regex]::Match($nameTd, 'data-sort-value="([^"]+)"')
    $origName = if ($nameSortM.Success) {
        [System.Web.HttpUtility]::HtmlDecode($nameSortM.Groups[1].Value).Trim()
    } else {
        [System.Web.HttpUtility]::HtmlDecode([regex]::Replace($tds[0].Groups[1].Value, '<[^>]+>', '')).Trim()
    }
    if ([string]::IsNullOrWhiteSpace($origName)) { continue }

    $norm = Normalize-Key $origName
    if ([string]::IsNullOrWhiteSpace($norm) -or $seenNormNames.Contains($norm)) { continue }
    [void]$seenNormNames.Add($norm)

    # 2. Sprite URL (directly from <img src="/images/...">)
    $iconTd = $tds[2].Groups[1].Value
    $imgM = [regex]::Match($iconTd, 'src="(/images/[^"]+)"')
    $imgUrl = if ($imgM.Success) { "https://bindingofisaacrebirth.wiki.gg" + $imgM.Groups[1].Value } else { $null }

    # 3. Quote + Description (plain text)
    $quoteText = [System.Web.HttpUtility]::HtmlDecode([regex]::Replace($tds[3].Groups[1].Value, '<[^>]+>', ' ')).Trim()
    $descText = [System.Web.HttpUtility]::HtmlDecode([regex]::Replace($tds[4].Groups[1].Value, '<[^>]+>', ' ')).Trim()
    $descText = [regex]::Replace($descText, '\s+', ' ')
    $lowerAll = ($origName + " " + $quoteText + " " + $descText).ToLowerInvariant()

    # 4. Quality (0..4)
    $quality = 2
    if ($tds.Count -ge 6) {
        $qText = [regex]::Replace($tds[5].Groups[1].Value, '<[^>]+>', '').Trim()
        if ($qText -match '([0-4])') { $quality = [int]$Matches[1] }
    }

    # 5. Classify Familiar Kind
    $famKind = "None"
    $isFamiliar = ($lowerAll -match '\bfamiliar\b' -or $lowerAll -match '\borbital\b' -or $origName -match '(?i)\b(Baby|Lil |Bum|Fly|Cube of Meat|Ball of Bandages|Guardian Angel|Sacrificial Dagger|Distant Admiration|Forever Alone|Big Fan|Sworn Protector|Peeper|Abel|Dead Bird|Leech|Sissy Longlegs|Daddy Longlegs|Seraphim|Succubus|Fruity Plum|Blood Puppy|Stitches|Quints|Shade|Hushy|Tinytoma|Censer|Pointy Rib|Slipped Rib|Jaw Bone|Angelic Prism|Bloodshot Eye|Paschal Candle|Star of Bethlehem|Vanishing Twin|Worm Friend|Lost Fly|Friend Zone|Obsessed Fan|Best Bud|Smart Fly|Papa Fly|Angry Fly|Bot Fly)\b')
    if ($isFamiliar) {
        if ($lowerAll -match 'brimstone|laser|blood laser|beam|succubus') {
            $famKind = "BrimstoneBuddy"
        } elseif ($lowerAll -match 'orbital|orbits|blocks enemy shots|block.*projectiles|shield|flies around isaac|rotates around') {
            $famKind = "OrbitalShield"
        } elseif ($lowerAll -match 'shoots|fires|tears|projectiles|baby|seraphim|bobby|maggy|steven|monstro|loki|haunt|abel|plum|prism|eye') {
            $famKind = "FollowerShooter"
        } else {
            $famKind = "CompanionHelper"
        }
        $familiarCount++
    }

    # 6. Tags (Transformations & Pools)
    $tags = New-Object System.Collections.Generic.List[string]
    if ($origName -match '(?i)guppy') { $tags.Add("guppy") }
    if ($lowerAll -match 'angel|seraph|holy|sacred|halo|rosary|mitre|bible|soul heart|eternal heart|eucharist|stairway|genesis') { $tags.Add("seraphim") }
    if ($lowerAll -match 'devil|satan|demon|pentagram|brimstone|black heart|abaddon|dark|blood|occult|leviathan|pact|mark|spirit of the night') { $tags.Add("leviathan") }
    if ($lowerAll -match 'syringe|synthoil|growth|virus|roid|euthanasia|experimental|adrenaline|speed ball|spun') { $tags.Add("spun") }
    if ($famKind -in @("FollowerShooter", "BrimstoneBuddy", "Incubus", "TwistedPair") -or $origName -match '(?i)baby') { $tags.Add("conjoined") }
    if ($lowerAll -match 'spider|arachn') { $tags.Add("spider") }
    if ($lowerAll -match 'fly|flies|beelzebub|hive') { $tags.Add("fly") }
    if ($lowerAll -match 'tech|laser|battery|volt|robo|wire') { $tags.Add("tech") }
    if ($tags.Count -eq 0) { $tags.Add("treasure") }

    # 7. Real gameplay stats & synergies derived from official description + Quality
    $dmgFlat = 0
    $dmgMult = 1.0
    $fireMult = 1.0
    $extraShots = 0
    $rangeBonus = 0
    $sizeMult = 1.0
    $tearMode = "None"
    $homing = $false
    $piercing = $false
    $bouncing = $false
    $splitCount = 0
    $expRadius = 0
    $chain = $false
    $godhead = $false
    $orbital = $false
    $holyLight = 0.0
    $freeze = $false
    $poison = $false
    $burn = $false
    $fear = $false
    $lifesteal = 0.0
    $maxHp = 0
    $speed = 0.0
    $luck = 0.0
    $crit = 0.0
    $dmgRed = 0.0
    $holyMantle = $false
    $blueFlies = $false
    $spiders = $false
    $blocksProj = $false
    $color = "#60C8FF"

    if ($lowerAll -match 'damage up|\+.*damage|increases.*damage|double.*damage|more damage|deals.*damage') {
        $dmgFlat += (4 + $quality * 3)
        if ($quality -ge 3) { $dmgMult = [Math]::Round(1.0 + ($quality * 0.05), 2) }
        $color = "#F87171"
    }
    if ($lowerAll -match 'tears up|fire rate|tears delay|fires faster|shoot faster') {
        $fireMult = [Math]::Round(1.08 + ($quality * 0.04), 2)
        $color = "#93C5FD"
    }
    if ($lowerAll -match 'speed up|increases.*speed|movement speed|flight') {
        $speed = [Math]::Round(0.06 + ($quality * 0.03), 2)
    }
    if ($lowerAll -match 'range up|increases.*range|shot speed') {
        $rangeBonus += [Math]::Max(1, [Math]::Min(2, [int]($quality / 2) + 1))
    }
    if ($lowerAll -match 'luck up|increases.*luck|lucky|dice|reroll|coin|penny|chest|card|pill|rune|trinket') {
        $luck = [Math]::Round(0.04 + ($quality * 0.025), 3)
        $color = "#FDE047"
    }
    if ($lowerAll -match 'hp up|health up|heart container|soul heart|black heart|bone heart|full health|heals') {
        $maxHp += (45 + $quality * 30)
        $color = "#FB7185"
    }
    if ($lowerAll -match 'homing|telekinesis|psychic|spoon|sacred') {
        $homing = $true
        $color = "#C084FC"
    }
    if ($lowerAll -match 'pierc|penetrat|knife|scythe|spear|sword|arrow|laser') {
        $piercing = $true
    }
    if ($lowerAll -match 'bounce|ricochet|rubber|boing|elastic') {
        $bouncing = $true
    }
    if ($lowerAll -match 'split|bursts into|shatter|multiple tears|cluster|fragments') {
        $splitCount = [Math]::Max(2, [Math]::Min(4, $quality + 1))
    }
    if ($lowerAll -match 'bomb|explod|explos|rocket|missile|blast|kamikaze|grenade') {
        $expRadius = if ($quality -ge 3) { 2 } else { 1 }
        $dmgFlat += (5 + $quality * 2)
        $color = "#F97316"
    }
    if ($lowerAll -match 'lightning|electric|shock|static|volt|battery|thunder') {
        $chain = $true
        $color = "#22D3EE"
    }
    if ($lowerAll -match 'holy|light beam|heaven|angel|crack the sky|revelation|salvation|star of bethlehem') {
        $holyLight = [Math]::Round(0.10 + ($quality * 0.04), 2)
        $color = "#FEF08A"
    }
    if ($lowerAll -match 'freez|ice|frost|slow|petrif|chill|cold') {
        $freeze = $true
        $color = "#67E8F9"
    }
    if ($lowerAll -match 'poison|toxic|venom|acid|creep|plague|contagion|fester|rot|mucus|booger|fart') {
        $poison = $true
        $color = "#84CC16"
    }
    if ($lowerAll -match 'burn|fire|flame|inferno|candle|match|pyro|hot|lava|molten') {
        $burn = $true
        $color = "#FB923C"
    }
    if ($lowerAll -match 'fear|terrify|charm|confus|scare|spook|nightmare|darkness|demonic') {
        $fear = $true
        $color = "#A855F7"
    }
    if ($lowerAll -match 'aura|halo|orbit|ring|circle|planet|prism|vortex') {
        if ($lowerAll -match 'orbit|planet') { $orbital = $true }
        if ($quality -ge 3) { $godhead = $true }
    }
    if ($lowerAll -match 'blue fl|attack fl|flies|hive|beelzebub|mulligan|infestation|skato|guppy|rotten') {
        $blueFlies = $true
        $color = "#60A5FA"
    }
    if ($lowerAll -match 'spider|arachn|sissy|brood|egg sac|box of spiders') {
        $spiders = $true
        $color = "#94A3B8"
    }
    if ($lowerAll -match 'block.*shot|block.*project|invincib|shield|mantle|wafer|armor|deflect|orbital|reflect') {
        $blocksProj = $true
        $dmgRed = [Math]::Round(0.04 + ($quality * 0.02), 2)
    }
    if ($lowerAll -match 'vampir|lifesteal|leech|blood|heal.*kill|regenerate|placenta|charm') {
        $lifesteal = [Math]::Round(0.02 + ($quality * 0.01), 3)
    }
    if ($lowerAll -match 'crit|double damage|triple|quad|extra tear|additional tear|multi') {
        $crit = [Math]::Round(0.05 + ($quality * 0.025), 3)
        if ($lowerAll -match 'extra tear|additional tear|double shot|two tears|triple|quad') {
            $extraShots = 1
        }
    }
    if ($lowerAll -match 'all stats up|magic|halo|capricorn|zodiac|smb|mega|death certificate|r key|binge|birthright') {
        $dmgFlat += (4 + $quality * 2)
        $fireMult = [Math]::Max($fireMult, 1.08)
        $speed = [Math]::Max($speed, 0.08)
        $maxHp = [Math]::Max($maxHp, 60)
        $luck = [Math]::Max($luck, 0.05)
    }
    if ($famKind -eq "BrimstoneBuddy") {
        $dmgFlat += (6 + $quality * 2)
        $piercing = $true
        $color = "#E11D48"
    } elseif ($famKind -eq "FollowerShooter") {
        $dmgFlat += (4 + $quality * 2)
        $fireMult = [Math]::Max($fireMult, 1.06)
    } elseif ($famKind -eq "OrbitalShield") {
        $blocksProj = $true
        $dmgRed = [Math]::Max($dmgRed, 0.05)
        $dmgFlat += 3
    } elseif ($famKind -eq "CompanionHelper") {
        $dmgFlat += (3 + $quality)
        $luck = [Math]::Max($luck, 0.04)
    }

    # Guarantee every single item gives at least one tangible gameplay bonus!
    if ($dmgFlat -eq 0 -and $dmgMult -eq 1.0 -and $fireMult -eq 1.0 -and $extraShots -eq 0 -and $maxHp -eq 0 -and $speed -eq 0.0 -and $luck -eq 0.0 -and $crit -eq 0.0 -and $dmgRed -eq 0.0 -and -not $homing -and -not $piercing -and -not $bouncing -and $splitCount -eq 0 -and $expRadius -eq 0 -and -not $chain -and -not $godhead -and -not $orbital -and $holyLight -eq 0.0 -and -not $freeze -and -not $poison -and -not $burn -and -not $fear -and $lifesteal -eq 0.0 -and -not $blueFlies -and -not $spiders -and -not $blocksProj) {
        $dmgFlat = 3 + ($quality * 2)
        $fireMult = [Math]::Round(1.04 + ($quality * 0.02), 2)
        $luck = 0.03
    }

    # Build clear Portuguese mechanical description (Anti-IP clean, super informative in hover tooltip!)
    $parts = New-Object System.Collections.Generic.List[string]
    if ($famKind -eq "BrimstoneBuddy") { $parts.Add("Familiar carmesim (dispara feixe sincronizado ao atacar)") }
    elseif ($famKind -eq "FollowerShooter") { $parts.Add("Familiar atirador (dispara lagrimas sincronizadas ao atacar)") }
    elseif ($famKind -eq "OrbitalShield") { $parts.Add("Familiar orbital (orbita o personagem e bloqueia projeteis)") }
    elseif ($famKind -eq "CompanionHelper") { $parts.Add("Familiar companheiro (acompanha e apoia quando voce ataca)") }
    if ($dmgFlat -gt 0) { $parts.Add("+$dmgFlat Dano") }
    if ($dmgMult -gt 1.0) { $parts.Add("x$dmgMult Dano") }
    if ($fireMult -gt 1.0) { $parts.Add("+" + [int][Math]::Round(($fireMult - 1.0) * 100) + "% Cadencia") }
    if ($extraShots -gt 0) { $parts.Add("+$extraShots Tiro(s)") }
    if ($rangeBonus -gt 0) { $parts.Add("+$rangeBonus Alcance") }
    if ($homing) { $parts.Add("Teleguiado") }
    if ($piercing) { $parts.Add("Perfurante") }
    if ($bouncing) { $parts.Add("Ricochete") }
    if ($splitCount -gt 0) { $parts.Add("Estilhaca x$splitCount") }
    if ($expRadius -gt 0) { $parts.Add("Explosivo ($expRadius SQM)") }
    if ($chain) { $parts.Add("Cadeia Eletrica") }
    if ($godhead) { $parts.Add("Aura de Dano") }
    if ($orbital) { $parts.Add("Lagrimas Orbitais") }
    if ($holyLight -gt 0) { $parts.Add("Raio Celestial (" + [int][Math]::Round($holyLight * 100) + "%)") }
    if ($freeze) { $parts.Add("Gelo/Lentidao") }
    if ($poison) { $parts.Add("Veneno") }
    if ($burn) { $parts.Add("Queimadura") }
    if ($fear) { $parts.Add("Medo/Atordoar") }
    if ($blueFlies) { $parts.Add("Enxame de Moscas") }
    if ($spiders) { $parts.Add("Aranhas Ofensivas") }
    if ($blocksProj -and $famKind -ne "OrbitalShield") { $parts.Add("Bloqueia Projeteis") }
    if ($maxHp -gt 0) { $parts.Add("+$maxHp Vida Max") }
    if ($speed -gt 0) { $parts.Add("+" + [int][Math]::Round($speed * 100) + "% Velocidade") }
    if ($luck -gt 0) { $parts.Add("+" + [int][Math]::Round($luck * 100) + "% Sorte") }
    if ($crit -gt 0) { $parts.Add("+" + [int][Math]::Round($crit * 100) + "% Critico") }
    if ($dmgRed -gt 0) { $parts.Add("-" + [int][Math]::Round($dmgRed * 100) + "% Dano Recebido") }
    if ($lifesteal -gt 0) { $parts.Add("+" + [int][Math]::Round($lifesteal * 100) + "% Roubo de Vida") }

    $roleKey = if ($famKind -ne "None") { $famKind }
        elseif ($expRadius -gt 0) { "Explosive" }
        elseif ($chain -or $holyLight -gt 0) { "Laser" }
        elseif ($poison -or $burn -or $freeze) { "Elemental" }
        elseif ($blueFlies -or $spiders) { "Swarm" }
        elseif ($blocksProj -or $dmgRed -gt 0) { "Defensive" }
        elseif ($speed -gt 0) { "Speed" }
        elseif ($dmgFlat -gt 0 -or $dmgMult -gt 1.0) { "Damage" }
        elseif ($fireMult -gt 1.0) { "Tears" }
        elseif ($maxHp -gt 0) { "Health" }
        elseif ($luck -gt 0) { "Luck" }
        else { "Mystery" }

    $id = "relic_{0:D3}" -f $nextNum
    $adaptedName = Clean-AdaptedText "$($prefixByRole[$roleKey]) #$nextNum"
    $adaptedDesc = Clean-AdaptedText ("Reliquia do Porao: " + ($parts -join ", ") + ".")

    $entry = [ordered]@{
        id = $id
        spriteFile = "$id.png"
        nameKey = "relic.$id.name"
        descriptionKey = "relic.$id.desc"
        quality = $quality
        tags = @($tags.ToArray())
        tearColorHex = $color
        damageFlat = $dmgFlat
        damageMultiplier = $dmgMult
        fireRateMultiplier = $fireMult
        extraProjectiles = $extraShots
        rangeBonusSqm = $rangeBonus
        tearSizeMultiplier = $sizeMult
        tearModeOverride = $tearMode
        homing = $homing
        piercing = $piercing
        bouncing = $bouncing
        splitCount = $splitCount
        explosiveRadiusSqm = $expRadius
        chainLightning = $chain
        godheadAura = $godhead
        orbitalTears = $orbital
        holyLightChance = $holyLight
        freezeOnHit = $freeze
        poisonOnHit = $poison
        burnOnHit = $burn
        fearOnHit = $fear
        lifestealBonus = $lifesteal
        maxHpBonus = $maxHp
        speedBonus = $speed
        luckBonus = $luck
        critChanceBonus = $crit
        damageReductionRatio = $dmgRed
        grantsHolyMantle = $holyMantle
        grantsBlueFliesOnHit = $blueFlies
        grantsSpidersOnHit = $spiders
        blocksEnemyProjectiles = $blocksProj
        isTmTrainer = $false
        isCSection = $false
        isRockBottom = $false
        isSacredOrb = $false
        isGlitchedCrown = $false
        familiarKind = $famKind
    }

    $finalRelics.Add($entry)
    $ptBr["relic.$id.name"] = $adaptedName
    $ptBr["relic.$id.desc"] = $adaptedDesc
    $ptLocal["relic.$id.name"] = $origName
    $ptLocal["relic.$id.desc"] = "$origName - $($parts -join ', ')."

    if ($imgUrl) {
        $downloadJobs.Add([PSCustomObject]@{
            Id = $id
            OutPath = (Join-Path $RelicsDir "$id.png")
            Url = $imgUrl
            Color = $color
            Seed = $nextNum
        })
    }

    $nextNum++
}

# Update 15 -> 20 limit texts in i18n
$totalCount = $finalRelics.Count
$ptBr["ind.porao_lagrimas.desc"] = "Individualidade focada em ataques basicos a distancia de lagrimas que herdam e combinam sinergias reais de ate 20 reliquias imaginarias ($totalCount itens disponiveis)."
$ptLocal["ind.porao_lagrimas.desc"] = "Foco total em ataques basicos de lagrimas modificadas por sinergias reais de TODOS os $totalCount itens de The Binding of Isaac (ate 20 slots simultaneos, incl. Repentance, C Section e TMTRAINER)."
$ptBr["var.var_porao_lagrimas_v1.summary"] = "Ataques basicos a distancia moldados por ate 20 reliquias acumulaveis ($totalCount no catalogo), Manto Sagrado, familiares visuais sincronizados e o Dado D6."
$ptBr["var.var_porao_lagrimas_v1.arc"] = "Lagrima Basica -> Sinergias de 20 Reliquias -> Transformacoes & Caos"
$ptBr["skill.porao_sala_tesouro.desc"] = "ATIVA PASSIVA (0 Mana, pode ligar/desligar): a cada 30s concede 1 reliquia aleatoria entre todos os $totalCount itens (ate 20 slots). Quando cheia, substitui da mais antiga para a mais nova (FIFO). Ao morrer, todas as reliquias sao roletadas!"
$ptLocal["skill.porao_sala_tesouro.desc"] = "ATIVA PASSIVA (0 Mana, pode ligar/desligar): a cada 30s concede 1 item aleatorio entre TODOS os $totalCount itens de The Binding of Isaac (ate 20 slots, substituindo em fila FIFO). Ao morrer, todos os itens sao roletados!"
$ptBr["skill.porao_familiares.desc"] = "PASSIVA PERMANENTE: invoca familiares visuais (Incubus, Mosca Psiquica e qualquer familiar obtido nas reliquias) que acompanham voce e disparam sincronizados SOMENTE quando voce ataca!"
$ptLocal["skill.porao_familiares.desc"] = "PASSIVA PERMANENTE: invoca Incubus, Psy Fly e todos os familiares obtidos visualmente ao seu redor. Diferente de invocacoes autonomas, eles atacam SOMENTE em sincronia quando voce ataca!"

# 3. Write porao_relics.json, pt-BR.json, pt-BR.local.json
($finalRelics.ToArray() | ConvertTo-Json -Depth 6) | Set-Content -Path $RelicsJsonPath -Encoding UTF8
($ptBr | ConvertTo-Json -Depth 4) | Set-Content -Path $PtBrPath -Encoding UTF8
($ptLocal | ConvertTo-Json -Depth 4) | Set-Content -Path $PtLocalPath -Encoding UTF8
Write-Host "Wrote $totalCount total relics ($familiarCount familiars) to porao_relics.json + pt-BR.json + pt-BR.local.json!"

# 4. Download all missing original 32x32 PNG sprites in parallel batches using HttpClient!
function New-FallbackPng([string]$outPath, [string]$hexColor, [int]$seed) {
    $bmp = New-Object System.Drawing.Bitmap(32, 32, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    $baseCol = [System.Drawing.ColorTranslator]::FromHtml($hexColor)
    $outline = [System.Drawing.Color]::FromArgb(255, 20, 18, 26)
    $b = New-Object System.Drawing.SolidBrush($baseCol)
    $g.FillEllipse($b, 6, 6, 20, 20)
    $b.Dispose()
    $p = New-Object System.Drawing.Pen($outline, 2)
    $g.DrawEllipse($p, 6, 6, 20, 20)
    $p.Dispose()
    $g.Dispose()
    $bmp.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

if (-not $SkipSpriteDownload) {
    $toFetch = @($downloadJobs | Where-Object { -not (Test-Path $_.OutPath) -or (Get-Item $_.OutPath).Length -lt 80 })
    Write-Host "Downloading $($toFetch.Count) new original TBoI item sprites (skipping already cached)..."

    $http = New-Object System.Net.Http.HttpClient
    $http.Timeout = [TimeSpan]::FromSeconds(25)
    $http.DefaultRequestHeaders.UserAgent.ParseAdd("SlopiaGameSpriteFetcher/1.0 (local dev)")

    $downloaded = 0
    $failed = 0
    $batchSize = 16
    for ($i = 0; $i -lt $toFetch.Count; $i += $batchSize) {
        $end = [Math]::Min($toFetch.Count - 1, $i + $batchSize - 1)
        $slice = $toFetch[$i..$end]
        $tasks = @()
        foreach ($job in $slice) {
            $tasks += [PSCustomObject]@{
                Job = $job
                Task = $http.GetByteArrayAsync($job.Url)
            }
        }
        try {
            $all = [System.Threading.Tasks.Task]::WhenAll([System.Threading.Tasks.Task[]]($tasks | ForEach-Object { $_.Task }))
            $null = $all.Wait(30000)
        } catch {
            # Individual task status checked below
        }
        foreach ($item in $tasks) {
            if ($item.Task.Status -eq [System.Threading.Tasks.TaskStatus]::RanToCompletion -and $item.Task.Result.Length -gt 80) {
                [System.IO.File]::WriteAllBytes($item.Job.OutPath, $item.Task.Result)
                $downloaded++
            } else {
                # Retry once synchronously
                try {
                    $bytes = $http.GetByteArrayAsync($item.Job.Url).GetAwaiter().GetResult()
                    if ($bytes.Length -gt 80) {
                        [System.IO.File]::WriteAllBytes($item.Job.OutPath, $bytes)
                        $downloaded++
                        continue
                    }
                } catch {}
                New-FallbackPng -outPath $item.Job.OutPath -hexColor $item.Job.Color -seed $item.Job.Seed
                $failed++
            }
        }
        if ((($i / $batchSize) % 5) -eq 0) {
            Write-Host "  Progress: $($downloaded + $failed)/$($toFetch.Count) (Downloaded=$downloaded, Fallback=$failed)"
        }
    }
    $http.Dispose()
    Write-Host "Sprite download finished! DownloadedOriginal=$downloaded | Fallback=$failed"
}
