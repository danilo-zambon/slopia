Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function New-Visual {
    param(
        [string]$Arch, [string]$C1, [string]$C2, [string]$C3, [int]$Seed,
        [string]$AssetId, [object]$SecAssetId = $null,
        [string]$Anchor = "CenterpieceWorld", [string]$Blend = "Additive",
        [double]$WorldScale = 2.4, [int]$ShakePx = 0, [int]$ShakeMs = 0,
        [string]$Sfx = "AstralBeam", [object]$LayerSfx = $null, [int]$FrameDurMs = 70
    )
    $snd = [ordered]@{ primarySfx = $Sfx; pitchSemitones = 0; seed = $Seed }
    if (-not [string]::IsNullOrWhiteSpace($LayerSfx)) { $snd["layerSfx"] = [string]$LayerSfx }
    $v = [ordered]@{
        archetype = $Arch
        primaryColorHex = $C1
        secondaryColorHex = $C2
        accentColorHex = $C3
        seed = $Seed
        frameCount = 4
        scale = 1.15
        outlineColorHex = "#14101C"
        frameDurationMs = $FrameDurMs
        cameraShakePx = $ShakePx
        cameraShakeDurationMs = $ShakeMs
        sound = $snd
        vfxAssetId = $AssetId
        anchorMode = $Anchor
        blendMode = $Blend
        worldScaleTiles = $WorldScale
    }
    if (-not [string]::IsNullOrWhiteSpace($SecAssetId)) { $v["secondaryVfxAssetId"] = [string]$SecAssetId }
    return $v
}

function As-JsonList([string[]]$items) {
    $l = New-Object 'System.Collections.Generic.List[string]'
    if ($null -ne $items) {
        foreach ($it in $items) { if (-not [string]::IsNullOrEmpty($it)) { $l.Add($it) } }
    }
    return ,$l.ToArray()
}

# ==============================================================================
# 1. WAVE 2 ULTRA-FAITHFUL ANIME SKILLS (24 Skills — 6 New Individualities)
# Seeds: 90023..90046 (100% unique visual fingerprints!)
# Sustained Toggles ONLY on: escarlate_tempo_imperador, abissal_massa_devoradora, espelho_manifestacao_guardia
# ==============================================================================
$wave2Skills = @(
    # --- 1. ACERVO ESPIRITUAL (Suguru Geto — 4 Skills: Captura real + Invocacao ilimitada + Desfile + Uzumaki) ---
    [ordered]@{
        id = "acervo_esfera_absorcao"
        nameKey = "skill.acervo_esfera_absorcao.name"
        descriptionKey = "skill.acervo_esfera_absorcao.desc"
        powerSourceId = "umbral_vessel"
        grade = "Grade2"
        targeting = "TargetLock"
        exhaustGroupId = "attack"
        tileMaskId = $null
        rangeSqm = 5
        requiresLineOfSight = $true
        cooldownMs = 4200
        castTimeMs = 0
        resourceCost = 18
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ApplyMark"; scalingStat = "Focus"; potencyMultiplier = 1.0; element = "Umbral"; durationMs = 4000; statusOrMarkTag = "curse_capture_mark" }
        )
        visual = (New-Visual -Arch "GravityVortex" -C1 "#4C1D95" -C2 "#1E1B4B" -C3 "#C4B5FD" -Seed 90023 -AssetId "vfx_geto_curse_orb" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 2.5 -ShakePx 4 -ShakeMs 160 -Sfx "GravityPulse")
        scope = "Tree"
        choreography = [ordered]@{
            steps = @(
                [ordered]@{
                    kind = "AbsorbCurseOrb"
                    durationMs = 450
                    potencyMultiplier = 1.65
                    element = "Umbral"
                    scalingStat = "Focus"
                    vfxAssetId = "vfx_geto_curse_orb"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 2.6
                    cameraShakePx = 4
                    cameraShakeDurationMs = 160
                }
            )
        }
    },
    [ordered]@{
        id = "acervo_enxame_centopeias"
        nameKey = "skill.acervo_enxame_centopeias.name"
        descriptionKey = "skill.acervo_enxame_centopeias.desc"
        powerSourceId = "umbral_vessel"
        grade = "SpecialGrade"
        targeting = "CrosshairTileMask"
        exhaustGroupId = "support"
        tileMaskId = "adjacent_ring_3x3"
        rangeSqm = 6
        requiresLineOfSight = $true
        cooldownMs = 1500
        castTimeMs = 150
        resourceCost = 14
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "SpeedModifier"; scalingStat = "Focus"; potencyMultiplier = 1.10; element = "Umbral"; durationMs = 2000 }
        )
        visual = (New-Visual -Arch "ShadowTendrils" -C1 "#581C87" -C2 "#18181B" -C3 "#E879F9" -Seed 90024 -AssetId "vfx_geto_centipede_swarm" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 3.2 -ShakePx 5 -ShakeMs 200 -Sfx "BloodSlash")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $true
            steps = @(
                [ordered]@{
                    kind = "SummonCapturedSpirit"
                    durationMs = 500
                    potencyMultiplier = 1.0
                    element = "Umbral"
                    scalingStat = "Focus"
                    vfxAssetId = "vfx_geto_centipede_swarm"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 3.2
                    cameraShakePx = 5
                    cameraShakeDurationMs = 200
                }
            )
        }
    },
    [ordered]@{
        id = "acervo_exercito_maldicoes"
        nameKey = "skill.acervo_exercito_maldicoes.name"
        descriptionKey = "skill.acervo_exercito_maldicoes.desc"
        powerSourceId = "umbral_vessel"
        grade = "SpecialGrade"
        targeting = "CrosshairTileMask"
        exhaustGroupId = "special"
        tileMaskId = "adjacent_ring_3x3"
        rangeSqm = 6
        requiresLineOfSight = $false
        cooldownMs = 100
        castTimeMs = 1500
        resourceCost = 0
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "SpeedModifier"; scalingStat = "Focus"; potencyMultiplier = 1.05; element = "Umbral"; durationMs = 1000 }
        )
        visual = (New-Visual -Arch "DomainBarrier" -C1 "#6D28D9" -C2 "#0F172A" -C3 "#F0ABFC" -Seed 90025 -AssetId "vfx_geto_curse_portal" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 4.0 -ShakePx 7 -ShakeMs 260 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_geto_curse_portal"
            channelSpeechKey = "speech.acervo_exercito"
            steps = @(
                [ordered]@{
                    kind = "DeployOrRecallCapturedArmy"
                    durationMs = 700
                    potencyMultiplier = 1.0
                    element = "Umbral"
                    scalingStat = "Focus"
                    vfxAssetId = "vfx_geto_curse_portal"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 4.0
                    cameraShakePx = 7
                    cameraShakeDurationMs = 260
                }
            )
        }
    },
    [ordered]@{
        id = "acervo_espiral_maxima"
        nameKey = "skill.acervo_espiral_maxima.name"
        descriptionKey = "skill.acervo_espiral_maxima.desc"
        powerSourceId = "umbral_vessel"
        grade = "SpecialGrade"
        targeting = "DirectionalMask"
        exhaustGroupId = "special"
        tileMaskId = "beam_north_5"
        rangeSqm = 8
        requiresLineOfSight = $false
        cooldownMs = 24000
        castTimeMs = 750
        resourceCost = 68
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 4.5; element = "Umbral" }
        )
        visual = (New-Visual -Arch "EnergyBeam" -C1 "#7E22CE" -C2 "#991B1B" -C3 "#F5D0FE" -Seed 90026 -AssetId "vfx_geto_uzumaki_spiral" -Anchor "DirectionalBeam" -Blend "Additive" -WorldScale 4.6 -ShakePx 13 -ShakeMs 460 -Sfx "DomainHum" -LayerSfx "AstralBeam")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_geto_uzumaki_spiral"
            channelSpeechKey = "speech.acervo_espiral"
            steps = @(
                [ordered]@{
                    kind = "ConsumeStockpileSpiralBeam"
                    durationMs = 950
                    radiusSqm = 2
                    distanceSqm = 8
                    potencyMultiplier = 4.2
                    element = "Umbral"
                    scalingStat = "Focus"
                    knockbackSqm = 4
                    destroysTemporaryWalls = $true
                    vfxAssetId = "vfx_geto_uzumaki_spiral"
                    anchorMode = "DirectionalBeam"
                    blendMode = "Additive"
                    worldScaleTiles = 4.6
                    hitstopMs = 95
                    flashMode = "CrimsonDomainTint"
                    flashDurationMs = 210
                    cameraShakePx = 13
                    cameraShakeDurationMs = 460
                }
            )
        }
    },

    # --- 2. DEZ SOMBRAS (Megumi Fushiguro — 5 Skills 100% Fieis: 10 Sombras Canonicas, Quimera, Habilidade Sorteada, Dominio 10x & Roda Toggle) ---
    [ordered]@{
        id = "sombras_invocar_shikigami"
        nameKey = "skill.sombras_invocar_shikigami.name"
        descriptionKey = "skill.sombras_invocar_shikigami.desc"
        powerSourceId = "umbral_vessel"
        grade = "SemiSpecial"
        targeting = "CrosshairTileMask"
        exhaustGroupId = "support"
        tileMaskId = "adjacent_ring_3x3"
        rangeSqm = 6
        requiresLineOfSight = $true
        cooldownMs = 5000
        castTimeMs = 200
        resourceCost = 28
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "SpeedModifier"; scalingStat = "Focus"; potencyMultiplier = 1.08; element = "Umbral"; durationMs = 2000 }
        )
        visual = (New-Visual -Arch "SlashArc" -C1 "#1E293B" -C2 "#0F172A" -C3 "#F8FAFC" -Seed 90027 -AssetId "vfx_megumi_divine_dog" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 2.9 -ShakePx 5 -ShakeMs 180 -Sfx "MeleeImpact")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $true
            steps = @(
                [ordered]@{
                    kind = "TenShadowsSummonSingle"
                    durationMs = 30000
                    potencyMultiplier = 1.4
                    element = "Umbral"
                    scalingStat = "Focus"
                    vfxAssetId = "vfx_megumi_divine_dog"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 2.9
                    cameraShakePx = 5
                    cameraShakeDurationMs = 180
                }
            )
        }
    },
    [ordered]@{
        id = "sombras_quimera_fusao"
        nameKey = "skill.sombras_quimera_fusao.name"
        descriptionKey = "skill.sombras_quimera_fusao.desc"
        powerSourceId = "umbral_vessel"
        grade = "SemiSpecial"
        targeting = "CrosshairTileMask"
        exhaustGroupId = "special"
        tileMaskId = "adjacent_ring_3x3"
        rangeSqm = 6
        requiresLineOfSight = $true
        cooldownMs = 14000
        castTimeMs = 350
        resourceCost = 42
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ShieldBarrier"; scalingStat = "Focus"; potencyMultiplier = 1.3; element = "Umbral"; durationMs = 4000 }
        )
        visual = (New-Visual -Arch "LightningChain" -C1 "#F59E0B" -C2 "#1E293B" -C3 "#FEF08A" -Seed 90028 -AssetId "vfx_megumi_nue_lightning" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 3.5 -ShakePx 7 -ShakeMs 240 -Sfx "LightningSnap")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelSpeechKey = "speech.sombras_quimera"
            steps = @(
                [ordered]@{
                    kind = "TenShadowsSummonChimera"
                    durationMs = 30000
                    potencyMultiplier = 1.8
                    element = "Umbral"
                    scalingStat = "Focus"
                    vfxAssetId = "vfx_megumi_nue_lightning"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 3.5
                    hitstopMs = 55
                    cameraShakePx = 7
                    cameraShakeDurationMs = 240
                }
            )
        }
    },
    [ordered]@{
        id = "sombras_habilidade_emprestada"
        nameKey = "skill.sombras_habilidade_emprestada.name"
        descriptionKey = "skill.sombras_habilidade_emprestada.desc"
        powerSourceId = "breath_cadence"
        grade = "Grade1"
        targeting = "TargetLock"
        exhaustGroupId = "attack"
        tileMaskId = $null
        rangeSqm = 6
        requiresLineOfSight = $true
        cooldownMs = 5500
        castTimeMs = 150
        resourceCost = 24
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ApplyMark"; scalingStat = "Focus"; potencyMultiplier = 1.0; element = "Umbral"; durationMs = 3000; statusOrMarkTag = "ten_shadow_echo" }
        )
        visual = (New-Visual -Arch "ExpandingWave" -C1 "#475569" -C2 "#0F172A" -C3 "#E2E8F0" -Seed 90047 -AssetId "vfx_megumi_divine_dog" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 3.0 -ShakePx 5 -ShakeMs 180 -Sfx "AstralBeam")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $true
            steps = @(
                [ordered]@{
                    kind = "TenShadowsBorrowAbility"
                    durationMs = 500
                    potencyMultiplier = 1.15
                    element = "Umbral"
                    scalingStat = "Focus"
                    vfxAssetId = "vfx_megumi_divine_dog"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 3.0
                    cameraShakePx = 5
                    cameraShakeDurationMs = 180
                }
            )
        }
    },
    [ordered]@{
        id = "sombras_jardim_quimera"
        nameKey = "skill.sombras_jardim_quimera.name"
        descriptionKey = "skill.sombras_jardim_quimera.desc"
        powerSourceId = "umbral_vessel"
        grade = "Anomaly"
        targeting = "SpatialDomain"
        exhaustGroupId = "domain"
        tileMaskId = $null
        rangeSqm = 6
        requiresLineOfSight = $false
        cooldownMs = 45000
        castTimeMs = 600
        resourceCost = 88
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ExpandSpatialDomain"; scalingStat = "Focus"; potencyMultiplier = 1.8; element = "Umbral"; durationMs = 12000; tickIntervalMs = 600; radiusSqm = 6; sureHitInsideDomain = $true }
        )
        visual = (New-Visual -Arch "ShadowTendrils" -C1 "#334155" -C2 "#020617" -C3 "#94A3B8" -Seed 90029 -AssetId "vfx_megumi_shadow_garden" -Anchor "FullDomainOverlay" -Blend "AlphaBlend" -WorldScale 12.0 -ShakePx 10 -ShakeMs 420 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_megumi_shadow_garden"
            channelSpeechKey = "speech.sombras_jardim"
            steps = @(
                [ordered]@{
                    kind = "ExpandAnimeDomain"
                    durationMs = 12000
                    radiusSqm = 6
                    vfxAssetId = "vfx_megumi_shadow_garden"
                    anchorMode = "FullDomainOverlay"
                    blendMode = "AlphaBlend"
                    worldScaleTiles = 12.0
                    hitstopMs = 85
                    flashMode = "CosmicVoidVignette"
                    flashDurationMs = 280
                    cameraShakePx = 10
                    cameraShakeDurationMs = 420
                }
            )
            domainBehavior = [ordered]@{
                domainThemeId = "ChimeraShadowGarden"
                centerpieceAssetId = $null
                backdropAssetId = "vfx_megumi_shadow_garden"
                primaryColorHex = "#334155"
                radiusSqm = 6
                durationMs = 12000
                tickIntervalMs = 600
                paralyzesNonImmuneEnemies = $false
                rainOfSlashesPerTick = $true
                tickSlashVfxAssetId = "vfx_megumi_divine_dog"
                tickPotencyMultiplier = 0.65
                tickElement = "Umbral"
            }
        }
    },
    [ordered]@{
        id = "sombras_roda_adaptacao"
        nameKey = "skill.sombras_roda_adaptacao.name"
        descriptionKey = "skill.sombras_roda_adaptacao.desc"
        powerSourceId = "vow_weaver"
        grade = "SemiSpecial"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 0
        requiresLineOfSight = $false
        cooldownMs = 2500
        castTimeMs = 0
        resourceCost = 16
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ShieldBarrier"; scalingStat = "Willpower"; potencyMultiplier = 1.4; element = "Astral"; durationMs = 12000 }
        )
        visual = (New-Visual -Arch "RunicSeal" -C1 "#EAB308" -C2 "#713F12" -C3 "#FEF9C3" -Seed 90030 -AssetId "vfx_megumi_mahoraga_wheel" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 3.2 -ShakePx 6 -ShakeMs 220 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $false
            steps = @(
                [ordered]@{
                    kind = "ConvergeOrbs"
                    durationMs = 450
                    vfxAssetId = "vfx_megumi_mahoraga_wheel"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 3.2
                    flashMode = "GoldenImpactFlash"
                    flashDurationMs = 120
                    cameraShakePx = 6
                    cameraShakeDurationMs = 220
                }
            )
            persistentAura = [ordered]@{
                auraAssetId = "vfx_megumi_mahoraga_wheel"
                durationMs = 12000
                energyDrainPerSecond = 10
            }
            sustainedToggle = [ordered]@{
                resourceDrainPerSecond = 10.0
                resourceDrainRampPerSecond = 2.5
                maxResourceDrainPerSecond = 30.0
                toggleOffCooldownMs = 3000
                grantsAdaptationWheel = $true
                auraWorldScaleTiles = 3.2
            }
        }
    },

    # --- 3. RAINHA & ESPELHO (Yuta Okkotsu — 5 Skills: Rika Passiva Reativa, Mimica Permanente, Fala, Love Beam & Dominio Katanas) ---
    [ordered]@{
        id = "espelho_manifestacao_guardia"
        nameKey = "skill.espelho_manifestacao_guardia.name"
        descriptionKey = "skill.espelho_manifestacao_guardia.desc"
        powerSourceId = "astral_lexicon"
        grade = "Grade2"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 0
        requiresLineOfSight = $false
        cooldownMs = 15000
        castTimeMs = 0
        resourceCost = 0
        hpPercentCost = 0.0
        conditions = @(
            [ordered]@{ kind = "SelfHpBelowPercent"; thresholdValue = 100.0 }
        )
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ShieldBarrier"; scalingStat = "Focus"; potencyMultiplier = 1.0; element = "Astral"; durationMs = 4000 }
        )
        composablePieces = @(
            [ordered]@{
                kind = "P01_TriggerAndGate"
                triggerGate = [ordered]@{
                    trigger = "OnDamageTaken"
                    maxRecursionDepth = 1
                }
            }
        )
        visual = (New-Visual -Arch "AuraPulse" -C1 "#38BDF8" -C2 "#7C3AED" -C3 "#F5F3FF" -Seed 90031 -AssetId "vfx_yuta_rika_aura" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 3.2 -ShakePx 6 -ShakeMs 220 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $false
            steps = @(
                [ordered]@{
                    kind = "ConvergeOrbs"
                    durationMs = 500
                    vfxAssetId = "vfx_yuta_rika_aura"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 3.2
                    cameraShakePx = 6
                    cameraShakeDurationMs = 220
                }
            )
            persistentAura = [ordered]@{
                auraAssetId = "vfx_yuta_rika_aura"
                durationMs = 15000
                speedMultiplier = 1.0
                outputDamageMultiplier = 1.0
                energyDrainPerSecond = 0
            }
        }
    },
    [ordered]@{
        id = "espelho_decreto_vocal"
        nameKey = "skill.espelho_decreto_vocal.name"
        descriptionKey = "skill.espelho_decreto_vocal.desc"
        powerSourceId = "astral_lexicon"
        grade = "Grade1"
        targeting = "DirectionalMask"
        exhaustGroupId = "attack"
        tileMaskId = "wide_cone_5x4"
        rangeSqm = 5
        requiresLineOfSight = $true
        cooldownMs = 11000
        castTimeMs = 150
        resourceCost = 30
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 1.4; element = "Astral" }
        )
        visual = (New-Visual -Arch "ExpandingWave" -C1 "#60A5FA" -C2 "#312E81" -C3 "#FFFFFF" -Seed 90032 -AssetId "vfx_yuta_cursed_speech" -Anchor "DirectionalBeam" -Blend "Additive" -WorldScale 3.4 -ShakePx 6 -ShakeMs 200 -Sfx "AstralBeam")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $true
            channelSpeechKey = "speech.espelho_nao_se_mova"
            steps = @(
                [ordered]@{
                    kind = "SonicCommandFreeze"
                    durationMs = 500
                    radiusSqm = 3
                    potencyMultiplier = 1.65
                    element = "Astral"
                    scalingStat = "Focus"
                    stunDurationMs = 1500
                    vfxAssetId = "vfx_yuta_cursed_speech"
                    anchorMode = "DirectionalBeam"
                    blendMode = "Additive"
                    worldScaleTiles = 3.4
                    hitstopMs = 55
                    cameraShakePx = 6
                    cameraShakeDurationMs = 200
                }
            )
        }
    },
    [ordered]@{
        id = "espelho_lamina_copiada"
        nameKey = "skill.espelho_lamina_copiada.name"
        descriptionKey = "skill.espelho_lamina_copiada.desc"
        powerSourceId = "spirit_blade"
        grade = "SemiSpecial"
        targeting = "DirectionalMask"
        exhaustGroupId = "attack"
        tileMaskId = "beam_north_5"
        rangeSqm = 5
        requiresLineOfSight = $true
        cooldownMs = 4500
        castTimeMs = 150
        resourceCost = 22
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ApplyMark"; scalingStat = "Might"; potencyMultiplier = 1.0; element = "Astral"; durationMs = 4000; statusOrMarkTag = "mimic_copy_mark" }
        )
        visual = (New-Visual -Arch "SlashArc" -C1 "#22D3EE" -C2 "#0369A1" -C3 "#ECFEFF" -Seed 90033 -AssetId "vfx_yuta_katana_arc" -Anchor "DirectionalBeam" -Blend "Additive" -WorldScale 2.9 -ShakePx 5 -ShakeMs 170 -Sfx "BloodSlash")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $true
            steps = @(
                [ordered]@{
                    kind = "MimicCopyOrCastSkill"
                    durationMs = 400
                    distanceSqm = 5
                    potencyMultiplier = 1.95
                    element = "Astral"
                    scalingStat = "Might"
                    healSelfPotency = 0.85
                    vfxAssetId = "vfx_yuta_katana_arc"
                    anchorMode = "DirectionalBeam"
                    blendMode = "Additive"
                    worldScaleTiles = 2.9
                    cameraShakePx = 5
                    cameraShakeDurationMs = 170
                }
            )
        }
    },
    [ordered]@{
        id = "espelho_raio_puro"
        nameKey = "skill.espelho_raio_puro.name"
        descriptionKey = "skill.espelho_raio_puro.desc"
        powerSourceId = "astral_lexicon"
        grade = "SpecialGrade"
        targeting = "DirectionalMask"
        exhaustGroupId = "special"
        tileMaskId = "beam_north_5"
        rangeSqm = 9
        requiresLineOfSight = $false
        cooldownMs = 22000
        castTimeMs = 650
        resourceCost = 66
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 5.4; element = "Astral" }
        )
        visual = (New-Visual -Arch "EnergyBeam" -C1 "#EC4899" -C2 "#9333EA" -C3 "#FFFFFF" -Seed 90034 -AssetId "vfx_yuta_love_beam" -Anchor "DirectionalBeam" -Blend "Additive" -WorldScale 4.8 -ShakePx 13 -ShakeMs 460 -Sfx "AstralBeam" -LayerSfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_yuta_love_beam"
            channelSpeechKey = "speech.espelho_raio_puro"
            steps = @(
                [ordered]@{
                    kind = "WallSlamKnockback"
                    durationMs = 800
                    radiusSqm = 2
                    distanceSqm = 9
                    potencyMultiplier = 4.8
                    element = "Astral"
                    scalingStat = "Focus"
                    knockbackSqm = 5
                    wallSlamStunMs = 1200
                    wallSlamBonusMultiplier = 1.55
                    destroysTemporaryWalls = $true
                    vfxAssetId = "vfx_yuta_love_beam"
                    anchorMode = "DirectionalBeam"
                    blendMode = "Additive"
                    worldScaleTiles = 4.8
                    hitstopMs = 95
                    flashMode = "CrimsonDomainTint"
                    flashDurationMs = 190
                    cameraShakePx = 13
                    cameraShakeDurationMs = 460
                }
            )
        }
    },
    [ordered]@{
        id = "espelho_dominio_amor_verdadeiro"
        nameKey = "skill.espelho_dominio_amor_verdadeiro.name"
        descriptionKey = "skill.espelho_dominio_amor_verdadeiro.desc"
        powerSourceId = "astral_lexicon"
        grade = "Anomaly"
        targeting = "SpatialDomain"
        exhaustGroupId = "domain"
        tileMaskId = $null
        rangeSqm = 6
        requiresLineOfSight = $false
        cooldownMs = 45000
        castTimeMs = 600
        resourceCost = 86
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ExpandSpatialDomain"; scalingStat = "Focus"; potencyMultiplier = 1.7; element = "Astral"; durationMs = 9000; tickIntervalMs = 1000; radiusSqm = 6; sureHitInsideDomain = $true }
        )
        visual = (New-Visual -Arch "DomainBarrier" -C1 "#F472B6" -C2 "#312E81" -C3 "#FDF2F8" -Seed 90048 -AssetId "vfx_yuta_domain_katanas" -Anchor "FullDomainOverlay" -Blend "AlphaBlend" -WorldScale 12.0 -ShakePx 10 -ShakeMs 420 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_yuta_rika_aura"
            channelSpeechKey = "speech.espelho_dominio"
            steps = @(
                [ordered]@{
                    kind = "ExpandAnimeDomain"
                    durationMs = 9000
                    radiusSqm = 6
                    vfxAssetId = "vfx_yuta_domain_katanas"
                    anchorMode = "FullDomainOverlay"
                    blendMode = "AlphaBlend"
                    worldScaleTiles = 12.0
                    hitstopMs = 85
                    flashMode = "CrimsonDomainTint"
                    flashDurationMs = 280
                    cameraShakePx = 10
                    cameraShakeDurationMs = 420
                }
            )
            domainBehavior = [ordered]@{
                domainThemeId = "TrueMutualLove"
                centerpieceAssetId = $null
                backdropAssetId = "vfx_yuta_domain_katanas"
                primaryColorHex = "#EC4899"
                radiusSqm = 6
                durationMs = 9000
                tickIntervalMs = 1000
                paralyzesNonImmuneEnemies = $false
                rainOfSlashesPerTick = $false
                tickPotencyMultiplier = 1.25
                tickElement = "Astral"
            }
        }
    },

    # --- 4. CORRENTES ESCARLATE (Kurapika — 4 Skills, 1 Toggle: escarlate_tempo_imperador) ---
    [ordered]@{
        id = "escarlate_tempo_imperador"
        nameKey = "skill.escarlate_tempo_imperador.name"
        descriptionKey = "skill.escarlate_tempo_imperador.desc"
        powerSourceId = "vow_weaver"
        grade = "SemiSpecial"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 0
        requiresLineOfSight = $false
        cooldownMs = 2500
        castTimeMs = 0
        resourceCost = 10
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ShieldBarrier"; scalingStat = "Willpower"; potencyMultiplier = 1.4; element = "Astral"; durationMs = 12000 }
        )
        visual = (New-Visual -Arch "AuraPulse" -C1 "#DC2626" -C2 "#F59E0B" -C3 "#FEF08A" -Seed 90035 -AssetId "vfx_kurapika_emperor_aura" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 2.9 -ShakePx 6 -ShakeMs 220 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $false
            steps = @(
                [ordered]@{
                    kind = "ConvergeOrbs"
                    durationMs = 450
                    vfxAssetId = "vfx_kurapika_emperor_aura"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 2.9
                    flashMode = "CrimsonDomainTint"
                    flashDurationMs = 110
                    cameraShakePx = 6
                    cameraShakeDurationMs = 220
                }
            )
            persistentAura = [ordered]@{
                auraAssetId = "vfx_kurapika_emperor_aura"
                durationMs = 12000
                grantsZoneState = $true
                speedMultiplier = 1.20
                outputDamageMultiplier = 1.25
            }
            sustainedToggle = [ordered]@{
                hpDrainPerSecond = 12.0
                hpDrainRampPerSecond = 2.5
                maxHpDrainPerSecond = 32.0
                minHpFloor = 25
                reservedMaxHpPercent = 0.15
                toggleOffCooldownMs = 3000
                empowerSkillTagBonus = 0.45
                empowerSkillIdPrefix = "escarlate_"
                auraWorldScaleTiles = 2.9
            }
        }
    },
    [ordered]@{
        id = "escarlate_corrente_prisao"
        nameKey = "skill.escarlate_corrente_prisao.name"
        descriptionKey = "skill.escarlate_corrente_prisao.desc"
        powerSourceId = "vow_weaver"
        grade = "Grade1"
        targeting = "TargetLock"
        exhaustGroupId = "special"
        tileMaskId = $null
        rangeSqm = 6
        requiresLineOfSight = $true
        cooldownMs = 12000
        castTimeMs = 0
        resourceCost = 28
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ApplyMark"; scalingStat = "Willpower"; potencyMultiplier = 1.0; element = "Physical"; durationMs = 4000; statusOrMarkTag = "zetsu_chain_jail" }
        )
        visual = (New-Visual -Arch "RunicSeal" -C1 "#FACC15" -C2 "#A16207" -C3 "#FEF9C3" -Seed 90036 -AssetId "vfx_kurapika_chain_jail" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 2.8 -ShakePx 5 -ShakeMs 180 -Sfx "CrystalShatter")
        scope = "Tree"
        choreography = [ordered]@{
            steps = @(
                [ordered]@{
                    kind = "ChainJailZetsuBind"
                    durationMs = 4000
                    potencyMultiplier = 1.7
                    element = "Physical"
                    scalingStat = "Willpower"
                    vfxAssetId = "vfx_kurapika_chain_jail"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 2.8
                    cameraShakePx = 5
                    cameraShakeDurationMs = 180
                }
            )
            tetherBehavior = [ordered]@{
                colorHex = "#FACC15"
                styleKind = "golden_chain"
                durationMs = 4000
                maxRangeSqm = 7
                yankPotencyMultiplier = 1.5
                yankWallSlamStunMs = 800
                attachVfxAssetId = "vfx_kurapika_chain_jail"
            }
        }
    },
    [ordered]@{
        id = "escarlate_corrente_cura"
        nameKey = "skill.escarlate_corrente_cura.name"
        descriptionKey = "skill.escarlate_corrente_cura.desc"
        powerSourceId = "vow_weaver"
        grade = "Grade2"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 0
        requiresLineOfSight = $false
        cooldownMs = 9500
        castTimeMs = 150
        resourceCost = 24
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectHeal"; scalingStat = "Willpower"; potencyMultiplier = 2.0; element = "Astral" }
        )
        visual = (New-Visual -Arch "AuraPulse" -C1 "#34D399" -C2 "#F59E0B" -C3 "#ECFDF5" -Seed 90037 -AssetId "vfx_kurapika_holy_chain" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 2.7 -ShakePx 0 -ShakeMs 0 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $false
            steps = @(
                [ordered]@{
                    kind = "ConvergeOrbs"
                    durationMs = 450
                    healSelfPotency = 2.1
                    cleanseDebuffs = $true
                    element = "Astral"
                    scalingStat = "Willpower"
                    vfxAssetId = "vfx_kurapika_holy_chain"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 2.7
                }
            )
        }
    },
    [ordered]@{
        id = "escarlate_corrente_julgamento"
        nameKey = "skill.escarlate_corrente_julgamento.name"
        descriptionKey = "skill.escarlate_corrente_julgamento.desc"
        powerSourceId = "vow_weaver"
        grade = "Grade1"
        targeting = "TargetLock"
        exhaustGroupId = "special"
        tileMaskId = $null
        rangeSqm = 5
        requiresLineOfSight = $true
        cooldownMs = 15000
        castTimeMs = 300
        resourceCost = 38
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ApplyMark"; scalingStat = "Willpower"; potencyMultiplier = 1.0; element = "Astral"; durationMs = 6000; statusOrMarkTag = "judgment_sentence" }
        )
        visual = (New-Visual -Arch "PiercingLance" -C1 "#B91C1C" -C2 "#D97706" -C3 "#FEF08A" -Seed 90038 -AssetId "vfx_kurapika_judgment_chain" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 3.2 -ShakePx 8 -ShakeMs 260 -Sfx "CrystalShatter" -LayerSfx "BloodSlash")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelSpeechKey = "speech.escarlate_julgamento"
            steps = @(
                [ordered]@{
                    kind = "JudgmentChainSentence"
                    durationMs = 6000
                    potencyMultiplier = 3.2
                    element = "Astral"
                    scalingStat = "Willpower"
                    vfxAssetId = "vfx_kurapika_judgment_chain"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 3.3
                    hitstopMs = 65
                    flashMode = "CrimsonDomainTint"
                    flashDurationMs = 130
                    cameraShakePx = 8
                    cameraShakeDurationMs = 260
                }
            )
        }
    },

    # --- 5. CEM PALMAS (Isaac Netero — 4 Skills) ---
    [ordered]@{
        id = "palmas_primeira_mao"
        nameKey = "skill.palmas_primeira_mao.name"
        descriptionKey = "skill.palmas_primeira_mao.desc"
        powerSourceId = "iron_physique"
        grade = "Grade1"
        targeting = "CrosshairTileMask"
        exhaustGroupId = "attack"
        tileMaskId = "adjacent_ring_3x3"
        rangeSqm = 6
        requiresLineOfSight = $true
        cooldownMs = 5000
        castTimeMs = 150
        resourceCost = 22
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Might"; potencyMultiplier = 1.9; element = "Physical" }
        )
        visual = (New-Visual -Arch "ExpandingWave" -C1 "#FBBF24" -C2 "#B45309" -C3 "#FFFBEB" -Seed 90039 -AssetId "vfx_netero_guanyin_hand" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 3.8 -ShakePx 8 -ShakeMs 260 -Sfx "MeleeImpact")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $false
            steps = @(
                [ordered]@{
                    kind = "SkyDropStrike"
                    durationMs = 500
                    radiusSqm = 2
                    potencyMultiplier = 2.4
                    element = "Physical"
                    scalingStat = "Might"
                    stunDurationMs = 700
                    vfxAssetId = "vfx_netero_guanyin_hand"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 3.8
                    hitstopMs = 55
                    flashMode = "GoldenImpactFlash"
                    flashDurationMs = 90
                    cameraShakePx = 8
                    cameraShakeDurationMs = 260
                }
            )
        }
    },
    [ordered]@{
        id = "palmas_terceira_mao"
        nameKey = "skill.palmas_terceira_mao.name"
        descriptionKey = "skill.palmas_terceira_mao.desc"
        powerSourceId = "iron_physique"
        grade = "SemiSpecial"
        targeting = "DirectionalMask"
        exhaustGroupId = "attack"
        tileMaskId = "wide_cone_5x4"
        rangeSqm = 6
        requiresLineOfSight = $true
        cooldownMs = 9500
        castTimeMs = 250
        resourceCost = 34
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Might"; potencyMultiplier = 2.8; element = "Physical" }
        )
        visual = (New-Visual -Arch "ExpandingWave" -C1 "#FDE047" -C2 "#CA8A04" -C3 "#FFFFFF" -Seed 90040 -AssetId "vfx_netero_clap_wave" -Anchor "DirectionalBeam" -Blend "Additive" -WorldScale 4.0 -ShakePx 10 -ShakeMs 320 -Sfx "MeleeImpact" -LayerSfx "FlameWave")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            steps = @(
                [ordered]@{
                    kind = "WallSlamKnockback"
                    durationMs = 550
                    radiusSqm = 2
                    distanceSqm = 6
                    potencyMultiplier = 2.8
                    element = "Physical"
                    scalingStat = "Might"
                    knockbackSqm = 5
                    wallSlamStunMs = 1250
                    wallSlamBonusMultiplier = 1.6
                    vfxAssetId = "vfx_netero_clap_wave"
                    anchorMode = "DirectionalBeam"
                    blendMode = "Additive"
                    worldScaleTiles = 4.0
                    hitstopMs = 70
                    flashMode = "GoldenImpactFlash"
                    flashDurationMs = 110
                    cameraShakePx = 10
                    cameraShakeDurationMs = 320
                }
            )
        }
    },
    [ordered]@{
        id = "palmas_nonagesima_nona"
        nameKey = "skill.palmas_nonagesima_nona.name"
        descriptionKey = "skill.palmas_nonagesima_nona.desc"
        powerSourceId = "iron_physique"
        grade = "Grade1"
        targeting = "TargetLock"
        exhaustGroupId = "special"
        tileMaskId = $null
        rangeSqm = 5
        requiresLineOfSight = $true
        cooldownMs = 16000
        castTimeMs = 300
        resourceCost = 48
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Might"; potencyMultiplier = 11.5; element = "Physical" }
        )
        visual = (New-Visual -Arch "CrystalShards" -C1 "#D97706" -C2 "#92400E" -C3 "#FEF08A" -Seed 90041 -AssetId "vfx_netero_99_barrage" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 4.0 -ShakePx 10 -ShakeMs 380 -Sfx "MeleeImpact")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $false
            channelSpeechKey = "speech.palmas_99"
            steps = @(
                [ordered]@{
                    kind = "RapidPalmBarrageWithKnockback"
                    durationMs = 600
                    intervalMs = 100
                    hitCount = 6
                    potencyMultiplier = 0.95
                    element = "Physical"
                    scalingStat = "Might"
                    knockbackSqm = 4
                    wallSlamStunMs = 950
                    wallSlamBonusMultiplier = 1.45
                    vfxAssetId = "vfx_netero_99_barrage"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 4.0
                    hitstopMs = 55
                    flashMode = "GoldenImpactFlash"
                    flashDurationMs = 110
                    cameraShakePx = 10
                    cameraShakeDurationMs = 380
                }
            )
        }
    },
    [ordered]@{
        id = "palmas_mao_zero"
        nameKey = "skill.palmas_mao_zero.name"
        descriptionKey = "skill.palmas_mao_zero.desc"
        powerSourceId = "iron_physique"
        grade = "SpecialGrade"
        targeting = "DirectionalMask"
        exhaustGroupId = "special"
        tileMaskId = "beam_north_5"
        rangeSqm = 9
        requiresLineOfSight = $false
        cooldownMs = 40000
        castTimeMs = 850
        resourceCost = 30
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = [ordered]@{
            id = "vow_mao_zero"
            descriptionKey = "vow.mao_zero.desc"
            selfPenaltySeverity = 0.95
            forbidsSelfHeal = $true
            incomingDamageMultiplier = 1.25
        }
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 5.5; element = "Thermal" }
        )
        visual = (New-Visual -Arch "EnergyBeam" -C1 "#FEF08A" -C2 "#F59E0B" -C3 "#FFFFFF" -Seed 90042 -AssetId "vfx_netero_zero_hand" -Anchor "DirectionalBeam" -Blend "Additive" -WorldScale 5.2 -ShakePx 15 -ShakeMs 520 -Sfx "FlameWave" -LayerSfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_netero_guanyin_hand"
            channelSpeechKey = "speech.palmas_zero"
            steps = @(
                [ordered]@{
                    kind = "DrainAllEnergySolarBeam"
                    durationMs = 1100
                    radiusSqm = 2
                    distanceSqm = 9
                    potencyMultiplier = 5.2
                    element = "Thermal"
                    scalingStat = "Focus"
                    knockbackSqm = 5
                    destroysTemporaryWalls = $true
                    bypassesShields = $true
                    vfxAssetId = "vfx_netero_zero_hand"
                    anchorMode = "DirectionalBeam"
                    blendMode = "Additive"
                    worldScaleTiles = 5.2
                    hitstopMs = 120
                    flashMode = "GoldenImpactFlash"
                    flashDurationMs = 280
                    cameraShakePx = 15
                    cameraShakeDurationMs = 520
                }
            )
        }
    },

    # --- 6. VERBO ABISSAL (Zagred — 4 Skills, 1 Toggle: abissal_massa_devoradora) ---
    [ordered]@{
        id = "abissal_chuva_espadas"
        nameKey = "skill.abissal_chuva_espadas.name"
        descriptionKey = "skill.abissal_chuva_espadas.desc"
        powerSourceId = "crimson_covenant"
        grade = "SemiSpecial"
        targeting = "CrosshairTileMask"
        exhaustGroupId = "attack"
        tileMaskId = "radius_disc_5x5"
        rangeSqm = 7
        requiresLineOfSight = $true
        cooldownMs = 11000
        castTimeMs = 200
        resourceCost = 34
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "PeriodicDamage"; scalingStat = "Focus"; potencyMultiplier = 0.85; element = "Physical"; durationMs = 5000; tickIntervalMs = 500 }
        )
        visual = (New-Visual -Arch "PiercingLance" -C1 "#94A3B8" -C2 "#3B0764" -C3 "#F8FAFC" -Seed 90043 -AssetId "vfx_zagred_storm_blades" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 4.2 -ShakePx 6 -ShakeMs 220 -Sfx "BloodSlash")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $true
            channelSpeechKey = "speech.abissal_espadas"
            steps = @(
                [ordered]@{
                    kind = "StationaryBladeStormZone"
                    durationMs = 5000
                    intervalMs = 500
                    radiusSqm = 3
                    potencyMultiplier = 0.78
                    element = "Physical"
                    scalingStat = "Focus"
                    vfxAssetId = "vfx_zagred_storm_blades"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 4.2
                    cameraShakePx = 6
                    cameraShakeDurationMs = 220
                }
            )
        }
    },
    [ordered]@{
        id = "abissal_decreto_retorne"
        nameKey = "skill.abissal_decreto_retorne.name"
        descriptionKey = "skill.abissal_decreto_retorne.desc"
        powerSourceId = "crimson_covenant"
        grade = "Grade2"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = "adjacent_ring_3x3"
        rangeSqm = 3
        requiresLineOfSight = $false
        cooldownMs = 12000
        castTimeMs = 0
        resourceCost = 32
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ShieldBarrier"; scalingStat = "Focus"; potencyMultiplier = 1.5; element = "Umbral"; durationMs = 3000 }
        )
        visual = (New-Visual -Arch "RunicSeal" -C1 "#C084FC" -C2 "#3B0764" -C3 "#FFFFFF" -Seed 90044 -AssetId "vfx_zagred_word_reflect" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 3.2 -ShakePx 6 -ShakeMs 210 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            channelSpeechKey = "speech.abissal_retorne"
            steps = @(
                [ordered]@{
                    kind = "ReflectiveWordBarrier"
                    durationMs = 3000
                    radiusSqm = 3
                    potencyMultiplier = 1.4
                    element = "Umbral"
                    scalingStat = "Focus"
                    knockbackSqm = 3
                    vfxAssetId = "vfx_zagred_word_reflect"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 3.2
                    hitstopMs = 50
                    cameraShakePx = 6
                    cameraShakeDurationMs = 210
                }
            )
        }
    },
    [ordered]@{
        id = "abissal_tridente_submundo"
        nameKey = "skill.abissal_tridente_submundo.name"
        descriptionKey = "skill.abissal_tridente_submundo.desc"
        powerSourceId = "crimson_covenant"
        grade = "SemiSpecial"
        targeting = "DirectionalMask"
        exhaustGroupId = "special"
        tileMaskId = "beam_north_5"
        rangeSqm = 7
        requiresLineOfSight = $false
        cooldownMs = 17000
        castTimeMs = 450
        resourceCost = 52
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 5.4; element = "Umbral" }
        )
        visual = (New-Visual -Arch "PiercingLance" -C1 "#E11D48" -C2 "#18181B" -C3 "#FDA4AF" -Seed 90045 -AssetId "vfx_zagred_trident_lance" -Anchor "DirectionalBeam" -Blend "Additive" -WorldScale 4.2 -ShakePx 11 -ShakeMs 360 -Sfx "BloodSlash" -LayerSfx "AstralBeam")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_zagred_trident_lance"
            channelSpeechKey = "speech.abissal_tridente"
            steps = @(
                [ordered]@{
                    kind = "DirectionalSlashFan"
                    durationMs = 650
                    distanceSqm = 7
                    potencyMultiplier = 4.0
                    element = "Umbral"
                    scalingStat = "Focus"
                    knockbackSqm = 3
                    destroysTemporaryWalls = $true
                    bypassesShields = $true
                    vfxAssetId = "vfx_zagred_trident_lance"
                    anchorMode = "DirectionalBeam"
                    blendMode = "Additive"
                    worldScaleTiles = 4.2
                    hitstopMs = 80
                    flashMode = "CrimsonDomainTint"
                    flashDurationMs = 150
                    cameraShakePx = 11
                    cameraShakeDurationMs = 360
                }
            )
        }
    },
    [ordered]@{
        id = "abissal_massa_devoradora"
        nameKey = "skill.abissal_massa_devoradora.name"
        descriptionKey = "skill.abissal_massa_devoradora.desc"
        powerSourceId = "crimson_covenant"
        grade = "SpecialGrade"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 4
        requiresLineOfSight = $false
        cooldownMs = 2500
        castTimeMs = 0
        resourceCost = 16
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "PeriodicDamage"; scalingStat = "Focus"; potencyMultiplier = 1.2; element = "Umbral"; durationMs = 8000; tickIntervalMs = 500 }
        )
        visual = (New-Visual -Arch "ShadowTendrils" -C1 "#7E22CE" -C2 "#09090B" -C3 "#FACC15" -Seed 90046 -AssetId "vfx_zagred_otherworldly_ooze" -Anchor "CenterpieceWorld" -Blend "AlphaBlend" -WorldScale 4.8 -ShakePx 6 -ShakeMs 240 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $false
            steps = @(
                [ordered]@{
                    kind = "ConvergeOrbs"
                    durationMs = 500
                    vfxAssetId = "vfx_zagred_otherworldly_ooze"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "AlphaBlend"
                    worldScaleTiles = 4.8
                    cameraShakePx = 6
                    cameraShakeDurationMs = 240
                }
            )
            persistentAura = [ordered]@{
                auraAssetId = "vfx_zagred_otherworldly_ooze"
                durationMs = 12000
                energyDrainPerSecond = 10
            }
            sustainedToggle = [ordered]@{
                resourceDrainPerSecond = 10.0
                resourceDrainRampPerSecond = 2.0
                maxResourceDrainPerSecond = 26.0
                toggleOffCooldownMs = 3000
                periodicDrainAuraRadiusSqm = 4
                periodicDrainAuraPotency = 0.72
                periodicDrainAuraLifestealRatio = 0.45
                periodicDrainAuraManaSteal = 6
                rendersGroundBackdrop = $true
                auraWorldScaleTiles = 4.8
            }
        }
    }
)

$w2Json = ($wave2Skills | ConvertTo-Json -Depth 12)
$w2Json = [regex]::Replace($w2Json, '"conditions":\s*\{\s*\}', '"conditions": []')
$w2Json | Set-Content "data/skills/anime_wave2_skills.json" -Encoding UTF8

# ==============================================================================
# 2. WRITE ALL 12 INDIVIDUALITIES TO catalog.json (Wave 1 + Wave 2, 100% idempotent!)
# ==============================================================================
$catPath = "data/customization/individualities/catalog.json"
$mergedCat = @(
    [ordered]@{ id = "ind_infinito_espacial";   nameKey = "ind.infinito_espacial.name";   fantasySummaryKey = "ind.infinito_espacial.desc";   powerSourceId = "astral_lexicon";   rollWeight = 1.0; variantIds = (As-JsonList @("var_infinito_espacial_v1")) },
    [ordered]@{ id = "ind_santuario_cortes";    nameKey = "ind.santuario_cortes.name";    fantasySummaryKey = "ind.santuario_cortes.desc";    powerSourceId = "umbral_vessel";    rollWeight = 1.0; variantIds = (As-JsonList @("var_santuario_cortes_v1")) },
    [ordered]@{ id = "ind_punho_divergente";    nameKey = "ind.punho_divergente.name";    fantasySummaryKey = "ind.punho_divergente.desc";    powerSourceId = "iron_physique";    rollWeight = 1.0; variantIds = (As-JsonList @("var_punho_divergente_v1")) },
    [ordered]@{ id = "ind_triade_punho";        nameKey = "ind.triade_punho.name";        fantasySummaryKey = "ind.triade_punho.desc";        powerSourceId = "vow_weaver";       rollWeight = 1.0; variantIds = (As-JsonList @("var_triade_punho_v1")) },
    [ordered]@{ id = "ind_relampago_veloz";     nameKey = "ind.relampago_veloz.name";     fantasySummaryKey = "ind.relampago_veloz.desc";     powerSourceId = "breath_cadence";   rollWeight = 1.0; variantIds = (As-JsonList @("var_relampago_veloz_v1")) },
    [ordered]@{ id = "ind_elastico_adesivo";    nameKey = "ind.elastico_adesivo.name";    fantasySummaryKey = "ind.elastico_adesivo.desc";    powerSourceId = "crimson_covenant"; rollWeight = 1.0; variantIds = (As-JsonList @("var_elastico_adesivo_v1")) },
    [ordered]@{ id = "ind_acervo_espirito";     nameKey = "ind.acervo_espirito.name";     fantasySummaryKey = "ind.acervo_espirito.desc";     powerSourceId = "umbral_vessel";    rollWeight = 1.0; variantIds = (As-JsonList @("var_acervo_espirito_v1")) },
    [ordered]@{ id = "ind_dez_sombras";         nameKey = "ind.dez_sombras.name";         fantasySummaryKey = "ind.dez_sombras.desc";         powerSourceId = "umbral_vessel";    rollWeight = 1.0; variantIds = (As-JsonList @("var_dez_sombras_v1")) },
    [ordered]@{ id = "ind_rainha_espelho";      nameKey = "ind.rainha_espelho.name";      fantasySummaryKey = "ind.rainha_espelho.desc";      powerSourceId = "astral_lexicon";   rollWeight = 1.0; variantIds = (As-JsonList @("var_rainha_espelho_v1")) },
    [ordered]@{ id = "ind_correntes_escarlate"; nameKey = "ind.correntes_escarlate.name"; fantasySummaryKey = "ind.correntes_escarlate.desc"; powerSourceId = "vow_weaver";       rollWeight = 1.0; variantIds = (As-JsonList @("var_correntes_escarlate_v1")) },
    [ordered]@{ id = "ind_cem_palmas";          nameKey = "ind.cem_palmas.name";          fantasySummaryKey = "ind.cem_palmas.desc";          powerSourceId = "iron_physique";    rollWeight = 1.0; variantIds = (As-JsonList @("var_cem_palmas_v1")) },
    [ordered]@{ id = "ind_verbo_abissal";       nameKey = "ind.verbo_abissal.name";       fantasySummaryKey = "ind.verbo_abissal.desc";       powerSourceId = "crimson_covenant"; rollWeight = 1.0; variantIds = (As-JsonList @("var_verbo_abissal_v1")) }
)
$mergedCatJson = ($mergedCat | ConvertTo-Json -Depth 6)
$mergedCatJson = [regex]::Replace($mergedCatJson, '"variantIds":\s*"([^"]+)"', '"variantIds": ["$1"]')
$mergedCatJson | Set-Content $catPath -Encoding UTF8

# ==============================================================================
# 3. WAVE 2 SKILL TREE VARIANTS (6 Variants, 72 Curated Nodes, 12 Bridges)
# ==============================================================================
$i18nAdditions = [ordered]@{}

function Add-PathVariant {
    param(
        [string]$IndId, [string]$VarId, [string]$Archetype,
        [string[]]$Markers, [object[]]$SkillChain, [object[]]$Bridges
    )
    $nodes = @()
    $prevSkillNodeId = $null
    $idx = 0
    foreach ($sc in $SkillChain) {
        $idx++
        $skId = $sc.skillId; $stage = $sc.stage; $kind = $sc.kind; $reqLv = $sc.reqLv
        $skNodeId = "${VarId}_sk_${idx}"; $upg1Id = "${VarId}_upg_${idx}"; $upg2Id = "${VarId}_sub_${idx}"

        $nodes += [ordered]@{
            nodeId = $skNodeId; nameKey = "skill.${skId}.name"; descriptionKey = "skill.${skId}.desc"
            kind = $kind; stage = $stage; tier = $idx; requiredLevel = $reqLv; pointCost = 1
            parentNodeIds = if ($null -eq $prevSkillNodeId) { @() } else { @($prevSkillNodeId) }
            grantedSkillId = $skId; targetModifierTag = "skill:${skId}|primary_unlock"
            damageMultiplierBonus = 0.0; cooldownReductionMs = 0; producedMarkers = @($Markers[0])
        }
        $nodes += [ordered]@{
            nodeId = $upg1Id; nameKey = "node.${upg1Id}.name"; descriptionKey = "node.${upg1Id}.desc"
            kind = "Modifier"; stage = $stage; tier = $idx; requiredLevel = $reqLv; pointCost = 1
            parentNodeIds = @($skNodeId); grantedSkillId = $null; targetModifierTag = "skill:${skId}|$($sc.upg1Effect)"
            damageMultiplierBonus = 0.06; cooldownReductionMs = 120; producedMarkers = @($Markers[1])
        }
        $i18nAdditions["node.${upg1Id}.name"] = $sc.upg1Name
        $i18nAdditions["node.${upg1Id}.desc"] = $sc.upg1Desc

        $nodes += [ordered]@{
            nodeId = $upg2Id; nameKey = "node.${upg2Id}.name"; descriptionKey = "node.${upg2Id}.desc"
            kind = "Passive"; stage = $stage; tier = $idx + 1; requiredLevel = $reqLv; pointCost = 1
            parentNodeIds = @($upg1Id); grantedSkillId = $null; targetModifierTag = "skill:${skId}|subupgrade:${upg1Id}|$($sc.upg2Effect)"
            damageMultiplierBonus = 0.05; cooldownReductionMs = 80; producedMarkers = @()
        }
        $i18nAdditions["node.${upg2Id}.name"] = $sc.upg2Name
        $i18nAdditions["node.${upg2Id}.desc"] = $sc.upg2Desc
        $prevSkillNodeId = $skNodeId
    }
    return [ordered]@{
        variantId = $VarId; individualityId = $IndId; nameKey = "var.${VarId}.name"
        playstyleArchetype = $Archetype; playstyleSummaryKey = "var.${VarId}.summary"
        evolutionArcKey = "var.${VarId}.arc"; isApproved = $true
        signatureMarkers = $Markers; nodes = $nodes; bridges = $Bridges
    }
}

$w2Variants = @(
    (Add-PathVariant -IndId "ind_acervo_espirito" -VarId "var_acervo_espirito_v1" -Archetype "SpiritCommander" -Markers @("mk_swarm", "mk_spiral") -SkillChain @(
        @{ skillId="acervo_esfera_absorcao"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_energy_leech"; upg1Name="Fome do Acervo"; upg1Desc="Amplifica a recuperacao de energia e o dano de execucao da Esfera de Absorcao."; upg2Effect="effect_execute_low_hp"; upg2Name="Subjugacao Rapida"; upg2Desc="Aumenta o dano contra inimigos com vida baixa para acumular cargas mais rapido." },
        @{ skillId="acervo_enxame_centopeias"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_aoe_amplification"; upg1Name="Horda Rastejante"; upg1Desc="Fortalece o impacto em area e a ofensiva das entidades invocadas do Acervo."; upg2Effect="effect_summon_regen"; upg2Name="Regeneracao do Acervo"; upg2Desc="Suas invocacoes em campo recuperam vida passivamente aos poucos (+3% HP Max a cada 2s)." },
        @{ skillId="acervo_exercito_maldicoes"; stage="Mid"; kind="Keystone"; reqLv=1; upg1Effect="effect_shield_on_cast"; upg1Name="Legiao da Noite"; upg1Desc="Concede barreira ao abrir o portal de espectros e acelera recarga."; upg2Effect="effect_lifesteal"; upg2Name="Tributo Espectral"; upg2Desc="Drena vitalidade dos alvos cercados pelos espectros do acervo." },
        @{ skillId="acervo_espiral_maxima"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_mark_detonator"; upg1Name="Compressao Maxima"; upg1Desc="Amplifica o multiplicador por espirito fundido na Espiral Maxima."; upg2Effect="effect_crit_surge"; upg2Name="Nucleo Desenfreado"; upg2Desc="Eleva a chance de critico do feixe espiral condensado." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_acervo_sombras"; nameKey="br.br_acervo_sombras.name"; descriptionKey="br.br_acervo_sombras.desc"; anchorNodeId="var_acervo_espirito_v1_sk_3"; requiredLeftMarkers=@("mk_swarm");  requiredRightMarkers=@("mk_shadow"); emittedMarkers=@("mk_legion_combo"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.24; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_espiral_spatial";nameKey="br.br_espiral_spatial.name";descriptionKey="br.br_espiral_spatial.desc";anchorNodeId="var_acervo_espirito_v1_sk_4"; requiredLeftMarkers=@("mk_spiral"); requiredRightMarkers=@("mk_spatial");emittedMarkers=@("mk_vortex_combo"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.24; triggeredSkillId=$null }
    )),
    (Add-PathVariant -IndId "ind_dez_sombras" -VarId "var_dez_sombras_v1" -Archetype "ShadowSummoner" -Markers @("mk_shadow", "mk_adapt") -SkillChain @(
        @{ skillId="sombras_invocar_shikigami"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_crit_surge"; upg1Name="Vinculo das Sombras"; upg1Desc="Amplifica o poder das 10 Sombras invocadas e reduz a recarga."; upg2Effect="effect_execute_low_hp"; upg2Name="Caca das Dez Sombras"; upg2Desc="Aumenta o dano das habilidades dos guardioes contra alvos feridos." },
        @{ skillId="sombras_habilidade_emprestada"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_aoe_amplification"; upg1Name="Fluxo Sombrio"; upg1Desc="Potencializa qualquer uma das 10 habilidades sorteadas diretamente."; upg2Effect="effect_energy_leech"; upg2Name="Eco das Sombras"; upg2Desc="Recupera energia ao canalizar o poder emprestado das sombras." },
        @{ skillId="sombras_quimera_fusao"; stage="Mid"; kind="Active"; reqLv=1; upg1Effect="effect_lifesteal"; upg1Name="Fusao Perfeita"; upg1Desc="Fortalece a Quimera resultante da fusao de 1-3 sombras."; upg2Effect="effect_slow_chill"; upg2Name="Instabilidade Quimerica"; upg2Desc="Desacelera inimigos atingidos pelas habilidades fundidas." },
        @{ skillId="sombras_roda_adaptacao"; stage="Late"; kind="Keystone"; reqLv=1; upg1Effect="effect_shield_on_cast"; upg1Name="Oito Punhos"; upg1Desc="Concede barreira defensiva ao girar a Roda Dourada de adaptacao."; upg2Effect="effect_thorns_reflect"; upg2Name="Adaptacao Suprema"; upg2Desc="Aumenta a pressao defensiva enquanto a Roda esta ligada." },
        @{ skillId="sombras_jardim_quimera"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_energy_leech"; upg1Name="Pantano Profundo"; upg1Desc="Recupera energia enquanto todas as 10 Sombras lutam no dominio."; upg2Effect="effect_aoe_amplification"; upg2Name="Ecos Quimericos"; upg2Desc="Intensifica os golpes periodicos dentro do dominio sombrio." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_sombras_volt";  nameKey="br.br_sombras_volt.name";  descriptionKey="br.br_sombras_volt.desc";  anchorNodeId="var_dez_sombras_v1_sk_2"; requiredLeftMarkers=@("mk_shadow"); requiredRightMarkers=@("mk_volt");   emittedMarkers=@("mk_storm_hound"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_adapt_voto";    nameKey="br.br_adapt_voto.name";    descriptionKey="br.br_adapt_voto.desc";    anchorNodeId="var_dez_sombras_v1_sk_4"; requiredLeftMarkers=@("mk_adapt");  requiredRightMarkers=@("mk_vow");    emittedMarkers=@("mk_unbroken");    internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.25; triggeredSkillId=$null }
    )),
    (Add-PathVariant -IndId "ind_rainha_espelho" -VarId "var_rainha_espelho_v1" -Archetype "MimicryDuelist" -Markers @("mk_mimic", "mk_beam") -SkillChain @(
        @{ skillId="espelho_lamina_copiada"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_lifesteal"; upg1Name="Fluxo Reverso"; upg1Desc="Aumenta a cura vital e o dano da Mimica e da skill copiada."; upg2Effect="effect_crit_surge"; upg2Name="Corte Preciso"; upg2Desc="Eleva a chance de critico ao copiar e disparar tecnicas." },
        @{ skillId="espelho_decreto_vocal"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_aoe_amplification"; upg1Name="Eco Amplificado"; upg1Desc="Amplifica o impacto da onda sonica paralisante."; upg2Effect="effect_mark_detonator"; upg2Name="Palavra Absoluta"; upg2Desc="Aumenta o dano contra inimigos imobilizados pelo decreto." },
        @{ skillId="espelho_manifestacao_guardia"; stage="Mid"; kind="Active"; reqLv=1; upg1Effect="effect_shield_on_cast"; upg1Name="Vinculo Total"; upg1Desc="Reforca a protecao da Guardia quando ela aparece para defende-lo."; upg2Effect="effect_energy_leech"; upg2Name="Reserva Infinita"; upg2Desc="Amplifica a recuperacao de energia durante os contra-ataques da Guardia." },
        @{ skillId="espelho_raio_puro"; stage="Late"; kind="Keystone"; reqLv=1; upg1Effect="effect_aoe_amplification"; upg1Name="Convergencia Pura"; upg1Desc="Amplifica a largura e o dano massivo do Raio de Energia Pura."; upg2Effect="effect_execute_low_hp"; upg2Name="Ruptura Luminosa"; upg2Desc="Causa dano devastador extra em inimigos ja enfraquecidos." },
        @{ skillId="espelho_dominio_amor_verdadeiro"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_crit_surge"; upg1Name="Arsenal Infinito"; upg1Desc="Eleva o potencial critico das katanas aleatorias do Grimorio permanente."; upg2Effect="effect_shield_on_cast"; upg2Name="Laco Eterno"; upg2Desc="Concede barreira extra ao expandir o campo de katanas." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_espelho_cortes"; nameKey="br.br_espelho_cortes.name"; descriptionKey="br.br_espelho_cortes.desc"; anchorNodeId="var_rainha_espelho_v1_sk_2"; requiredLeftMarkers=@("mk_mimic"); requiredRightMarkers=@("mk_slash");  emittedMarkers=@("mk_copy_slash"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_raio_verbo";     nameKey="br.br_raio_verbo.name";     descriptionKey="br.br_raio_verbo.desc";     anchorNodeId="var_rainha_espelho_v1_sk_4"; requiredLeftMarkers=@("mk_beam");  requiredRightMarkers=@("mk_decree"); emittedMarkers=@("mk_echo_beam");  internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.24; triggeredSkillId=$null }
    )),
    (Add-PathVariant -IndId "ind_correntes_escarlate" -VarId "var_correntes_escarlate_v1" -Archetype "ChainVowMaster" -Markers @("mk_chain", "mk_scarlet") -SkillChain @(
        @{ skillId="escarlate_corrente_prisao"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_mark_detonator"; upg1Name="Elos Inquebraveis"; upg1Desc="Amplifica o impacto do puxao e a duracao do controle da Corrente Prisao."; upg2Effect="effect_slow_chill"; upg2Name="Peso do Julgamento"; upg2Desc="Desacelera o alvo preso pela corrente dourada." },
        @{ skillId="escarlate_corrente_cura"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_shield_on_cast"; upg1Name="Luz Restauradora"; upg1Desc="Adiciona escudo protetor apos a cura e purificacao da Corrente Sagrada."; upg2Effect="effect_energy_leech"; upg2Name="Folego do Voto"; upg2Desc="Reduz recarga e melhora sustentacao de energia ao purificar debuffs." },
        @{ skillId="escarlate_tempo_imperador"; stage="Mid"; kind="Keystone"; reqLv=1; upg1Effect="effect_lifesteal"; upg1Name="Dominio Escarlate"; upg1Desc="Drena parte do dano como cura para compensar o dreno vital do Tempo do Imperador."; upg2Effect="effect_crit_surge"; upg2Name="100% Eficiencia"; upg2Desc="Eleva o potencial critico de todas as correntes enquanto o modo esta ligado." },
        @{ skillId="escarlate_corrente_julgamento"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_execute_low_hp"; upg1Name="Sentenca Final"; upg1Desc="Amplifica drasticamente a detonacao da lamina no coracao de alvos feridos."; upg2Effect="effect_dot_burn"; upg2Name="Estigma Carmesim"; upg2Desc="Aplica dano residual apos a detonacao da Corrente de Julgamento." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_corrente_elastico"; nameKey="br.br_corrente_elastico.name"; descriptionKey="br.br_corrente_elastico.desc"; anchorNodeId="var_correntes_escarlate_v1_sk_1"; requiredLeftMarkers=@("mk_chain");   requiredRightMarkers=@("mk_tether"); emittedMarkers=@("mk_dual_bind");   internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_escarlate_palmas";  nameKey="br.br_escarlate_palmas.name";  descriptionKey="br.br_escarlate_palmas.desc";  anchorNodeId="var_correntes_escarlate_v1_sk_4"; requiredLeftMarkers=@("mk_scarlet"); requiredRightMarkers=@("mk_palm");   emittedMarkers=@("mk_crimson_zen"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.24; triggeredSkillId=$null }
    )),
    (Add-PathVariant -IndId "ind_cem_palmas" -VarId "var_cem_palmas_v1" -Archetype "GoldenColossus" -Markers @("mk_palm", "mk_zen") -SkillChain @(
        @{ skillId="palmas_primeira_mao"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_aoe_amplification"; upg1Name="Golpe Divino"; upg1Desc="Amplifica o impacto e o atordoamento da Primeira Mao."; upg2Effect="effect_crit_surge"; upg2Name="Velocidade da Prece"; upg2Desc="Aumenta a chance de critico e reduz o tempo de recarga." },
        @{ skillId="palmas_terceira_mao"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_dash_momentum"; upg1Name="Onda de Choque"; upg1Desc="Concede impulso apos esmagar inimigos com a Terceira Mao."; upg2Effect="effect_execute_low_hp"; upg2Name="Esmagamento Total"; upg2Desc="Amplifica o bonus de colisao contra paredes da Terceira Mao." },
        @{ skillId="palmas_nonagesima_nona"; stage="Mid"; kind="Keystone"; reqLv=1; upg1Effect="effect_crit_surge"; upg1Name="Tempestade Dourada"; upg1Desc="Eleva o potencial critico da sequencia de 6 impactos ultra-rapidos."; upg2Effect="effect_energy_leech"; upg2Name="Fluxo Meditativo"; upg2Desc="Recupera parte da energia gasta durante a rajada das 99 palmas." },
        @{ skillId="palmas_mao_zero"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_aoe_amplification"; upg1Name="Luz Suprema"; upg1Desc="Amplifica a escala do feixe solar de acordo com a energia drenada."; upg2Effect="effect_shield_on_cast"; upg2Name="Ultima Oracao"; upg2Desc="Concede protecao defensiva durante a canalizacao da Mao Zero." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_palmas_impacto"; nameKey="br.br_palmas_impacto.name"; descriptionKey="br.br_palmas_impacto.desc"; anchorNodeId="var_cem_palmas_v1_sk_2"; requiredLeftMarkers=@("mk_palm"); requiredRightMarkers=@("mk_impact"); emittedMarkers=@("mk_titan_blow");  internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_zen_chama";      nameKey="br.br_zen_chama.name";      descriptionKey="br.br_zen_chama.desc";      anchorNodeId="var_cem_palmas_v1_sk_4"; requiredLeftMarkers=@("mk_zen");  requiredRightMarkers=@("mk_flame");  emittedMarkers=@("mk_solar_pyre");  internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.25; triggeredSkillId=$null }
    )),
    (Add-PathVariant -IndId "ind_verbo_abissal" -VarId "var_verbo_abissal_v1" -Archetype "AbyssalWordcaster" -Markers @("mk_decree", "mk_abyss") -SkillChain @(
        @{ skillId="abissal_chuva_espadas"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_crit_surge"; upg1Name="Tempestade de Aco"; upg1Desc="Aumenta o potencial critico da rajada de 4 espadas invocadas."; upg2Effect="effect_dot_burn"; upg2Name="Laminas Sombrias"; upg2Desc="Aplica dano residual sombrio em alvos atingidos pela chuva de espadas." },
        @{ skillId="abissal_decreto_retorne"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_thorns_reflect"; upg1Name="Eco Imperativo"; upg1Desc="Amplifica o dano refletido e o escudo da barreira do Decreto Retorne."; upg2Effect="effect_energy_leech"; upg2Name="Palavra Soberana"; upg2Desc="Reduz recarga e melhora eficiencia de energia ao refletir golpes." },
        @{ skillId="abissal_massa_devoradora"; stage="Mid"; kind="Keystone"; reqLv=1; upg1Effect="effect_lifesteal"; upg1Name="Fome do Submundo"; upg1Desc="Intensifica a drenagem vital e de energia da Massa Devoradora."; upg2Effect="effect_slow_chill"; upg2Name="Miasma Pegajoso"; upg2Desc="Agrava a lentidao dos inimigos presos no miasma roxo." },
        @{ skillId="abissal_tridente_submundo"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_execute_low_hp"; upg1Name="Lanca Profana"; upg1Desc="Amplifica o dano perfurante que ignora escudos contra alvos enfraquecidos."; upg2Effect="effect_aoe_amplification"; upg2Name="Fenda do Submundo"; upg2Desc="Aumenta o impacto destrutivo da lanca ao atravessar barreiras." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_verbo_mimic";   nameKey="br.br_verbo_mimic.name";   descriptionKey="br.br_verbo_mimic.desc";   anchorNodeId="var_verbo_abissal_v1_sk_2"; requiredLeftMarkers=@("mk_decree"); requiredRightMarkers=@("mk_mimic"); emittedMarkers=@("mk_command_duo"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_abissal_swarm"; nameKey="br.br_abissal_swarm.name"; descriptionKey="br.br_abissal_swarm.desc"; anchorNodeId="var_verbo_abissal_v1_sk_4"; requiredLeftMarkers=@("mk_abyss");  requiredRightMarkers=@("mk_swarm"); emittedMarkers=@("mk_void_tide");   internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.24; triggeredSkillId=$null }
    ))
)

$w2VarJson = ($w2Variants | ConvertTo-Json -Depth 12)
$w2VarJson = [regex]::Replace($w2VarJson, '"(parentNodeIds|producedMarkers|requiredLeftMarkers|requiredRightMarkers|emittedMarkers)":\s*\{\s*\}', '"$1": []')
$w2VarJson = [regex]::Replace($w2VarJson, '"(parentNodeIds|producedMarkers|requiredLeftMarkers|requiredRightMarkers|emittedMarkers)":\s*"([^"]+)"', '"$1": ["$2"]')
$w2VarJson | Set-Content "data/customization/individualities/variants/wave2_anime_variants.json" -Encoding UTF8

# ==============================================================================
# 4. MERGE CLEAN ANTI-IP PT-BR I18N ENTRIES (data/i18n/pt-BR.json)
# ==============================================================================
$i18nPath = "data/i18n/pt-BR.json"
$i18nJson = Get-Content $i18nPath -Raw | ConvertFrom-Json
$i18nDict = [ordered]@{}
foreach ($prop in $i18nJson.PSObject.Properties) { $i18nDict[$prop.Name] = $prop.Value }

$w2PublicStrings = [ordered]@{
    "ind.acervo_espirito.name"     = "Acervo Espiritual"
    "ind.acervo_espirito.desc"     = "Absorcao de espiritos em esferas, enxames rastejantes, exercito de espectros e fusao na Espiral Maxima."
    "ind.dez_sombras.name"         = "Dez Sombras"
    "ind.dez_sombras.desc"         = "Invocacoes nascidas da sombra: lobo feroz, ave trovejante, jardim sombrio e o General da Roda Dourada adaptativa."
    "ind.rainha_espelho.name"      = "Rainha & Espelho"
    "ind.rainha_espelho.desc"      = "Manifestacao da Guardia espectral, decreto vocal paralisante, lamina de fluxo reverso e raio de energia pura."
    "ind.correntes_escarlate.name" = "Correntes Escarlate"
    "ind.correntes_escarlate.desc" = "Cinco correntes juramentadas: prisao dourada, cura purificadora, julgamento atrasado e o modo Tempo do Imperador."
    "ind.cem_palmas.name"          = "Cem Palmas Douradas"
    "ind.cem_palmas.desc"          = "Golpes colossais de palmas douradas em velocidade sobre-humana, culminando no feixe solar da Mao Zero."
    "ind.verbo_abissal.name"       = "Verbo Abissal"
    "ind.verbo_abissal.desc"       = "Magia imperativa da palavra: tempestade de espadas, barreira reflexiva, tridente perfura-escudos e miasma devorador."

    "var.var_acervo_espirito_v1.name"     = "Maestria do Acervo"
    "var.var_acervo_espirito_v1.summary"  = "Acumule espiritos e funda o exercito inteiro na Espiral Maxima."
    "var.var_acervo_espirito_v1.arc"      = "Esfera e Centopeias -> Exercito -> Espiral Maxima."
    "var.var_dez_sombras_v1.name"         = "Maestria das Sombras"
    "var.var_dez_sombras_v1.summary"      = "Versatilidade tatica de invocacoes culminando no guardiao adaptativo."
    "var.var_dez_sombras_v1.arc"          = "Lobo e Ave -> Jardim de Sombras -> General da Roda."
    "var.var_rainha_espelho_v1.name"      = "Maestria do Espelho"
    "var.var_rainha_espelho_v1.summary"   = "Combate hibrido com decreto sonico, cura em combate e raio supremo."
    "var.var_rainha_espelho_v1.arc"       = "Lamina e Decreto -> Manifestacao -> Raio de Energia Pura."
    "var.var_correntes_escarlate_v1.name" = "Maestria das Correntes"
    "var.var_correntes_escarlate_v1.summary" = "Controle, cura e execucao amplificados pelo Tempo do Imperador."
    "var.var_correntes_escarlate_v1.arc"  = "Prisao e Cura -> Tempo do Imperador -> Julgamento."
    "var.var_cem_palmas_v1.name"          = "Maestria das Palmas"
    "var.var_cem_palmas_v1.summary"       = "Impactos dourados incessantes e descarga total na Mao Zero."
    "var.var_cem_palmas_v1.arc"           = "1a e 3a Mao -> 99a Mao -> Mao Zero."
    "var.var_verbo_abissal_v1.name"       = "Maestria do Verbo"
    "var.var_verbo_abissal_v1.summary"    = "Controle por decreto, reflexao de dano e dreno em area."
    "var.var_verbo_abissal_v1.arc"        = "Espadas e Retorne -> Massa Devoradora -> Tridente."

    "skill.acervo_esfera_absorcao.name"        = "Esfera de Absorcao"
    "skill.acervo_esfera_absorcao.desc"        = "Captura qualquer criatura enfraquecida (<=40% HP ou 10 niveis abaixo) em uma esfera sombria: ela entra permanentemente no seu Acervo com todas as suas habilidades originais ate morrer."
    "skill.acervo_enxame_centopeias.name"      = "Liberar Espirito Capturado"
    "skill.acervo_enxame_centopeias.desc"      = "Invoca uma criatura capturada do seu Acervo no ponto alvo com todas as habilidades originais dela. Sem limite de quantidade e sem tempo: permanece com voce ate morrer! (Use /acervo para listar)"
    "skill.acervo_exercito_maldicoes.name"     = "Exercito do Acervo (Liberar/Recolher)"
    "skill.acervo_exercito_maldicoes.desc"     = "Sem tempo de recarga (0s CD, 0 Mana): canaliza por 1,5s para invocar TODAS as criaturas capturadas da sua reserva de uma vez (sem limite!). Se todas ja estiverem em campo, recolhe as sobreviventes INSTANTANEAMENTE (0s) de volta ao Acervo."
    "skill.acervo_espiral_maxima.name"         = "Tecnica Maxima: Espiral"
    "skill.acervo_espiral_maxima.desc"         = "Sacrifica permanentemente TODAS as criaturas capturadas atualmente invocadas em campo em um feixe espiral colossal (+30% por criatura + bonus por nivel) e absorve a soma de TODOS os atributos e status delas (HP, Mana, Ataque, Defesa, Forca, Agilidade, Critico, Recarga e Regeneracao) por 20s!"

    "skill.sombras_invocar_shikigami.name"     = "Invocar uma das Dez Sombras"
    "skill.sombras_invocar_shikigami.desc"     = "Invoca 1 das 10 Sombras canonicas por 30s (apenas 1 sombra ativa por vez; multi-entidades como Caes 2x, Sapos 2x e Coelhos 5x nascem juntas), cada uma com sprite unico e habilidade propria!"
    "skill.sombras_quimera_fusao.name"         = "Quimera das Sombras"
    "skill.sombras_quimera_fusao.desc"         = "Invoca por 30s uma Sombra Quimerica que funde aleatoriamente os atributos e habilidades de 1 a 3 das Dez Sombras!"
    "skill.sombras_habilidade_emprestada.name" = "Fluxo das Dez Sombras"
    "skill.sombras_habilidade_emprestada.desc" = "Sorteia aleatoriamente 1 das 10 habilidades canonicas (uma de cada sombra) e a executa diretamente sobre o alvo!"
    "skill.sombras_jardim_quimera.name"        = "Expansao: Jardim de Sombras"
    "skill.sombras_jardim_quimera.desc"        = "Alaga raio 6 em sombras vivas por 12s e INVOCA TODAS AS 10 SOMBRAS AO MESMO TEMPO dentro do dominio!"
    "skill.sombras_roda_adaptacao.name"        = "Roda Dourada da Adaptacao"
    "skill.sombras_roda_adaptacao.desc"        = "Ativa Passiva (Ligar/Desligar): consome 10->30 Fluxo/s girando a Roda Dourada; adapta especificamente a cada elemento/skill recebida (30% -> 60% -> 85% -> 100% IMUNE) + cura 12% HP a cada giro!"

    "skill.espelho_manifestacao_guardia.name"  = "Manifestacao da Guardia"
    "skill.espelho_manifestacao_guardia.desc"  = "Passiva Reativa (0 Mana): sempre que voce sofre um ataque, a Guardia aparece automaticamente por 15s (poder massivo e ataques em ate 5 inimigos simultaneos!), reduzindo em 20% todo dano recebido!"
    "skill.espelho_decreto_vocal.name"         = "Decreto Vocal: Parar"
    "skill.espelho_decreto_vocal.desc"         = "Projeta onda sonica imperativa em cone que paralisa imediatamente todos os inimigos atingidos por 1,5s."
    "skill.espelho_lamina_copiada.name"        = "Mimica: Copia & Katana"
    "skill.espelho_lamina_copiada.desc"        = "Corte com cura reversa que COPIA a ultima skill do inimigo (salva permanentemente no Grimorio mesmo apos morrer!). O proximo uso dispara exatamente a skill copiada!"
    "skill.espelho_raio_puro.name"             = "Raio de Energia Pura"
    "skill.espelho_raio_puro.desc"             = "Canaliza 0,65s e dispara feixe rosa-carmesim massivo por 9 SQMs arremessando inimigos; +45% poder com a Guardia ativa!"
    "skill.espelho_dominio_amor_verdadeiro.name" = "Expansao: Campo de Katanas"
    "skill.espelho_dominio_amor_verdadeiro.desc" = "Expande campo de katanas (raio 6, 9s): a cada 1s sorteia e conjura uma skill aleatoria dentre TODAS as skills que voce ja copiou em toda a vida do personagem!"

    "skill.escarlate_tempo_imperador.name"     = "Tempo do Imperador"
    "skill.escarlate_tempo_imperador.desc"     = "Ativa Passiva (Ligar/Desligar): reserva 15% da Vida Maxima e drena 12->32 HP/s (para em 25 HP) concedendo 100% eficiencia: +45% em TODAS as Correntes, +25% dano, +20% vel., +35% Duracao/Potencia de Buffs e Debuffs, +25% Armadura/Res. Magica e +25% Tenacidade."
    "skill.escarlate_corrente_prisao.name"     = "Corrente Prisao"
    "skill.escarlate_corrente_prisao.desc"     = "Acorrenta o alvo por 4s com elo dourado, prendendo-o e aplicando Silencio Total (bloqueia qualquer skill e derruba escudos/toggles do alvo)!"
    "skill.escarlate_corrente_cura.name"       = "Corrente Sagrada"
    "skill.escarlate_corrente_cura.desc"       = "Restaura grande parcela de Vida imediatamente e purifica stuns, lentidoes e efeitos de dano continuo (utilizavel mesmo sob stun!)."
    "skill.escarlate_corrente_julgamento.name" = "Corrente de Julgamento"
    "skill.escarlate_corrente_julgamento.desc" = "Crava sentenca no coracao do alvo por 6s: se o alvo tentar usar QUALQUER skill ou fugir (>2 SQMs), e executado instantaneamente ignorando escudos e defesa!"

    "skill.palmas_primeira_mao.name"           = "Primeira Mao"
    "skill.palmas_primeira_mao.desc"           = "Palma dourada gigante cai verticalmente do ceu esmagando area 3x3 com impacto e atordoamento."
    "skill.palmas_terceira_mao.name"           = "Terceira Mao"
    "skill.palmas_terceira_mao.desc"           = "Duas palmas douradas colidem em onda de choque frontal arremessando inimigos 5 SQMs com bonus em paredes."
    "skill.palmas_nonagesima_nona.name"        = "Nonagesima Nona Mao"
    "skill.palmas_nonagesima_nona.desc"        = "Rajada relampago de 6 impactos dourados (acelera ate 2x com sua Velocidade de Ataque!), culminando em empurrao brutal de 4 SQMs com wall-slam e +25% Penetracao de Defesa no 6o golpe."
    "skill.palmas_mao_zero.name"               = "Mao Zero"
    "skill.palmas_mao_zero.desc"               = "Drena TODA a energia restante para disparar feixe solar colossal de 9 SQMs que ignora escudos e causa exaustao apos o disparo."

    "skill.abissal_chuva_espadas.name"         = "Tempestade de Espadas"
    "skill.abissal_chuva_espadas.desc"         = "Fixa uma zona estacionaria (raio 3) no ponto onde o inimigo estava: chovem espadas continuamente durante 5 segundos dentro da area (nao persegue o alvo)."
    "skill.abissal_decreto_retorne.name"       = "Decreto: Retorne!"
    "skill.abissal_decreto_retorne.desc"       = "Erga selo reflexivo por 3s: repele inimigos proximos e reflete 115% dos golpes recebidos de volta ao atacante!"
    "skill.abissal_tridente_submundo.name"     = "Tridente do Submundo"
    "skill.abissal_tridente_submundo.desc"     = "Conjura lanca carmesim do submundo por 7 SQMs que atravessa paredes temporarias e IGNORA escudos e armaduras!"
    "skill.abissal_massa_devoradora.name"      = "Massa Devoradora"
    "skill.abissal_massa_devoradora.desc"      = "Ativa Passiva (Ligar/Desligar): miasma roxo vivo em raio 4 que desacelera inimigos e drena Vida + Energia a cada 0,5s curando voce. Consome 10->26 Fluxo/s."

    "speech.acervo_exercito"    = "Surjam, espiritos do meu acervo!"
    "speech.acervo_espiral"     = "Tecnica Maxima... Espiral!"
    "speech.sombras_quimera"    = "Poco do Abismo... Quimera!"
    "speech.sombras_jardim"     = "Expansao de Dominio: Jardim de Sombras!"
    "speech.espelho_nao_se_mova"= "NAO SE MOVA!"
    "speech.espelho_raio_puro"  = "Amor puro... libere tudo!"
    "speech.espelho_dominio"    = "Expansao de Dominio: Campo de Katanas!"
    "speech.escarlate_julgamento" = "Respeite a sentenca ou pereca!"
    "speech.palmas_99"          = "Nonagesima Nona Mao!"
    "speech.palmas_zero"        = "Mao Zero... Luz Absoluta!"
    "speech.abissal_espadas"    = "Tempestade de Espadas!"
    "speech.abissal_retorne"    = "Retorne!"
    "speech.abissal_tridente"   = "Apareca... Tridente do Submundo!"
    "vow.ritual_general.desc"   = "Ritual de subjugacao: sacrifica 12% da vida e amplia dano sofrido em 15% para invocar o guardiao adaptativo."
    "vow.mao_zero.desc"         = "Consome toda a energia restante e impede autocura temporaria em troca de feixe solar perfurante."

    "br.br_acervo_sombras.name"     = "Legiao das Sombras"
    "br.br_acervo_sombras.desc"     = "Sinergia entre enxames espirituais e invocacoes sombrias (+24% dano em combo)."
    "br.br_espiral_spatial.name"    = "Vortice Dimensional"
    "br.br_espiral_spatial.desc"    = "Sinergia entre espiral concentrada e controle espacial (+24% dano em combo)."
    "br.br_sombras_volt.name"       = "Matilha Trovejante"
    "br.br_sombras_volt.desc"       = "Sinergia entre sombras e descargas eletricas (+22% dano em combo)."
    "br.br_adapt_voto.name"         = "Voto Inquebravel"
    "br.br_adapt_voto.desc"         = "Sinergia entre adaptacao absoluta e votos de poder (+25% dano em combo)."
    "br.br_espelho_cortes.name"     = "Lamina Mimica"
    "br.br_espelho_cortes.desc"     = "Sinergia entre mimetismo e cortes direcionais (+22% dano em combo)."
    "br.br_raio_verbo.name"         = "Eco de Comando"
    "br.br_raio_verbo.desc"         = "Sinergia entre feixe puro e decretos imperativos (+24% dano em combo)."
    "br.br_corrente_elastico.name"  = "Prisao Elastica"
    "br.br_corrente_elastico.desc"  = "Sinergia entre correntes douradas e fios elasticos (+22% dano em combo)."
    "br.br_escarlate_palmas.name"   = "Olhos da Prece"
    "br.br_escarlate_palmas.desc"   = "Sinergia entre modo escarlate e palmas douradas (+24% dano em combo)."
    "br.br_palmas_impacto.name"     = "Impacto Titanico"
    "br.br_palmas_impacto.desc"     = "Sinergia entre palmas colossais e golpes fisicos (+22% dano em combo)."
    "br.br_zen_chama.name"          = "Pira Solar"
    "br.br_zen_chama.desc"          = "Sinergia entre meditacao solar e chamas divinas (+25% dano em combo)."
    "br.br_verbo_mimic.name"        = "Dueto Imperativo"
    "br.br_verbo_mimic.desc"        = "Sinergia entre palavras de comando e mimetismo (+22% dano em combo)."
    "br.br_abissal_swarm.name"      = "Mare do Abismo"
    "br.br_abissal_swarm.desc"      = "Sinergia entre miasma abissal e legioes espirituais (+24% dano em combo)."
}

foreach ($kv in $w2PublicStrings.GetEnumerator()) { $i18nDict[$kv.Key] = $kv.Value }
foreach ($kv in $i18nAdditions.GetEnumerator()) { $i18nDict[$kv.Key] = $kv.Value }
$i18nDict | ConvertTo-Json -Depth 4 | Set-Content $i18nPath -Encoding UTF8

# ==============================================================================
# 5. UPDATE GITIGNORED LOCAL ANIME OVERLAY (data/i18n/pt-BR.local.json)
# ==============================================================================
$localPath = "data/i18n/pt-BR.local.json"
$localDict = [ordered]@{}
if (Test-Path $localPath) {
    $existingLocal = Get-Content $localPath -Raw | ConvertFrom-Json
    foreach ($prop in $existingLocal.PSObject.Properties) { $localDict[$prop.Name] = $prop.Value }
}

$w2LocalAnimeStrings = [ordered]@{
    "ind.acervo_espirito.name"     = "Suguru Geto — Manipulacao de Maldicoes"
    "ind.acervo_espirito.desc"     = "Tecnica Inata de Suguru Geto: Absorcao em Esfera, Enxame de Centopeias, Exercito de Maldicoes e Tecnica Maxima: Uzumaki."
    "ind.dez_sombras.name"         = "Megumi Fushiguro — Tecnica das Dez Sombras"
    "ind.dez_sombras.desc"         = "Tecnica Inata de Megumi Fushiguro: Caes Divinos, Nue, Jardim das Sombras Quimericas e General Divino Mahoraga."
    "ind.rainha_espelho.name"      = "Yuta Okkotsu — Rika & Copia (Mimica)"
    "ind.rainha_espelho.desc"      = "Tecnica de Yuta Okkotsu: Manifestacao Total da Rika, Fala Amaldicoada, Katana com Energia Reversa e Raio de Amor Puro."
    "ind.correntes_escarlate.name" = "Kurapika — Correntes & Emperor Time"
    "ind.correntes_escarlate.desc" = "Hatsu de Kurapika: Emperor Time (Olhos Escarlate), Chain Jail, Holy Chain e Judgment Chain."
    "ind.cem_palmas.name"          = "Isaac Netero — Hyakushiki Kannon"
    "ind.cem_palmas.desc"          = "Hatsu de Isaac Netero: 100-Type Guanyin Bodhisattva — Primeira Mao, Terceira Mao, Nonagesima Nona Mao e Mao Zero."
    "ind.verbo_abissal.name"       = "Zagred — Magia da Palavra (Kotodama)"
    "ind.verbo_abissal.desc"       = "Magia da Palavra do Demonio Zagred: Tempestade de Espadas, Decreto Retorne!, Tridente do Submundo e Massa Devoradora."

    "var.var_acervo_espirito_v1.name"     = "Suguru Geto (Uzumaki)"
    "var.var_dez_sombras_v1.name"         = "Megumi Fushiguro (Mahoraga)"
    "var.var_rainha_espelho_v1.name"      = "Yuta Okkotsu (Rika)"
    "var.var_correntes_escarlate_v1.name" = "Kurapika (Emperor Time)"
    "var.var_cem_palmas_v1.name"          = "Isaac Netero (Kannon)"
    "var.var_verbo_abissal_v1.name"       = "Zagred (Kotodama Maho)"

    "skill.acervo_esfera_absorcao.name"        = "Jurei Sojutsu: Absorver Maldicao"
    "skill.acervo_esfera_absorcao.desc"        = "Captura qualquer monstro enfraquecido (<=40% HP ou 10 niveis abaixo) em uma esfera negra: a maldicao fica com Geto permanentemente com TODAS as habilidades que tinha ate morrer."
    "skill.acervo_enxame_centopeias.name"      = "Invocar Maldicao Capturada"
    "skill.acervo_enxame_centopeias.desc"      = "Invoca 1 maldicao capturada do seu Acervo com a mesma aparencia, atributos e skills originais. Sem limite de quantidade e sem tempo: luta com voce ate morrer! (Digite /acervo no chat)"
    "skill.acervo_exercito_maldicoes.name"     = "Desfile Noturno: Liberar/Recolher"
    "skill.acervo_exercito_maldicoes.desc"     = "Sem cooldown (0s CD, 0 Mana): canaliza por 1,5s para invocar TODAS as maldicoes capturadas da sua reserva ao mesmo tempo (sem limite!). Se todas ja estiverem fora, recolhe as sobreviventes INSTANTANEAMENTE (0s) de volta ao Acervo."
    "skill.acervo_espiral_maxima.name"         = "Gokuban: Uzumaki"
    "skill.acervo_espiral_maxima.desc"         = "Tecnica Maxima de Geto: sacrifica permanentemente TODAS as maldicoes capturadas em campo em um vortex espiral devastador (+30% dano por maldicao + bonus por nivel) e absorve a soma de TODOS os atributos e status delas (HP, Mana, Ataque, Defesa, Forca, Agilidade, Critico, Recarga e Regeneracao) por 20s!"

    "skill.sombras_invocar_shikigami.name"     = "Dez Sombras: Invocar Shikigami"
    "skill.sombras_invocar_shikigami.desc"     = "Invoca 1 das 10 Sombras canonicas por 30s (Caes Divinos 2x, Nue, Orochi, Sapos 2x, Elefante Maximo, Coelhos 5x, Cervo Redondo, Touro Perfurante, Tigre Funebre ou Mahoraga), cada uma com sprite unico e poder fiel!"
    "skill.sombras_quimera_fusao.name"         = "Poco do Abismo: Quimera"
    "skill.sombras_quimera_fusao.desc"         = "Invoca por 30s uma Quimera fundindo aleatoriamente o poder e as habilidades de 1 a 3 das Dez Sombras!"
    "skill.sombras_habilidade_emprestada.name" = "Tecnica das Dez Sombras: Canalizar"
    "skill.sombras_habilidade_emprestada.desc" = "Sorteia aleatoriamente 1 das 10 habilidades canonicas (uma de cada sombra) e a dispara diretamente!"
    "skill.sombras_jardim_quimera.name"        = "Jardim das Sombras Quimericas"
    "skill.sombras_jardim_quimera.desc"        = "Expansao de Dominio de Megumi (Kango An'eitei): alaga raio 6 por 12s invocando TODAS AS 10 SOMBRAS AO MESMO TEMPO!"
    "skill.sombras_roda_adaptacao.name"        = "Roda de Mahoraga (Adaptacao)"
    "skill.sombras_roda_adaptacao.desc"        = "Ativa Passiva (Ligar/Desligar): consome 10->30 Fluxo/s girando a Roda Dourada de Mahoraga; adapta especificamente a cada elemento/skill recebida (30% -> 60% -> 85% -> 100% IMUNE) + cura 12% HP a cada giro!"

    "skill.espelho_manifestacao_guardia.name"  = "Manifestacao Total: Rika"
    "skill.espelho_manifestacao_guardia.desc"  = "Passiva Reativa (0 Mana): sempre que Yuta sofre um ataque, Rika aparece automaticamente por 15s (forca colossal e golpes em ate 5 inimigos por vez!), reduzindo em 20% todo dano sofrido!"
    "skill.espelho_decreto_vocal.name"         = "Fala Amaldicoada: Nao se Mova!"
    "skill.espelho_decreto_vocal.desc"         = "Tecnica copiada por Yuta: grito amplificado com selos de cobra que congela todos os inimigos no cone por 1,5s."
    "skill.espelho_lamina_copiada.name"        = "Copia (Mimica) & Katana"
    "skill.espelho_lamina_copiada.desc"        = "Corte com energia reversa que COPIA a ultima skill do inimigo (gravada permanentemente mesmo apos morrer!). O proximo uso dispara exatamente a skill copiada!"
    "skill.espelho_raio_puro.name"             = "Love Beam (Raio de Amor Puro)"
    "skill.espelho_raio_puro.desc"             = "Feixe colossal de amor puro de Yuta & Rika por 9 SQMs; +45% potencia enquanto Rika estiver manifestada!"
    "skill.espelho_dominio_amor_verdadeiro.name" = "Amor Verdadeiro e Mutuo (Shingan Soai)"
    "skill.espelho_dominio_amor_verdadeiro.desc" = "Expansao de Dominio de Yuta: campo de katanas (raio 6, 9s) que sorteia e conjura a cada 1s skills aleatorias dentre TODAS que Yuta ja copiou na vida inteira!"

    "skill.escarlate_tempo_imperador.name"     = "Emperor Time (Olhos Escarlate)"
    "skill.escarlate_tempo_imperador.desc"     = "Ativa Passiva (Ligar/Desligar): reserva 15% da Vida Maxima e drena 12->32 HP/s (min 25 HP) concedendo 100% eficiencia (+45% Correntes, +25% dano, +20% vel., +35% Duracao/Potencia de Buffs/Debuffs, +25% Armadura/Res. Magica e +25% Tenacidade)."
    "skill.escarlate_corrente_prisao.name"     = "Chain Jail (Zetsu Forcado)"
    "skill.escarlate_corrente_prisao.desc"     = "Corrente do dedo medio de Kurapika: aprisiona o alvo por 4s forcando Zetsu (bloqueia TODAS as skills e derruba escudos/toggles do alvo)!"
    "skill.escarlate_corrente_cura.name"       = "Holy Chain (Corrente Sagrada)"
    "skill.escarlate_corrente_cura.desc"       = "Corrente do polegar de Kurapika: cura instantaneamente grande quantidade de HP e purifica todos os debuffs (utilizavel mesmo sob stun!)."
    "skill.escarlate_corrente_julgamento.name" = "Judgment Chain (Sentenca no Coracao)"
    "skill.escarlate_corrente_julgamento.desc" = "Corrente do dedo minimo de Kurapika: crava sentenca de 6s no coracao do alvo — se tentar usar skill ou andar >2 SQMs, esmaga o coracao ignorando escudos!"

    "skill.palmas_primeira_mao.name"           = "Hyakushiki Kannon: 1a Mao"
    "skill.palmas_primeira_mao.desc"           = "Primeira Mao do Bodhisattva de Netero: palma dourada gigante esmaga area 3x3 com stun."
    "skill.palmas_terceira_mao.name"           = "Hyakushiki Kannon: 3a Mao"
    "skill.palmas_terceira_mao.desc"           = "Terceira Mao de Netero: palmas gemeas colidem arremessando inimigos 5 SQMs com bonus em paredes."
    "skill.palmas_nonagesima_nona.name"        = "Hyakushiki Kannon: 99a Mao"
    "skill.palmas_nonagesima_nona.desc"        = "Nonagesima Nona Mao de Netero: rajada de 6 golpes dourados (acelera ate 2x com sua Velocidade de Ataque!), arremessando o alvo 4 SQMs com +25% Penetracao de Defesa no 6o golpe!"
    "skill.palmas_mao_zero.name"               = "Hyakushiki Kannon: Mao Zero"
    "skill.palmas_mao_zero.desc"               = "Mao Zero de Netero: converte TODA a aura restante em feixe solar perfurante de 9 SQMs, seguido de exaustao."

    "skill.abissal_chuva_espadas.name"         = "Kotodama: Tempestade de Espadas"
    "skill.abissal_chuva_espadas.desc"         = "Zagred pronuncia 'Tempestade de Espadas': fixa zona estacionaria (raio 3) no ponto do inimigo onde chovem espadas continuamente por 5s!"
    "skill.abissal_decreto_retorne.name"       = "Kotodama: Retorne!"
    "skill.abissal_decreto_retorne.desc"       = "Zagred ordena 'Retorne!': reflete 115% dos ataques recebidos por 3s de volta ao atacante com repulsao!"
    "skill.abissal_tridente_submundo.name"     = "Tridente do Submundo"
    "skill.abissal_tridente_submundo.desc"     = "Lanca do Submundo de Zagred: perfura 7 SQMs ignorando escudos e destruindo barreiras temporarias."
    "skill.abissal_massa_devoradora.name"      = "Massa Devoradora do Submundo"
    "skill.abissal_massa_devoradora.desc"      = "Ativa Passiva (Ligar/Desligar): miasma roxo com olhos e bocas do submundo em raio 4 que desacelera e drena HP + Mana a cada 0,5s curando Zagred. Consome 10->26 Fluxo/s."

    "speech.acervo_exercito"    = "Saia, exercito de maldicoes!"
    "speech.acervo_espiral"     = "Gokuban... UZUMAKI!"
    "speech.sombras_quimera"    = "Seiteishirazu (Poco do Abismo)!"
    "speech.sombras_jardim"     = "Ryoiki Tenkai: Kango An'eitei!"
    "speech.espelho_nao_se_mova"= "Tomare! (NAO SE MOVA!)"
    "speech.espelho_raio_puro"  = "Isso e amor puro... RIKA!"
    "speech.espelho_dominio"    = "Ryoiki Tenkai: Shingan Soai!"
    "speech.escarlate_julgamento" = "Judgment Chain! Obedeca ou morra!"
    "speech.palmas_99"          = "Hyakushiki Kannon: Kyujuku no Te!"
    "speech.palmas_zero"        = "Zero no Te!"
    "speech.abissal_espadas"    = "Tempestade de Espadas!"
    "speech.abissal_retorne"    = "RETORNE!"
    "speech.abissal_tridente"   = "Lanca do Submundo!"
}

foreach ($kv in $w2LocalAnimeStrings.GetEnumerator()) { $localDict[$kv.Key] = $kv.Value }
$localDict | ConvertTo-Json -Depth 4 | Set-Content $localPath -Encoding UTF8

Write-Output "=== WAVE 2 CATALOG GENERATED: 24 Skills | 12 Total Individualities | 72 New Tree Nodes | 12 New Bridges | Anti-IP + Local Overlay Updated ==="
