Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

# 1. Remove ALL legacy player skill files and legacy tree variant packs (Clean Slate!)
$legacySkillFiles = @(
    "data/skills/starter_skills.json",
    "data/skills/tactical_dsl_skills.json",
    "data/skills/priority_top5_pack.json",
    "data/skills/canonical_13_expansion_pack.json",
    "data/skills/composable_55_mastery_pack.json",
    "data/skills/pilot_jjk_ratio_skills.json",
    "data/skills/item_exclusive_skills.json",
    "data/skills/passive_activation_skills.json",
    "data/skills/hxh_canonical_skills.json",
    "data/skills/jjk_canonical_skills.json"
)
foreach ($f in $legacySkillFiles) {
    if (Test-Path $f) { Remove-Item -Path $f -Force }
}

$legacyVariantFiles = @(
    "data/customization/individualities/variants/variants_pack_1.json",
    "data/customization/individualities/variants/variants_pack_2.json",
    "data/customization/individualities/variants/variants_pack_3.json",
    "data/customization/individualities/variants/variants_pack_hxh.json",
    "data/customization/individualities/variants/variants_pack_jjk.json",
    "data/customization/individualities/variants/variants_pack_pilot.json"
)
foreach ($f in $legacyVariantFiles) {
    if (Test-Path $f) { Remove-Item -Path $f -Force }
}

function New-Visual {
    param(
        [string]$Arch, [string]$C1, [string]$C2, [string]$C3, [int]$Seed,
        [string]$AssetId, [object]$SecAssetId = $null,
        [string]$Anchor = "CenterpieceWorld", [string]$Blend = "Additive",
        [double]$WorldScale = 2.2, [int]$ShakePx = 0, [int]$ShakeMs = 0,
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

# ==============================================================================
# 2. JJK ULTRA-FAITHFUL SKILLS (12 Skills: Gojo 5, Sukuna 4, Yuji 3)
# ==============================================================================
$jjkSkills = @(
    # --- GOJO (Infinito Espacial) ---
    [ordered]@{
        id = "infinito_barreira_assintotica"
        nameKey = "skill.infinito_barreira_assintotica.name"
        descriptionKey = "skill.infinito_barreira_assintotica.desc"
        powerSourceId = "astral_lexicon"
        grade = "SpecialGrade"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 0
        requiresLineOfSight = $false
        cooldownMs = 2000
        castTimeMs = 0
        resourceCost = 12
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ShieldBarrier"; scalingStat = "Focus"; potencyMultiplier = 1.8; element = "Astral"; durationMs = 12000 }
        )
        visual = (New-Visual -Arch "AuraPulse" -C1 "#7DD3FC" -C2 "#0284C7" -C3 "#F0F9FF" -Seed 90001 -AssetId "vfx_infinity_dome" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 2.4 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $false
            steps = @(
                [ordered]@{
                    kind = "ToggleAsymptoticBarrier"
                    durationMs = 12000
                    radiusSqm = 2
                    vfxAssetId = "vfx_infinity_dome"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 2.4
                }
            )
            persistentAura = [ordered]@{
                auraAssetId = "vfx_infinity_dome"
                durationMs = 12000
                grantsInfinityBarrier = $true
                energyDrainPerSecond = 6
            }
            sustainedToggle = [ordered]@{
                resourceDrainPerSecond = 6.0
                resourceDrainRampPerSecond = 2.0
                maxResourceDrainPerSecond = 26.0
                toggleOffCooldownMs = 2000
            }
        }
    },
    [ordered]@{
        id = "infinito_lapso_azul"
        nameKey = "skill.infinito_lapso_azul.name"
        descriptionKey = "skill.infinito_lapso_azul.desc"
        powerSourceId = "astral_lexicon"
        grade = "Grade1"
        targeting = "CrosshairTileMask"
        exhaustGroupId = "attack"
        tileMaskId = "radius_disc_5x5"
        rangeSqm = 7
        requiresLineOfSight = $true
        cooldownMs = 7000
        castTimeMs = 200
        resourceCost = 28
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 1.4; element = "Astral" }
        )
        visual = (New-Visual -Arch "GravityVortex" -C1 "#0EA5E9" -C2 "#1D4ED8" -C3 "#A5F3FC" -Seed 90002 -AssetId "vfx_blue_vortex" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 3.4 -ShakePx 4 -ShakeMs 220 -Sfx "GravityPulse")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_blue_vortex"
            steps = @(
                [ordered]@{
                    kind = "ContinuousGravityVortex"
                    durationMs = 2000
                    intervalMs = 250
                    radiusSqm = 3
                    potencyMultiplier = 0.85
                    element = "Astral"
                    scalingStat = "Focus"
                    vfxAssetId = "vfx_blue_vortex"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 3.6
                    cameraShakePx = 4
                    cameraShakeDurationMs = 220
                }
            )
        }
    },
    [ordered]@{
        id = "infinito_reversao_vermelho"
        nameKey = "skill.infinito_reversao_vermelho.name"
        descriptionKey = "skill.infinito_reversao_vermelho.desc"
        powerSourceId = "astral_lexicon"
        grade = "SemiSpecial"
        targeting = "DirectionalMask"
        exhaustGroupId = "special"
        tileMaskId = "wide_cone_5x4"
        rangeSqm = 6
        requiresLineOfSight = $true
        cooldownMs = 9500
        castTimeMs = 450
        resourceCost = 38
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 3.4; element = "Astral" }
        )
        visual = (New-Visual -Arch "ExpandingWave" -C1 "#EF4444" -C2 "#F43F5E" -C3 "#FEF08A" -Seed 90003 -AssetId "vfx_red_repulsion" -Anchor "DirectionalBeam" -Blend "Additive" -WorldScale 3.5 -ShakePx 8 -ShakeMs 320 -Sfx "AstralBeam" -LayerSfx "FlameWave")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_red_repulsion"
            channelSpeechKey = "speech.reversao_vermelho"
            steps = @(
                [ordered]@{
                    kind = "WallSlamKnockback"
                    durationMs = 550
                    radiusSqm = 2
                    distanceSqm = 6
                    potencyMultiplier = 2.6
                    element = "Astral"
                    scalingStat = "Focus"
                    knockbackSqm = 5
                    wallSlamStunMs = 1300
                    wallSlamBonusMultiplier = 1.65
                    destroysTemporaryWalls = $true
                    vfxAssetId = "vfx_red_repulsion"
                    anchorMode = "DirectionalBeam"
                    blendMode = "Additive"
                    worldScaleTiles = 3.8
                    hitstopMs = 60
                    flashMode = "CrimsonDomainTint"
                    flashDurationMs = 90
                    cameraShakePx = 9
                    cameraShakeDurationMs = 340
                }
            )
        }
    },
    [ordered]@{
        id = "infinito_roxo_imaginario"
        nameKey = "skill.infinito_roxo_imaginario.name"
        descriptionKey = "skill.infinito_roxo_imaginario.desc"
        powerSourceId = "astral_lexicon"
        grade = "SpecialGrade"
        targeting = "LinearProjectile"
        exhaustGroupId = "special"
        tileMaskId = $null
        rangeSqm = 10
        requiresLineOfSight = $false
        cooldownMs = 22000
        castTimeMs = 700
        resourceCost = 70
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 16.0; element = "Astral" }
        )
        visual = (New-Visual -Arch "EnergyBeam" -C1 "#A855F7" -C2 "#EC4899" -C3 "#FFFFFF" -Seed 90004 -AssetId "vfx_hollow_purple_orb" -Anchor "MovingEntityOrOrb" -Blend "Additive" -WorldScale 4.2 -ShakePx 12 -ShakeMs 500 -Sfx "AstralBeam" -LayerSfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_hollow_purple_orb"
            channelSpeechKey = "speech.roxo_imaginario"
            steps = @(
                [ordered]@{
                    kind = "ConvergeOrbs"
                    delayMs = 0
                    durationMs = 300
                    vfxAssetId = "vfx_blue_vortex"
                    secondaryVfxAssetId = "vfx_red_repulsion"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 2.6
                },
                [ordered]@{
                    kind = "MovingWaveProjectile"
                    delayMs = 0
                    durationMs = 1200
                    intervalMs = 100
                    radiusSqm = 1
                    distanceSqm = 10
                    potencyMultiplier = 4.6
                    element = "Astral"
                    scalingStat = "Focus"
                    knockbackSqm = 3
                    destroysTemporaryWalls = $true
                    vfxAssetId = "vfx_hollow_purple_orb"
                    anchorMode = "MovingEntityOrOrb"
                    blendMode = "Additive"
                    worldScaleTiles = 4.2
                    hitstopMs = 95
                    flashMode = "CosmicVoidVignette"
                    flashDurationMs = 180
                    cameraShakePx = 12
                    cameraShakeDurationMs = 480
                }
            )
        }
    },
    [ordered]@{
        id = "infinito_dominio_vazio"
        nameKey = "skill.infinito_dominio_vazio.name"
        descriptionKey = "skill.infinito_dominio_vazio.desc"
        powerSourceId = "astral_lexicon"
        grade = "Anomaly"
        targeting = "SpatialDomain"
        exhaustGroupId = "domain"
        tileMaskId = $null
        rangeSqm = 6
        requiresLineOfSight = $false
        cooldownMs = 45000
        castTimeMs = 550
        resourceCost = 85
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ExpandSpatialDomain"; scalingStat = "Focus"; potencyMultiplier = 1.6; element = "Astral"; durationMs = 8000; tickIntervalMs = 500; radiusSqm = 6; sureHitInsideDomain = $true }
        )
        visual = (New-Visual -Arch "DomainBarrier" -C1 "#6366F1" -C2 "#1E1B4B" -C3 "#E0E7FF" -Seed 90005 -AssetId "vfx_unlimited_void_backdrop" -Anchor "FullDomainOverlay" -Blend "AlphaBlend" -WorldScale 12.0 -ShakePx 10 -ShakeMs 450 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_infinity_dome"
            channelSpeechKey = "speech.dominio_vazio"
            steps = @(
                [ordered]@{
                    kind = "ExpandAnimeDomain"
                    durationMs = 8000
                    radiusSqm = 6
                    vfxAssetId = "vfx_unlimited_void_backdrop"
                    anchorMode = "FullDomainOverlay"
                    blendMode = "AlphaBlend"
                    worldScaleTiles = 12.0
                    hitstopMs = 85
                    flashMode = "CosmicVoidVignette"
                    flashDurationMs = 350
                    cameraShakePx = 10
                    cameraShakeDurationMs = 420
                }
            )
            domainBehavior = [ordered]@{
                domainThemeId = "unlimited_void"
                centerpieceAssetId = $null
                backdropAssetId = "vfx_unlimited_void_backdrop"
                primaryColorHex = "#6366F1"
                radiusSqm = 6
                durationMs = 8000
                tickIntervalMs = 500
                paralyzesNonImmuneEnemies = $true
                rainOfSlashesPerTick = $false
                tickPotencyMultiplier = 0.75
                tickElement = "Astral"
            }
        }
    },

    # --- SUKUNA (Altar das Laminas) ---
    [ordered]@{
        id = "santuario_desmantelar"
        nameKey = "skill.santuario_desmantelar.name"
        descriptionKey = "skill.santuario_desmantelar.desc"
        powerSourceId = "umbral_vessel"
        grade = "Grade1"
        targeting = "DirectionalMask"
        exhaustGroupId = "attack"
        tileMaskId = "beam_north_5"
        rangeSqm = 6
        requiresLineOfSight = $true
        cooldownMs = 2400
        castTimeMs = 0
        resourceCost = 18
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Might"; potencyMultiplier = 2.1; element = "Physical" }
        )
        visual = (New-Visual -Arch "SlashArc" -C1 "#F8FAFC" -C2 "#DC2626" -C3 "#FFFFFF" -Seed 90006 -AssetId "vfx_dismantle_slashes" -Anchor "DirectionalBeam" -Blend "Additive" -WorldScale 2.6 -ShakePx 4 -ShakeMs 150 -Sfx "BloodSlash")
        scope = "Tree"
        choreography = [ordered]@{
            steps = @(
                [ordered]@{
                    kind = "DirectionalSlashFan"
                    durationMs = 350
                    distanceSqm = 6
                    potencyMultiplier = 1.6
                    element = "Physical"
                    scalingStat = "Might"
                    destroysTemporaryWalls = $true
                    vfxAssetId = "vfx_dismantle_slashes"
                    anchorMode = "DirectionalBeam"
                    blendMode = "Additive"
                    worldScaleTiles = 2.8
                    cameraShakePx = 4
                    cameraShakeDurationMs = 150
                }
            )
        }
    },
    [ordered]@{
        id = "santuario_clivar"
        nameKey = "skill.santuario_clivar.name"
        descriptionKey = "skill.santuario_clivar.desc"
        powerSourceId = "umbral_vessel"
        grade = "Grade1"
        targeting = "TargetLock"
        exhaustGroupId = "attack"
        tileMaskId = $null
        rangeSqm = 2
        requiresLineOfSight = $true
        cooldownMs = 5500
        castTimeMs = 0
        resourceCost = 26
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Might"; potencyMultiplier = 7.5; element = "Umbral" }
        )
        visual = (New-Visual -Arch "CrystalShards" -C1 "#EF4444" -C2 "#7F1D1D" -C3 "#FFFFFF" -Seed 90007 -AssetId "vfx_cleave_web" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 2.8 -ShakePx 6 -ShakeMs 220 -Sfx "BloodSlash" -LayerSfx "CrystalShatter")
        scope = "Tree"
        choreography = [ordered]@{
            steps = @(
                [ordered]@{
                    kind = "RapidMultiHitWeb"
                    durationMs = 350
                    intervalMs = 100
                    hitCount = 4
                    potencyMultiplier = 0.95
                    element = "Umbral"
                    scalingStat = "Might"
                    vfxAssetId = "vfx_cleave_web"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 2.9
                    cameraShakePx = 6
                    cameraShakeDurationMs = 240
                }
            )
        }
    },
    [ordered]@{
        id = "santuario_fornalha_chama"
        nameKey = "skill.santuario_fornalha_chama.name"
        descriptionKey = "skill.santuario_fornalha_chama.desc"
        powerSourceId = "umbral_vessel"
        grade = "SpecialGrade"
        targeting = "CrosshairTileMask"
        exhaustGroupId = "special"
        tileMaskId = "radius_disc_5x5"
        rangeSqm = 8
        requiresLineOfSight = $true
        cooldownMs = 20000
        castTimeMs = 850
        resourceCost = 64
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 1.2; element = "Thermal" }
        )
        visual = (New-Visual -Arch "FlameBurst" -C1 "#FB923C" -C2 "#DC2626" -C3 "#FEF08A" -Seed 90008 -AssetId "vfx_fuga_thermobaric_pillar" -SecondaryVfxAssetId "vfx_fuga_flame_arrow" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 4.8 -ShakePx 12 -ShakeMs 450 -Sfx "FlameWave" -LayerSfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_fuga_flame_arrow"
            channelSpeechKey = "speech.fornalha_abra"
            steps = @(
                [ordered]@{
                    kind = "DomainSynergyDetonation"
                    durationMs = 1100
                    radiusSqm = 3
                    potencyMultiplier = 4.4
                    element = "Thermal"
                    scalingStat = "Focus"
                    knockbackSqm = 3
                    destroysTemporaryWalls = $true
                    vfxAssetId = "vfx_fuga_thermobaric_pillar"
                    secondaryVfxAssetId = "vfx_fuga_flame_arrow"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 5.2
                    hitstopMs = 90
                    flashMode = "GoldenImpactFlash"
                    flashDurationMs = 220
                    cameraShakePx = 12
                    cameraShakeDurationMs = 460
                    synergyDomainThemeId = "malevolent_shrine"
                }
            )
        }
    },
    [ordered]@{
        id = "santuario_dominio_altar"
        nameKey = "skill.santuario_dominio_altar.name"
        descriptionKey = "skill.santuario_dominio_altar.desc"
        powerSourceId = "umbral_vessel"
        grade = "Anomaly"
        targeting = "SpatialDomain"
        exhaustGroupId = "domain"
        tileMaskId = $null
        rangeSqm = 7
        requiresLineOfSight = $false
        cooldownMs = 45000
        castTimeMs = 600
        resourceCost = 88
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ExpandSpatialDomain"; scalingStat = "Might"; potencyMultiplier = 1.8; element = "Umbral"; durationMs = 9000; tickIntervalMs = 250; radiusSqm = 7; sureHitInsideDomain = $true }
        )
        visual = (New-Visual -Arch "ShadowTendrils" -C1 "#991B1B" -C2 "#1C1917" -C3 "#FCA5A5" -Seed 90009 -AssetId "vfx_malevolent_shrine_center" -SecondaryVfxAssetId "vfx_dismantle_slashes" -Anchor "FullDomainOverlay" -Blend "AlphaBlend" -WorldScale 4.8 -ShakePx 11 -ShakeMs 450 -Sfx "DomainHum" -LayerSfx "BloodSlash")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_cleave_web"
            channelSpeechKey = "speech.dominio_altar"
            steps = @(
                [ordered]@{
                    kind = "ExpandAnimeDomain"
                    durationMs = 9000
                    radiusSqm = 7
                    vfxAssetId = "vfx_malevolent_shrine_center"
                    anchorMode = "FullDomainOverlay"
                    blendMode = "AlphaBlend"
                    worldScaleTiles = 5.0
                    hitstopMs = 85
                    flashMode = "CrimsonDomainTint"
                    flashDurationMs = 360
                    cameraShakePx = 11
                    cameraShakeDurationMs = 460
                }
            )
            domainBehavior = [ordered]@{
                domainThemeId = "malevolent_shrine"
                centerpieceAssetId = "vfx_malevolent_shrine_center"
                backdropAssetId = $null
                primaryColorHex = "#B91C1C"
                radiusSqm = 7
                durationMs = 9000
                tickIntervalMs = 250
                paralyzesNonImmuneEnemies = $false
                rainOfSlashesPerTick = $true
                tickSlashVfxAssetId = "vfx_dismantle_slashes"
                tickPotencyMultiplier = 0.62
                tickElement = "Physical"
            }
        }
    },

    # --- YUJI (Punho Divergente & Faisca Negra) ---
    [ordered]@{
        id = "divergente_impacto_duplo"
        nameKey = "skill.divergente_impacto_duplo.name"
        descriptionKey = "skill.divergente_impacto_duplo.desc"
        powerSourceId = "iron_physique"
        grade = "Grade2"
        targeting = "TargetLock"
        exhaustGroupId = "attack"
        tileMaskId = $null
        rangeSqm = 2
        requiresLineOfSight = $true
        cooldownMs = 3600
        castTimeMs = 0
        resourceCost = 18
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Might"; potencyMultiplier = 1.7; element = "Physical" }
        )
        visual = (New-Visual -Arch "ExpandingWave" -C1 "#38BDF8" -C2 "#0284C7" -C3 "#E0F2FE" -Seed 90010 -AssetId "vfx_divergent_fist_echo" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 2.5 -ShakePx 5 -ShakeMs 180 -Sfx "MeleeImpact")
        scope = "Tree"
        choreography = [ordered]@{
            steps = @(
                [ordered]@{
                    kind = "DelayedBodyExplosion"
                    delayMs = 650
                    durationMs = 450
                    potencyMultiplier = 2.1
                    element = "Astral"
                    scalingStat = "Might"
                    knockbackSqm = 2
                    stunDurationMs = 450
                    vfxAssetId = "vfx_divergent_fist_echo"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 2.8
                    cameraShakePx = 6
                    cameraShakeDurationMs = 200
                }
            )
        }
    },
    [ordered]@{
        id = "divergente_faisca_negra"
        nameKey = "skill.divergente_faisca_negra.name"
        descriptionKey = "skill.divergente_faisca_negra.desc"
        powerSourceId = "iron_physique"
        grade = "SpecialGrade"
        targeting = "TargetLock"
        exhaustGroupId = "special"
        tileMaskId = $null
        rangeSqm = 3
        requiresLineOfSight = $true
        cooldownMs = 11000
        castTimeMs = 150
        resourceCost = 34
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Might"; potencyMultiplier = 4.5; element = "Umbral" }
        )
        visual = (New-Visual -Arch "LightningChain" -C1 "#DC2626" -C2 "#09090B" -C3 "#FF1E56" -Seed 90011 -AssetId "vfx_black_flash_lightning" -SecondaryVfxAssetId "vfx_black_flash_core" -Anchor "AttachedToActor" -Blend "DualCoreAndGlow" -WorldScale 4.0 -ShakePx 14 -ShakeMs 360 -Sfx "LightningSnap" -LayerSfx "MeleeImpact")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $false
            steps = @(
                [ordered]@{
                    kind = "BlackFlashImpact"
                    durationMs = 650
                    potencyMultiplier = 2.2
                    element = "Umbral"
                    scalingStat = "Might"
                    knockbackSqm = 3
                    wallSlamStunMs = 1000
                    wallSlamBonusMultiplier = 1.4
                    vfxAssetId = "vfx_black_flash_lightning"
                    secondaryVfxAssetId = "vfx_black_flash_core"
                    anchorMode = "AttachedToActor"
                    blendMode = "DualCoreAndGlow"
                    worldScaleTiles = 4.2
                    hitstopMs = 120
                    flashMode = "BlackFlashInvert"
                    flashDurationMs = 135
                    cameraShakePx = 14
                    cameraShakeDurationMs = 360
                }
            )
            persistentAura = [ordered]@{
                auraAssetId = "vfx_black_flash_lightning"
                durationMs = 10000
                grantsZoneState = $true
                speedMultiplier = 1.25
                outputDamageMultiplier = 1.20
            }
        }
    },
    [ordered]@{
        id = "divergente_salto_demolidor"
        nameKey = "skill.divergente_salto_demolidor.name"
        descriptionKey = "skill.divergente_salto_demolidor.desc"
        powerSourceId = "iron_physique"
        grade = "Grade1"
        targeting = "CrosshairTileMask"
        exhaustGroupId = "movement"
        tileMaskId = "adjacent_ring_3x3"
        rangeSqm = 5
        requiresLineOfSight = $true
        cooldownMs = 7000
        castTimeMs = 0
        resourceCost = 22
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Might"; potencyMultiplier = 2.4; element = "Physical" }
        )
        visual = (New-Visual -Arch "RunicSeal" -C1 "#F59E0B" -C2 "#78716C" -C3 "#FEF3C7" -Seed 90012 -AssetId "vfx_debris_smash" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 3.2 -ShakePx 8 -ShakeMs 260 -Sfx "MeleeImpact")
        scope = "Tree"
        choreography = [ordered]@{
            steps = @(
                [ordered]@{
                    kind = "DebrisLeapSmash"
                    durationMs = 500
                    radiusSqm = 1
                    distanceSqm = 5
                    potencyMultiplier = 1.4
                    element = "Physical"
                    scalingStat = "Might"
                    knockbackSqm = 2
                    destroysTemporaryWalls = $true
                    vfxAssetId = "vfx_debris_smash"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 3.2
                    cameraShakePx = 8
                    cameraShakeDurationMs = 260
                }
            )
        }
    }
)

# ==============================================================================
# 3. HxH ULTRA-FAITHFUL SKILLS (10 Skills: Gon 4, Killua 3, Hisoka 3)
# ==============================================================================
$hxhSkills = @(
    # --- GON (Triade do Punho) ---
    [ordered]@{
        id = "triade_pedra"
        nameKey = "skill.triade_pedra.name"
        descriptionKey = "skill.triade_pedra.desc"
        powerSourceId = "vow_weaver"
        grade = "SemiSpecial"
        targeting = "DirectionalMask"
        exhaustGroupId = "special"
        tileMaskId = "front_wave_3x3"
        rangeSqm = 2
        requiresLineOfSight = $true
        cooldownMs = 7500
        castTimeMs = 900
        resourceCost = 32
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Might"; potencyMultiplier = 4.6; element = "Physical" }
        )
        visual = (New-Visual -Arch "FlameBurst" -C1 "#F59E0B" -C2 "#EA580C" -C3 "#FEF08A" -Seed 90013 -AssetId "vfx_jajanken_rock_impact" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 3.8 -ShakePx 12 -ShakeMs 360 -Sfx "MeleeImpact" -LayerSfx "FlameWave")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_jajanken_charge_aura"
            channelSpeechKey = "speech.triade_pedra"
            steps = @(
                [ordered]@{
                    kind = "WallSlamKnockback"
                    durationMs = 600
                    radiusSqm = 1
                    distanceSqm = 2
                    potencyMultiplier = 2.2
                    element = "Physical"
                    scalingStat = "Might"
                    knockbackSqm = 4
                    wallSlamStunMs = 1500
                    wallSlamBonusMultiplier = 1.75
                    destroysTemporaryWalls = $true
                    vfxAssetId = "vfx_jajanken_rock_impact"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 3.8
                    hitstopMs = 95
                    flashMode = "GoldenImpactFlash"
                    flashDurationMs = 140
                    cameraShakePx = 12
                    cameraShakeDurationMs = 360
                }
            )
        }
    },
    [ordered]@{
        id = "triade_tesoura"
        nameKey = "skill.triade_tesoura.name"
        descriptionKey = "skill.triade_tesoura.desc"
        powerSourceId = "vow_weaver"
        grade = "Grade1"
        targeting = "DirectionalMask"
        exhaustGroupId = "attack"
        tileMaskId = "wide_cone_5x4"
        rangeSqm = 3
        requiresLineOfSight = $true
        cooldownMs = 4200
        castTimeMs = 350
        resourceCost = 22
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Precision"; potencyMultiplier = 2.8; element = "Radiant" }
        )
        visual = (New-Visual -Arch "SlashArc" -C1 "#FDE047" -C2 "#F59E0B" -C3 "#FFFFFF" -Seed 90014 -AssetId "vfx_jajanken_scissors_blade" -Anchor "DirectionalBeam" -Blend "Additive" -WorldScale 3.2 -ShakePx 5 -ShakeMs 180 -Sfx "BloodSlash")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_jajanken_charge_aura"
            channelSpeechKey = "speech.triade_tesoura"
            steps = @(
                [ordered]@{
                    kind = "DirectionalSlashFan"
                    durationMs = 420
                    distanceSqm = 3
                    potencyMultiplier = 1.4
                    element = "Radiant"
                    scalingStat = "Precision"
                    vfxAssetId = "vfx_jajanken_scissors_blade"
                    anchorMode = "DirectionalBeam"
                    blendMode = "Additive"
                    worldScaleTiles = 3.2
                    cameraShakePx = 5
                    cameraShakeDurationMs = 180
                }
            )
        }
    },
    [ordered]@{
        id = "triade_papel"
        nameKey = "skill.triade_papel.name"
        descriptionKey = "skill.triade_papel.desc"
        powerSourceId = "vow_weaver"
        grade = "Grade1"
        targeting = "LinearProjectile"
        exhaustGroupId = "attack"
        tileMaskId = $null
        rangeSqm = 7
        requiresLineOfSight = $true
        cooldownMs = 4000
        castTimeMs = 350
        resourceCost = 20
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Willpower"; potencyMultiplier = 2.5; element = "Radiant" }
        )
        visual = (New-Visual -Arch "PiercingLance" -C1 "#FB923C" -C2 "#FACC15" -C3 "#FFFBEB" -Seed 90015 -AssetId "vfx_jajanken_paper_orb" -Anchor "MovingEntityOrOrb" -Blend "Additive" -WorldScale 2.4 -ShakePx 4 -ShakeMs 160 -Sfx "FlameWave")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_jajanken_charge_aura"
            channelSpeechKey = "speech.triade_papel"
            steps = @(
                [ordered]@{
                    kind = "MovingWaveProjectile"
                    durationMs = 700
                    intervalMs = 100
                    radiusSqm = 0
                    distanceSqm = 7
                    potencyMultiplier = 1.9
                    element = "Radiant"
                    scalingStat = "Willpower"
                    knockbackSqm = 2
                    vfxAssetId = "vfx_jajanken_paper_orb"
                    anchorMode = "MovingEntityOrOrb"
                    blendMode = "Additive"
                    worldScaleTiles = 2.5
                    cameraShakePx = 5
                    cameraShakeDurationMs = 180
                }
            )
        }
    },
    [ordered]@{
        id = "triade_voto_absoluto"
        nameKey = "skill.triade_voto_absoluto.name"
        descriptionKey = "skill.triade_voto_absoluto.desc"
        powerSourceId = "vow_weaver"
        grade = "Anomaly"
        targeting = "Self"
        exhaustGroupId = "domain"
        tileMaskId = $null
        rangeSqm = 0
        requiresLineOfSight = $false
        cooldownMs = 50000
        castTimeMs = 650
        resourceCost = 55
        hpPercentCost = 0.22
        conditions = @()
        bindingVow = [ordered]@{
            id = "voto_sacrificio_total"
            descriptionKey = "vow.voto_sacrificio_total.desc"
            selfPenaltySeverity = 0.85
            forbidsSelfHeal = $true
            exposesPositionOrAura = $true
            incomingDamageMultiplier = 1.25
        }
        effects = @(
            [ordered]@{ op = "SpeedModifier"; scalingStat = "Might"; potencyMultiplier = 1.5; element = "Umbral"; durationMs = 10000 }
        )
        visual = (New-Visual -Arch "AuraPulse" -C1 "#0A0A0A" -C2 "#7E22CE" -C3 "#F59E0B" -Seed 90016 -AssetId "vfx_sacrifice_vow_pillar" -Anchor "SkyToGround" -Blend "AlphaBlend" -WorldScale 4.2 -ShakePx 13 -ShakeMs 500 -Sfx "DomainHum")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $false
            interruptibleByHardCc = $false
            channelVfxAssetId = "vfx_jajanken_charge_aura"
            channelSpeechKey = "speech.voto_absoluto"
            steps = @(
                [ordered]@{
                    kind = "SacrificeVowTransformation"
                    durationMs = 10000
                    radiusSqm = 2
                    potencyMultiplier = 2.0
                    element = "Umbral"
                    scalingStat = "Might"
                    knockbackSqm = 3
                    vfxAssetId = "vfx_sacrifice_vow_pillar"
                    anchorMode = "SkyToGround"
                    blendMode = "AlphaBlend"
                    worldScaleTiles = 4.5
                    hitstopMs = 110
                    flashMode = "BlackFlashInvert"
                    flashDurationMs = 200
                    cameraShakePx = 13
                    cameraShakeDurationMs = 500
                }
            )
            persistentAura = [ordered]@{
                auraAssetId = "vfx_jajanken_charge_aura"
                durationMs = 10000
                grantsZoneState = $true
                speedMultiplier = 1.45
                outputDamageMultiplier = 1.85
                postExpiryExhaustMs = 3500
            }
        }
    },

    # --- KILLUA (Relampago Veloz) ---
    [ordered]@{
        id = "relampago_palma_eletrica"
        nameKey = "skill.relampago_palma_eletrica.name"
        descriptionKey = "skill.relampago_palma_eletrica.desc"
        powerSourceId = "breath_cadence"
        grade = "Grade2"
        targeting = "TargetLock"
        exhaustGroupId = "attack"
        tileMaskId = $null
        rangeSqm = 4
        requiresLineOfSight = $true
        cooldownMs = 3800
        castTimeMs = 0
        resourceCost = 18
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Agility"; potencyMultiplier = 2.2; element = "Voltaic" },
            [ordered]@{ op = "MovementControl"; durationMs = 750; statusOrMarkTag = "choque_eletrico" }
        )
        visual = (New-Visual -Arch "LightningChain" -C1 "#38BDF8" -C2 "#2563EB" -C3 "#F0F9FF" -Seed 90017 -AssetId "vfx_lightning_palm" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 2.5 -ShakePx 5 -ShakeMs 160 -Sfx "LightningSnap")
        scope = "Tree"
        choreography = [ordered]@{
            steps = @(
                [ordered]@{
                    kind = "LightningDashPalm"
                    durationMs = 350
                    distanceSqm = 4
                    potencyMultiplier = 1.2
                    element = "Voltaic"
                    scalingStat = "Agility"
                    stunDurationMs = 750
                    vfxAssetId = "vfx_lightning_palm"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 2.6
                    cameraShakePx = 5
                    cameraShakeDurationMs = 160
                }
            )
        }
    },
    [ordered]@{
        id = "relampago_raio_celeste"
        nameKey = "skill.relampago_raio_celeste.name"
        descriptionKey = "skill.relampago_raio_celeste.desc"
        powerSourceId = "breath_cadence"
        grade = "Grade1"
        targeting = "CrosshairTileMask"
        exhaustGroupId = "special"
        tileMaskId = "adjacent_ring_3x3"
        rangeSqm = 7
        requiresLineOfSight = $false
        cooldownMs = 9000
        castTimeMs = 350
        resourceCost = 34
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Agility"; potencyMultiplier = 3.2; element = "Voltaic" }
        )
        visual = (New-Visual -Arch "EnergyBeam" -C1 "#BAE6FD" -C2 "#38BDF8" -C3 "#FFFFFF" -Seed 90018 -AssetId "vfx_thunderbolt_sky_beam" -Anchor "SkyToGround" -Blend "Additive" -WorldScale 3.8 -ShakePx 10 -ShakeMs 280 -Sfx "LightningSnap" -LayerSfx "AstralBeam")
        scope = "Tree"
        choreography = [ordered]@{
            canMoveWhileChanneling = $true
            interruptibleByHardCc = $true
            channelVfxAssetId = "vfx_godspeed_aura"
            steps = @(
                [ordered]@{
                    kind = "SkyDropStrike"
                    durationMs = 550
                    radiusSqm = 1
                    potencyMultiplier = 2.2
                    element = "Voltaic"
                    scalingStat = "Agility"
                    stunDurationMs = 1100
                    vfxAssetId = "vfx_thunderbolt_sky_beam"
                    anchorMode = "SkyToGround"
                    blendMode = "Additive"
                    worldScaleTiles = 4.2
                    hitstopMs = 65
                    flashMode = "ElectricWhiteFlash"
                    flashDurationMs = 120
                    cameraShakePx = 10
                    cameraShakeDurationMs = 280
                }
            )
        }
    },
    [ordered]@{
        id = "relampago_velocidade_divina"
        nameKey = "skill.relampago_velocidade_divina.name"
        descriptionKey = "skill.relampago_velocidade_divina.desc"
        powerSourceId = "breath_cadence"
        grade = "SpecialGrade"
        targeting = "Self"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 0
        requiresLineOfSight = $false
        cooldownMs = 3000
        castTimeMs = 0
        resourceCost = 18
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "SpeedModifier"; scalingStat = "Agility"; potencyMultiplier = 1.6; element = "Voltaic"; durationMs = 10000 }
        )
        visual = (New-Visual -Arch "AuraPulse" -C1 "#60A5FA" -C2 "#1D4ED8" -C3 "#F0F9FF" -Seed 90019 -AssetId "vfx_godspeed_aura" -SecondaryVfxAssetId "vfx_whirlwind_counter" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 2.5 -ShakePx 6 -ShakeMs 200 -Sfx "LightningSnap")
        scope = "Tree"
        choreography = [ordered]@{
            steps = @(
                [ordered]@{
                    kind = "ToggleGodspeedWhirlwind"
                    durationMs = 10000
                    radiusSqm = 2
                    potencyMultiplier = 2.0
                    element = "Voltaic"
                    scalingStat = "Agility"
                    stunDurationMs = 600
                    vfxAssetId = "vfx_godspeed_aura"
                    secondaryVfxAssetId = "vfx_whirlwind_counter"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 2.6
                    flashMode = "ElectricWhiteFlash"
                    flashDurationMs = 95
                    cameraShakePx = 6
                    cameraShakeDurationMs = 200
                }
            )
            persistentAura = [ordered]@{
                auraAssetId = "vfx_godspeed_aura"
                durationMs = 10000
                grantsAfterimageTrail = $true
                grantsWhirlwindCounter = $true
                speedMultiplier = 1.65
                outputDamageMultiplier = 1.25
                counterVfxAssetId = "vfx_whirlwind_counter"
            }
            sustainedToggle = [ordered]@{
                resourceDrainPerSecond = 12.0
                resourceDrainRampPerSecond = 1.5
                maxResourceDrainPerSecond = 24.0
                triggerExtraResourceCost = 6
                toggleOffCooldownMs = 3000
            }
        }
    },

    # --- HISOKA (Elastico Adesivo) ---
    [ordered]@{
        id = "elastico_goma_adesiva"
        nameKey = "skill.elastico_goma_adesiva.name"
        descriptionKey = "skill.elastico_goma_adesiva.desc"
        powerSourceId = "crimson_covenant"
        grade = "Grade1"
        targeting = "TargetLock"
        exhaustGroupId = "support"
        tileMaskId = $null
        rangeSqm = 7
        requiresLineOfSight = $true
        cooldownMs = 2800
        castTimeMs = 0
        resourceCost = 18
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "ApplyMark"; durationMs = 10000; statusOrMarkTag = "fio_elastico_ativo" }
        )
        visual = (New-Visual -Arch "ShadowTendrils" -C1 "#F472B6" -C2 "#EC4899" -C3 "#FCE7F3" -Seed 90020 -AssetId "vfx_bungee_gum_node" -Anchor "AttachedToActor" -Blend "Additive" -WorldScale 2.4 -ShakePx 5 -ShakeMs 160 -Sfx "GravityPulse")
        scope = "Tree"
        choreography = [ordered]@{
            steps = @(
                [ordered]@{
                    kind = "ElasticTetherAttachOrYank"
                    durationMs = 10000
                    distanceSqm = 7
                    potencyMultiplier = 2.6
                    element = "Astral"
                    scalingStat = "Precision"
                    wallSlamStunMs = 1100
                    vfxAssetId = "vfx_bungee_gum_node"
                    anchorMode = "AttachedToActor"
                    blendMode = "Additive"
                    worldScaleTiles = 2.5
                    cameraShakePx = 6
                    cameraShakeDurationMs = 190
                }
            )
            tetherBehavior = [ordered]@{
                colorHex = "#F472B6"
                styleKind = "bungee_gum"
                durationMs = 10000
                maxRangeSqm = 10
                yankPotencyMultiplier = 2.8
                yankWallSlamStunMs = 1100
                attachVfxAssetId = "vfx_bungee_gum_node"
            }
        }
    },
    [ordered]@{
        id = "elastico_rajada_cartas"
        nameKey = "skill.elastico_rajada_cartas.name"
        descriptionKey = "skill.elastico_rajada_cartas.desc"
        powerSourceId = "crimson_covenant"
        grade = "Grade2"
        targeting = "LinearProjectile"
        exhaustGroupId = "attack"
        tileMaskId = $null
        rangeSqm = 7
        requiresLineOfSight = $true
        cooldownMs = 3000
        castTimeMs = 0
        resourceCost = 16
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "DirectDamage"; scalingStat = "Precision"; potencyMultiplier = 1.0; element = "Physical" }
        )
        visual = (New-Visual -Arch "PiercingLance" -C1 "#EC4899" -C2 "#7E22CE" -C3 "#F8FAFC" -Seed 90021 -AssetId "vfx_shu_cards_fan" -Anchor "DirectionalBeam" -Blend "Additive" -WorldScale 2.4 -ShakePx 3 -ShakeMs 120 -Sfx "BloodSlash")
        scope = "Tree"
        choreography = [ordered]@{
            steps = @(
                [ordered]@{
                    kind = "RapidCardVolley"
                    durationMs = 320
                    intervalMs = 100
                    hitCount = 3
                    distanceSqm = 7
                    potencyMultiplier = 0.95
                    element = "Physical"
                    scalingStat = "Precision"
                    vfxAssetId = "vfx_shu_cards_fan"
                    anchorMode = "DirectionalBeam"
                    blendMode = "Additive"
                    worldScaleTiles = 2.5
                    cameraShakePx = 3
                    cameraShakeDurationMs = 120
                }
            )
        }
    },
    [ordered]@{
        id = "elastico_textura_enganosa"
        nameKey = "skill.elastico_textura_enganosa.name"
        descriptionKey = "skill.elastico_textura_enganosa.desc"
        powerSourceId = "crimson_covenant"
        grade = "Grade1"
        targeting = "Self"
        exhaustGroupId = "movement"
        tileMaskId = $null
        rangeSqm = 0
        requiresLineOfSight = $false
        cooldownMs = 12000
        castTimeMs = 0
        resourceCost = 26
        hpPercentCost = 0.0
        conditions = @()
        bindingVow = $null
        effects = @(
            [ordered]@{ op = "SpeedModifier"; scalingStat = "Agility"; potencyMultiplier = 1.35; element = "Astral"; durationMs = 2500 }
        )
        visual = (New-Visual -Arch "CrystalShards" -C1 "#E879F9" -C2 "#F43F5E" -C3 "#FAF5FF" -Seed 90022 -AssetId "vfx_texture_surprise_decoy" -Anchor "CenterpieceWorld" -Blend "Additive" -WorldScale 2.6 -ShakePx 4 -ShakeMs 140 -Sfx "CrystalShatter")
        scope = "Tree"
        choreography = [ordered]@{
            steps = @(
                [ordered]@{
                    kind = "DecoyStealthSwap"
                    durationMs = 2500
                    radiusSqm = 1
                    potencyMultiplier = 2.2
                    element = "Astral"
                    scalingStat = "Precision"
                    vfxAssetId = "vfx_texture_surprise_decoy"
                    anchorMode = "CenterpieceWorld"
                    blendMode = "Additive"
                    worldScaleTiles = 2.6
                }
            )
        }
    }
)

# ==============================================================================
# 4. INTERNAL MONSTER-ONLY INNATE SKILLS (Scope = Monster, NEVER visible to players!)
# ==============================================================================
$monsterSkills = @(
    [ordered]@{
        id = "crimson_wave_slash"; nameKey = "mskill.crimson_wave_slash.name"; descriptionKey = "mskill.crimson_wave_slash.desc"
        powerSourceId = "breath_cadence"; grade = "Grade4"; targeting = "DirectionalMask"; exhaustGroupId = "attack"; tileMaskId = "front_wave_3x3"
        rangeSqm = 2; requiresLineOfSight = $true; cooldownMs = 2200; castTimeMs = 0; resourceCost = 10; hpPercentCost = 0.0; conditions = @()
        effects = @([ordered]@{ op = "DirectDamage"; scalingStat = "Agility"; potencyMultiplier = 1.1; element = "Thermal" })
        visual = [ordered]@{ archetype = "SlashArc"; primaryColorHex = "#FF5722"; secondaryColorHex = "#BF360C"; accentColorHex = "#FFE0B2"; seed = 51001; frameCount = 6; scale = 1.0 }
        scope = "Monster"
    },
    [ordered]@{
        id = "umbral_lance_bolt"; nameKey = "mskill.umbral_lance_bolt.name"; descriptionKey = "mskill.umbral_lance_bolt.desc"
        powerSourceId = "umbral_vessel"; grade = "Grade3"; targeting = "LinearProjectile"; exhaustGroupId = "attack"; tileMaskId = $null
        rangeSqm = 5; requiresLineOfSight = $true; cooldownMs = 2400; castTimeMs = 0; resourceCost = 12; hpPercentCost = 0.0; conditions = @()
        effects = @([ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 1.3; element = "Umbral" })
        visual = [ordered]@{ archetype = "PiercingLance"; primaryColorHex = "#7C4DFF"; secondaryColorHex = "#311B92"; accentColorHex = "#EA80FC"; seed = 51002; frameCount = 6; scale = 1.0 }
        scope = "Monster"
    },
    [ordered]@{
        id = "bipolar_frostfire_wall"; nameKey = "mskill.bipolar_frostfire_wall.name"; descriptionKey = "mskill.bipolar_frostfire_wall.desc"
        powerSourceId = "astral_lexicon"; grade = "Grade3"; targeting = "CrosshairTileMask"; exhaustGroupId = "attack"; tileMaskId = "adjacent_ring_3x3"
        rangeSqm = 4; requiresLineOfSight = $true; cooldownMs = 4500; castTimeMs = 0; resourceCost = 15; hpPercentCost = 0.0; conditions = @()
        effects = @([ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 1.25; element = "Cryo" })
        visual = [ordered]@{ archetype = "RunicSeal"; primaryColorHex = "#00BCD4"; secondaryColorHex = "#FF7043"; accentColorHex = "#E0F7FA"; seed = 51003; frameCount = 6; scale = 1.0 }
        scope = "Monster"
    },
    [ordered]@{
        id = "quickdraw_glyph_pierce"; nameKey = "mskill.quickdraw_glyph_pierce.name"; descriptionKey = "mskill.quickdraw_glyph_pierce.desc"
        powerSourceId = "spirit_blade"; grade = "Grade3"; targeting = "LinearProjectile"; exhaustGroupId = "attack"; tileMaskId = $null
        rangeSqm = 5; requiresLineOfSight = $true; cooldownMs = 2600; castTimeMs = 0; resourceCost = 12; hpPercentCost = 0.0; conditions = @()
        effects = @([ordered]@{ op = "DirectDamage"; scalingStat = "Precision"; potencyMultiplier = 1.25; element = "Astral" })
        visual = [ordered]@{ archetype = "EnergyBeam"; primaryColorHex = "#40C4FF"; secondaryColorHex = "#01579B"; accentColorHex = "#FFFFFF"; seed = 51004; frameCount = 6; scale = 1.0 }
        scope = "Monster"
    },
    [ordered]@{
        id = "sentinel_echo_summon"; nameKey = "mskill.sentinel_echo_summon.name"; descriptionKey = "mskill.sentinel_echo_summon.desc"
        powerSourceId = "crimson_covenant"; grade = "Grade2"; targeting = "Self"; exhaustGroupId = "support"; tileMaskId = $null
        rangeSqm = 2; requiresLineOfSight = $false; cooldownMs = 8000; castTimeMs = 0; resourceCost = 18; hpPercentCost = 0.0; conditions = @()
        effects = @([ordered]@{ op = "SummonEntity"; scalingStat = "Willpower"; potencyMultiplier = 1.0; element = "Umbral"; durationMs = 15000 })
        visual = [ordered]@{ archetype = "ShadowTendrils"; primaryColorHex = "#8E24AA"; secondaryColorHex = "#4A148C"; accentColorHex = "#F3E5F5"; seed = 51005; frameCount = 6; scale = 1.0 }
        scope = "Monster"
    },
    [ordered]@{
        id = "lunar_crescent_beam"; nameKey = "mskill.lunar_crescent_beam.name"; descriptionKey = "mskill.lunar_crescent_beam.desc"
        powerSourceId = "spirit_blade"; grade = "Grade2"; targeting = "DirectionalMask"; exhaustGroupId = "special"; tileMaskId = "beam_north_5"
        rangeSqm = 5; requiresLineOfSight = $true; cooldownMs = 5000; castTimeMs = 0; resourceCost = 20; hpPercentCost = 0.0; conditions = @()
        effects = @([ordered]@{ op = "DirectDamage"; scalingStat = "Focus"; potencyMultiplier = 1.55; element = "Astral" })
        visual = [ordered]@{ archetype = "ExpandingWave"; primaryColorHex = "#B388FF"; secondaryColorHex = "#311B92"; accentColorHex = "#FFFFFF"; seed = 51006; frameCount = 6; scale = 1.1 }
        scope = "Monster"
    }
)

$jjkSkills | ConvertTo-Json -Depth 12 | Set-Content "data/skills/anime_jjk_skills.json" -Encoding UTF8
$hxhSkills | ConvertTo-Json -Depth 12 | Set-Content "data/skills/anime_hxh_skills.json" -Encoding UTF8
$monsterSkills | ConvertTo-Json -Depth 12 | Set-Content "data/skills/monster_innate_skills.json" -Encoding UTF8

# ==============================================================================
# 5. CLEAN 6-PATH ANIME SKILL TREE (6 Individualities, 66 Curated Nodes, 12 Bridges)
# ==============================================================================
$treeRules = [ordered]@{
    minIndividualities = 2
    maxIndividualities = 6
    totalPaths = 6
    minPathsPerIndividuality = 1
    maxPathsPerIndividuality = 3
    maxLevelSkillPoints = 100
    maxLevelAttributePoints = 100
    baseRespecGoldCost = 100
    respecGoldCostPerPreviousRespec = 50
    respecGoldCostPerAllocatedNode = 5
    expectedNodesPerVariant = 0
    expectedActivesPerVariant = 0
    expectedModifiersPerVariant = 0
    expectedPassivesPerVariant = 0
    expectedKeystonesPerVariant = 0
    expectedSupremesPerVariant = 0
    minBridgesPerVariant = 2
    maxBridgesPerVariant = 10
    maxBridgeChainDepth = 3
}
$treeRules | ConvertTo-Json -Depth 5 | Set-Content "data/balance/tree_rules.json" -Encoding UTF8

function As-JsonList([string[]]$items) {
    $l = New-Object 'System.Collections.Generic.List[string]'
    if ($null -ne $items) {
        foreach ($it in $items) { if (-not [string]::IsNullOrEmpty($it)) { $l.Add($it) } }
    }
    return ,$l.ToArray()
}

$catalog = @(
    [ordered]@{ id = "ind_infinito_espacial"; nameKey = "ind.infinito_espacial.name"; fantasySummaryKey = "ind.infinito_espacial.desc"; powerSourceId = "astral_lexicon"; rollWeight = 1.0; variantIds = (As-JsonList @("var_infinito_espacial_v1")) },
    [ordered]@{ id = "ind_santuario_cortes";  nameKey = "ind.santuario_cortes.name";  fantasySummaryKey = "ind.santuario_cortes.desc";  powerSourceId = "umbral_vessel";  rollWeight = 1.0; variantIds = (As-JsonList @("var_santuario_cortes_v1")) },
    [ordered]@{ id = "ind_punho_divergente";  nameKey = "ind.punho_divergente.name";  fantasySummaryKey = "ind.punho_divergente.desc";  powerSourceId = "iron_physique";  rollWeight = 1.0; variantIds = (As-JsonList @("var_punho_divergente_v1")) },
    [ordered]@{ id = "ind_triade_punho";      nameKey = "ind.triade_punho.name";      fantasySummaryKey = "ind.triade_punho.desc";      powerSourceId = "vow_weaver";     rollWeight = 1.0; variantIds = (As-JsonList @("var_triade_punho_v1")) },
    [ordered]@{ id = "ind_relampago_veloz";   nameKey = "ind.relampago_veloz.name";   fantasySummaryKey = "ind.relampago_veloz.desc";   powerSourceId = "breath_cadence"; rollWeight = 1.0; variantIds = (As-JsonList @("var_relampago_veloz_v1")) },
    [ordered]@{ id = "ind_elastico_adesivo";  nameKey = "ind.elastico_adesivo.name";  fantasySummaryKey = "ind.elastico_adesivo.desc";  powerSourceId = "crimson_covenant"; rollWeight = 1.0; variantIds = (As-JsonList @("var_elastico_adesivo_v1")) }
)
$catalog | ConvertTo-Json -Depth 6 | Set-Content "data/customization/individualities/catalog.json" -Encoding UTF8

$i18nAdditions = [ordered]@{}

function Add-PathVariant {
    param(
        [string]$IndId,
        [string]$VarId,
        [string]$Archetype,
        [string[]]$Markers,
        [object[]]$SkillChain,
        [object[]]$Bridges
    )
    $nodes = @()
    $prevSkillNodeId = $null
    $idx = 0
    foreach ($sc in $SkillChain) {
        $idx++
        $skId = $sc.skillId
        $stage = $sc.stage
        $kind = $sc.kind
        $reqLv = $sc.reqLv
        $skNodeId = "${VarId}_sk_${idx}"
        $upg1Id   = "${VarId}_upg_${idx}"
        $upg2Id   = "${VarId}_sub_${idx}"

        $nodes += [ordered]@{
            nodeId = $skNodeId
            nameKey = "skill.${skId}.name"
            descriptionKey = "skill.${skId}.desc"
            kind = $kind
            stage = $stage
            tier = $idx
            requiredLevel = $reqLv
            pointCost = 1
            parentNodeIds = if ($null -eq $prevSkillNodeId) { @() } else { @($prevSkillNodeId) }
            grantedSkillId = $skId
            targetModifierTag = "skill:${skId}|primary_unlock"
            damageMultiplierBonus = 0.0
            cooldownReductionMs = 0
            producedMarkers = @($Markers[0])
        }

        $nodes += [ordered]@{
            nodeId = $upg1Id
            nameKey = "node.${upg1Id}.name"
            descriptionKey = "node.${upg1Id}.desc"
            kind = "Modifier"
            stage = $stage
            tier = $idx
            requiredLevel = $reqLv
            pointCost = 1
            parentNodeIds = @($skNodeId)
            grantedSkillId = $null
            targetModifierTag = "skill:${skId}|$($sc.upg1Effect)"
            damageMultiplierBonus = 0.06
            cooldownReductionMs = 120
            producedMarkers = @($Markers[1])
        }
        $i18nAdditions["node.${upg1Id}.name"] = $sc.upg1Name
        $i18nAdditions["node.${upg1Id}.desc"] = $sc.upg1Desc

        $nodes += [ordered]@{
            nodeId = $upg2Id
            nameKey = "node.${upg2Id}.name"
            descriptionKey = "node.${upg2Id}.desc"
            kind = "Passive"
            stage = $stage
            tier = $idx + 1
            requiredLevel = $reqLv
            pointCost = 1
            parentNodeIds = @($upg1Id)
            grantedSkillId = $null
            targetModifierTag = "skill:${skId}|subupgrade:${upg1Id}|$($sc.upg2Effect)"
            damageMultiplierBonus = 0.05
            cooldownReductionMs = 80
            producedMarkers = @()
        }
        $i18nAdditions["node.${upg2Id}.name"] = $sc.upg2Name
        $i18nAdditions["node.${upg2Id}.desc"] = $sc.upg2Desc

        $prevSkillNodeId = $skNodeId
    }

    return [ordered]@{
        variantId = $VarId
        individualityId = $IndId
        nameKey = "var.${VarId}.name"
        playstyleArchetype = $Archetype
        playstyleSummaryKey = "var.${VarId}.summary"
        evolutionArcKey = "var.${VarId}.arc"
        isApproved = $true
        signatureMarkers = $Markers
        nodes = $nodes
        bridges = $Bridges
    }
}

$variants = @(
    (Add-PathVariant -IndId "ind_infinito_espacial" -VarId "var_infinito_espacial_v1" -Archetype "SpatialControl" -Markers @("mk_spatial", "mk_gravity") -SkillChain @(
        @{ skillId="infinito_lapso_azul"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_aoe_amplification"; upg1Name="Atracao Intensa"; upg1Desc="Amplifica o raio de puxao e o dano de esmagamento da Singularidade Azul."; upg2Effect="effect_slow_chill"; upg2Name="Distorcao Gravitacional"; upg2Desc="Aplica lentidao severa nos alvos puxados pelo nucleo azul." },
        @{ skillId="infinito_barreira_assintotica"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_shield_on_cast"; upg1Name="Divisao Perfeita"; upg1Desc="Gera escudo adicional ao ativar a Barreira do Infinito e reduz recarga."; upg2Effect="effect_energy_leech"; upg2Name="Eficiencia dos Olhos"; upg2Desc="Recupera energia ao interceptar projeteis ou golpes na barreira." },
        @{ skillId="infinito_reversao_vermelho"; stage="Mid"; kind="Active"; reqLv=1; upg1Effect="effect_crit_surge"; upg1Name="Divergencia Maxima"; upg1Desc="Eleva a chance de critico e o impacto na parede da Repulsao Carmesim."; upg2Effect="effect_execute_low_hp"; upg2Name="Fratura Espacial"; upg2Desc="Causa dano ampliado em alvos abaixo de 35% de vida arremessados pelo Vermelho." },
        @{ skillId="infinito_roxo_imaginario"; stage="Late"; kind="Keystone"; reqLv=1; upg1Effect="effect_aoe_amplification"; upg1Name="Massa Colossal"; upg1Desc="Amplifica o poder de destruicao e a velocidade de recarga da Massa Imaginaria: Roxo."; upg2Effect="effect_mark_detonator"; upg2Name="Aniquilacao Total"; upg2Desc="Aumenta o dano explosivo contra alvos sob efeitos de controle ou marca." },
        @{ skillId="infinito_dominio_vazio"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_energy_leech"; upg1Name="Sobrecarga Absoluta"; upg1Desc="Drena energia dos inimigos paralisados dentro do Horizonte Infinito."; upg2Effect="effect_shield_on_cast"; upg2Name="Soberania Cosmica"; upg2Desc="Concede barreira protetora extra ao expandir o dominio cosmico." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_infinito_cortes"; nameKey="br.br_infinito_cortes.name"; descriptionKey="br.br_infinito_cortes.desc"; anchorNodeId="var_infinito_espacial_v1_sk_3"; requiredLeftMarkers=@("mk_spatial"); requiredRightMarkers=@("mk_slash"); emittedMarkers=@("mk_rift_combo"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_infinito_raio";   nameKey="br.br_infinito_raio.name";   descriptionKey="br.br_infinito_raio.desc";   anchorNodeId="var_infinito_espacial_v1_sk_4"; requiredLeftMarkers=@("mk_gravity"); requiredRightMarkers=@("mk_volt");  emittedMarkers=@("mk_emp_combo");  internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.20; triggeredSkillId=$null }
    )),
    (Add-PathVariant -IndId "ind_santuario_cortes" -VarId "var_santuario_cortes_v1" -Archetype "LethalSlasher" -Markers @("mk_slash", "mk_flame") -SkillChain @(
        @{ skillId="santuario_desmantelar"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_crit_surge"; upg1Name="Laminas Invisiveis"; upg1Desc="Aumenta o critico e reduz a recarga das rajadas de Desmantelar."; upg2Effect="effect_execute_low_hp"; upg2Name="Corte Cirurgico"; upg2Desc="Executa inimigos feridos atingidos por Desmantelar." },
        @{ skillId="santuario_clivar"; stage="Mid"; kind="Active"; reqLv=1; upg1Effect="effect_lifesteal"; upg1Name="Teia Sanguinaria"; upg1Desc="Converte parte do dano dos 4 cortes rapidos de Clivar em cura vital."; upg2Effect="effect_mark_detonator"; upg2Name="Adaptacao Letal"; upg2Desc="Amplifica o dano de cada corte consecutivo da teia de Clivar." },
        @{ skillId="santuario_fornalha_chama"; stage="Late"; kind="Keystone"; reqLv=1; upg1Effect="effect_dot_burn"; upg1Name="Chama Divina"; upg1Desc="Adiciona queimadura intensa apos o pilar termobarico da Fornalha."; upg2Effect="effect_aoe_amplification"; upg2Name="Combustao Total"; upg2Desc="Expande o dano em area quando a Fornalha detona dentro do Altar." },
        @{ skillId="santuario_dominio_altar"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_aoe_amplification"; upg1Name="Chuva Incessante"; upg1Desc="Potencializa os cortes continuos a cada 0,25s dentro do Altar dos Cortes."; upg2Effect="effect_lifesteal"; upg2Name="Banquete do Altar"; upg2Desc="Drena vitalidade de todos os alvos fatiados pelo dominio aberto." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_cortes_divergente"; nameKey="br.br_cortes_divergente.name"; descriptionKey="br.br_cortes_divergente.desc"; anchorNodeId="var_santuario_cortes_v1_sk_2"; requiredLeftMarkers=@("mk_slash"); requiredRightMarkers=@("mk_impact"); emittedMarkers=@("mk_frenzy_combo"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_chama_voto";        nameKey="br.br_chama_voto.name";        descriptionKey="br.br_chama_voto.desc";        anchorNodeId="var_santuario_cortes_v1_sk_3"; requiredLeftMarkers=@("mk_flame"); requiredRightMarkers=@("mk_vow");    emittedMarkers=@("mk_ember_combo");  internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.25; triggeredSkillId=$null }
    )),
    (Add-PathVariant -IndId "ind_punho_divergente" -VarId "var_punho_divergente_v1" -Archetype "ZoneBrawler" -Markers @("mk_impact", "mk_zone") -SkillChain @(
        @{ skillId="divergente_impacto_duplo"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_mark_detonator"; upg1Name="Eco Retardado"; upg1Desc="Amplifica a segunda detonacao de aura azul do Punho Divergente."; upg2Effect="effect_slow_chill"; upg2Name="Quebra de Guarda"; upg2Desc="Desequilibra e desacelera o alvo atingido pelo impacto atrasado." },
        @{ skillId="divergente_salto_demolidor"; stage="Mid"; kind="Active"; reqLv=1; upg1Effect="effect_dash_momentum"; upg1Name="Impulso Sobre-Humano"; upg1Desc="Ganha rajada de velocidade apos o salto demolidor."; upg2Effect="effect_aoe_amplification"; upg2Name="Escombros Letais"; upg2Desc="Aumenta o dano de impacto em area ao estilhacar o solo." },
        @{ skillId="divergente_faisca_negra"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_crit_surge"; upg1Name="Sincronia Milionesima"; upg1Desc="Aumenta o poder critico e a frequencia da Faisca Negra."; upg2Effect="effect_lifesteal"; upg2Name="Foco da Zona"; upg2Desc="Enquanto na Zona, golpes drenam vitalidade e aceleram recargas." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_zona_triade"; nameKey="br.br_zona_triade.name"; descriptionKey="br.br_zona_triade.desc"; anchorNodeId="var_punho_divergente_v1_sk_3"; requiredLeftMarkers=@("mk_zone");   requiredRightMarkers=@("mk_vow");  emittedMarkers=@("mk_apex_brawl"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.24; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_impacto_volt";nameKey="br.br_impacto_volt.name";descriptionKey="br.br_impacto_volt.desc";anchorNodeId="var_punho_divergente_v1_sk_2"; requiredLeftMarkers=@("mk_impact"); requiredRightMarkers=@("mk_volt"); emittedMarkers=@("mk_shock_brawl");internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.20; triggeredSkillId=$null }
    )),
    (Add-PathVariant -IndId "ind_triade_punho" -VarId "var_triade_punho_v1" -Archetype "ChargedEnhancer" -Markers @("mk_vow", "mk_charge") -SkillChain @(
        @{ skillId="triade_papel"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_aoe_amplification"; upg1Name="Emissao Densa"; upg1Desc="Amplifica a explosao da esfera de aura da Triade: Papel."; upg2Effect="effect_energy_leech"; upg2Name="Fluxo Continuo"; upg2Desc="Recupera energia ao acertar inimigos com a esfera emitida." },
        @{ skillId="triade_tesoura"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_crit_surge"; upg1Name="Lamina Transmutada"; upg1Desc="Eleva a chance de critico e o corte da Triade: Tesoura."; upg2Effect="effect_execute_low_hp"; upg2Name="Corte Decisivo"; upg2Desc="Amplifica o dano contra alvos enfraquecidos no arco da lamina." },
        @{ skillId="triade_pedra"; stage="Mid"; kind="Keystone"; reqLv=1; upg1Effect="effect_execute_low_hp"; upg1Name="Primeiro Vem Pedra"; upg1Desc="Amplifica o impacto devastador e a colisao em parede da Triade: Pedra."; upg2Effect="effect_shield_on_cast"; upg2Name="Postura Inabalavel"; upg2Desc="Concede escudo protetor durante a carga estacionaria da Pedra." },
        @{ skillId="triade_voto_absoluto"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_lifesteal"; upg1Name="Determinacao Extrema"; upg1Desc="Converte parte do dano brutal do Voto Absoluto em sustentacao."; upg2Effect="effect_dash_momentum"; upg2Name="Auge Fisico"; upg2Desc="Prolonga o impulso de velocidade da transformacao suprema." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_triade_elastico"; nameKey="br.br_triade_elastico.name"; descriptionKey="br.br_triade_elastico.desc"; anchorNodeId="var_triade_punho_v1_sk_3"; requiredLeftMarkers=@("mk_charge"); requiredRightMarkers=@("mk_tether"); emittedMarkers=@("mk_pull_smash"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_voto_spatial";    nameKey="br.br_voto_spatial.name";    descriptionKey="br.br_voto_spatial.desc";    anchorNodeId="var_triade_punho_v1_sk_4"; requiredLeftMarkers=@("mk_vow");    requiredRightMarkers=@("mk_spatial");emittedMarkers=@("mk_bound_void"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.24; triggeredSkillId=$null }
    )),
    (Add-PathVariant -IndId "ind_relampago_veloz" -VarId "var_relampago_veloz_v1" -Archetype "LightningSpeedster" -Markers @("mk_volt", "mk_speed") -SkillChain @(
        @{ skillId="relampago_palma_eletrica"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_dash_momentum"; upg1Name="Passo Eletrico"; upg1Desc="Ganha impulso de velocidade imediato apos a Palma Relampago."; upg2Effect="effect_slow_chill"; upg2Name="Alta Voltagem"; upg2Desc="Aumenta a lentidao residual apos a paralisia eletrica." },
        @{ skillId="relampago_raio_celeste"; stage="Mid"; kind="Active"; reqLv=1; upg1Effect="effect_aoe_amplification"; upg1Name="Tempestade Celeste"; upg1Desc="Amplifica o dano em area e a cadeia eletrica do Raio Celeste."; upg2Effect="effect_crit_surge"; upg2Name="Descarga Critica"; upg2Desc="Eleva a chance de acerto critico do relampago vertical." },
        @{ skillId="relampago_velocidade_divina"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_thorns_reflect"; upg1Name="Redemoinho Instantaneo"; upg1Desc="Amplifica o contra-ataque automatico do Redemoinho sob Velocidade Relampago."; upg2Effect="effect_energy_leech"; upg2Name="Bateria Neural"; upg2Desc="Recarrega energia a cada contra-ataque eletrico disparado." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_raio_elastico"; nameKey="br.br_raio_elastico.name"; descriptionKey="br.br_raio_elastico.desc"; anchorNodeId="var_relampago_veloz_v1_sk_2"; requiredLeftMarkers=@("mk_volt");  requiredRightMarkers=@("mk_tether"); emittedMarkers=@("mk_wire_shock"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_speed_slash";   nameKey="br.br_speed_slash.name";   descriptionKey="br.br_speed_slash.desc";   anchorNodeId="var_relampago_veloz_v1_sk_3"; requiredLeftMarkers=@("mk_speed"); requiredRightMarkers=@("mk_slash");  emittedMarkers=@("mk_flash_cut");  internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null }
    )),
    (Add-PathVariant -IndId "ind_elastico_adesivo" -VarId "var_elastico_adesivo_v1" -Archetype "ElasticTrickster" -Markers @("mk_tether", "mk_illusion") -SkillChain @(
        @{ skillId="elastico_rajada_cartas"; stage="Early"; kind="Active"; reqLv=1; upg1Effect="effect_crit_surge"; upg1Name="Fio Afiado"; upg1Desc="Eleva o critico das 3 cartas cortantes da Rajada."; upg2Effect="effect_dot_burn"; upg2Name="Corte Profundo"; upg2Desc="Causa dano periodico de sangramento apos acertar as cartas." },
        @{ skillId="elastico_goma_adesiva"; stage="Mid"; kind="Keystone"; reqLv=1; upg1Effect="effect_mark_detonator"; upg1Name="Elasticidade Maxima"; upg1Desc="Amplifica o impacto do puxao e o bonus das cartas em alvos presos no fio."; upg2Effect="effect_slow_chill"; upg2Name="Aderencia Viscosa"; upg2Desc="Reduz a mobilidade do inimigo enquanto preso pelo fio elastico." },
        @{ skillId="elastico_textura_enganosa"; stage="Late"; kind="Supreme"; reqLv=1; upg1Effect="effect_dash_momentum"; upg1Name="Truque de Mestre"; upg1Desc="Aumenta a velocidade ao ficar furtivo apos criar o clone holografico."; upg2Effect="effect_thorns_reflect"; upg2Name="Emboscada de Cartas"; upg2Desc="Amplifica a explosao reativa quando inimigos atacam a ilusao." }
    ) -Bridges @(
        [ordered]@{ bridgeId="br_elastico_spatial"; nameKey="br.br_elastico_spatial.name"; descriptionKey="br.br_elastico_spatial.desc"; anchorNodeId="var_elastico_adesivo_v1_sk_2"; requiredLeftMarkers=@("mk_tether");   requiredRightMarkers=@("mk_gravity"); emittedMarkers=@("mk_snap_pull");  internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null },
        [ordered]@{ bridgeId="br_ilusao_zona";      nameKey="br.br_ilusao_zona.name";      descriptionKey="br.br_ilusao_zona.desc";      anchorNodeId="var_elastico_adesivo_v1_sk_3"; requiredLeftMarkers=@("mk_illusion"); requiredRightMarkers=@("mk_zone");    emittedMarkers=@("mk_feint_crit"); internalCooldownMs=1500; maxChainDepth=2; comboBonusMultiplier=1.22; triggeredSkillId=$null }
    ))
)

$variantsJson = ($variants | ConvertTo-Json -Depth 12)
$variantsJson = [regex]::Replace($variantsJson, '"(parentNodeIds|producedMarkers|requiredLeftMarkers|requiredRightMarkers|emittedMarkers)":\s*\{\s*\}', '"$1": []')
$variantsJson = [regex]::Replace($variantsJson, '"(parentNodeIds|producedMarkers|requiredLeftMarkers|requiredRightMarkers|emittedMarkers)":\s*"([^"]+)"', '"$1": ["$2"]')
$variantsJson | Set-Content "data/customization/individualities/variants/wave1_anime_variants.json" -Encoding UTF8

# ==============================================================================
# 6. CLEAN CONSTELLATION NODES & STARTER ITEMS (Zero references to deleted legacy skills!)
# ==============================================================================
$constellation = @(
    [ordered]@{ nodeId="core_origin"; nameKey="constellation.core_origin.name"; descriptionKey="constellation.core_origin.desc"; ring=0; powerSourceId=$null; isBridgeNode=$false; parentNodeIds=@(); requiredLevel=1; pointCost=0; requiredAwakeningStage=1; grantedSkillId=$null; bonusMaxHp=15; bonusMaxResource=10; bonusAttackPower=2 },
    [ordered]@{ nodeId="lexicon_r1"; nameKey="constellation.lexicon_r1.name"; descriptionKey="constellation.lexicon_r1.desc"; ring=1; powerSourceId="astral_lexicon"; isBridgeNode=$false; parentNodeIds=@("core_origin"); requiredLevel=2; pointCost=1; requiredAwakeningStage=1; grantedSkillId="infinito_lapso_azul"; bonusMaxHp=15; bonusMaxResource=20; bonusAttackPower=3 },
    [ordered]@{ nodeId="umbral_r1";  nameKey="constellation.umbral_r1.name";  descriptionKey="constellation.umbral_r1.desc";  ring=1; powerSourceId="umbral_vessel";  isBridgeNode=$false; parentNodeIds=@("core_origin"); requiredLevel=2; pointCost=1; requiredAwakeningStage=1; grantedSkillId="santuario_desmantelar"; bonusMaxHp=15; bonusMaxResource=15; bonusAttackPower=4 },
    [ordered]@{ nodeId="physique_r1";nameKey="constellation.physique_r1.name";descriptionKey="constellation.physique_r1.desc";ring=1; powerSourceId="iron_physique";  isBridgeNode=$false; parentNodeIds=@("core_origin"); requiredLevel=2; pointCost=1; requiredAwakeningStage=1; grantedSkillId="divergente_impacto_duplo"; bonusMaxHp=30; bonusMaxResource=10; bonusAttackPower=5 },
    [ordered]@{ nodeId="vow_r1";     nameKey="constellation.vow_r1.name";     descriptionKey="constellation.vow_r1.desc";     ring=1; powerSourceId="vow_weaver";     isBridgeNode=$false; parentNodeIds=@("core_origin"); requiredLevel=2; pointCost=1; requiredAwakeningStage=1; grantedSkillId="triade_papel"; bonusMaxHp=20; bonusMaxResource=15; bonusAttackPower=4 },
    [ordered]@{ nodeId="breath_r1";  nameKey="constellation.breath_r1.name";  descriptionKey="constellation.breath_r1.desc";  ring=1; powerSourceId="breath_cadence"; isBridgeNode=$false; parentNodeIds=@("core_origin"); requiredLevel=2; pointCost=1; requiredAwakeningStage=1; grantedSkillId="relampago_palma_eletrica"; bonusMaxHp=15; bonusMaxResource=15; bonusAttackPower=4 },
    [ordered]@{ nodeId="covenant_r1";nameKey="constellation.covenant_r1.name";descriptionKey="constellation.covenant_r1.desc";ring=1; powerSourceId="crimson_covenant";isBridgeNode=$false; parentNodeIds=@("core_origin"); requiredLevel=2; pointCost=1; requiredAwakeningStage=1; grantedSkillId="elastico_rajada_cartas"; bonusMaxHp=20; bonusMaxResource=15; bonusAttackPower=4 }
)
$constellation | ConvertTo-Json -Depth 6 | Set-Content "data/customization/constellation_nodes.json" -Encoding UTF8

# Clean the 2 legacy rune references in starter_items.json so zero deleted skill IDs remain
$starterItemsRaw = Get-Content "data/items/starter_items.json" -Raw
$starterItemsRaw = $starterItemsRaw.Replace('"grantedSkillId": "rune_umbral_bolt_item"', '"grantedSkillId": null')
$starterItemsRaw = $starterItemsRaw.Replace('"grantedSkillId": "rune_frostfire_wall_item"', '"grantedSkillId": null')
Set-Content -Path "data/items/starter_items.json" -Value $starterItemsRaw -Encoding UTF8

# Clean legacy itemSkillPoolIds in artifact_equipment_items.json so zero deleted itm_* skill IDs remain
$artifactItemsPath = "data/items/artifact_equipment_items.json"
if (Test-Path $artifactItemsPath) {
    $artJson = Get-Content $artifactItemsPath -Raw
    $artJson = [regex]::Replace($artJson, '"itemSkillPoolIds":\s*\[[^\]]*\]', '"itemSkillPoolIds": []')
    Set-Content -Path $artifactItemsPath -Value $artJson -Encoding UTF8
}

# ==============================================================================
# 7. MERGE CLEAN ANTI-IP PT-BR I18N ENTRIES
# ==============================================================================
$i18nPath = "data/i18n/pt-BR.json"
$i18nJson = Get-Content $i18nPath -Raw | ConvertFrom-Json
$i18nDict = [ordered]@{}
foreach ($prop in $i18nJson.PSObject.Properties) {
    $i18nDict[$prop.Name] = $prop.Value
}

$coreStrings = [ordered]@{
    # Individualidades & Variantes
    "ind.infinito_espacial.name" = "Infinito Espacial"
    "ind.infinito_espacial.desc" = "Manipulacao absoluta da distancia: barreira assintotica, atracao azul, repulsao carmesim, massa roxa e horizonte cosmico."
    "ind.santuario_cortes.name"  = "Altar das Laminas"
    "ind.santuario_cortes.desc"  = "Cortes invisiveis direcionais, teia de laminas adaptativas, flecha termobarica e dominio aberto de fatiamento incessante."
    "ind.punho_divergente.name"  = "Punho Divergente"
    "ind.punho_divergente.desc"  = "Combate corporal explosivo com impacto atrasado de energia, salto demolidor e golpes criticos espaciais que ativam a Zona."
    "ind.triade_punho.name"      = "Triade do Punho"
    "ind.triade_punho.desc"      = "Fortalecimento puro em tres formas carregadas (Pedra, Tesoura e Papel) culminando no Voto de Sacrificio Absoluto."
    "ind.relampago_veloz.name"   = "Relampago Veloz"
    "ind.relampago_veloz.desc"   = "Eletricidade pura de altissima velocidade, relampago vertical do ceu, pos-imagens e contra-ataque automatico do Redemoinho."
    "ind.elastico_adesivo.name"  = "Elastico Adesivo"
    "ind.elastico_adesivo.desc"  = "Fio elastico adesivo que fixa e puxa inimigos em tempo real, rajada de cartas cortantes e clone holografico enganoso."

    "var.var_infinito_espacial_v1.name"    = "Maestria do Infinito"
    "var.var_infinito_espacial_v1.summary" = "Controle espacial total do campo de batalha."
    "var.var_infinito_espacial_v1.arc"     = "Azul e Barreira -> Vermelho -> Roxo Imaginario e Horizonte Cosmico."
    "var.var_santuario_cortes_v1.name"     = "Maestria do Altar"
    "var.var_santuario_cortes_v1.summary"  = "Chuva implacavel de cortes e detonacao termobarica."
    "var.var_santuario_cortes_v1.arc"      = "Desmantelar -> Clivar -> Fornalha e Altar dos Cortes."
    "var.var_punho_divergente_v1.name"     = "Maestria da Zona"
    "var.var_punho_divergente_v1.summary"  = "Pressao corpo a corpo com impacto atrasado e Faisca Negra."
    "var.var_punho_divergente_v1.arc"      = "Punho Divergente -> Salto Demolidor -> Faisca Negra."
    "var.var_triade_punho_v1.name"         = "Maestria da Triade"
    "var.var_triade_punho_v1.summary"      = "Carga visivel de alto risco e dano explosivo."
    "var.var_triade_punho_v1.arc"          = "Papel e Tesoura -> Pedra -> Voto Absoluto."
    "var.var_relampago_veloz_v1.name"      = "Maestria do Relampago"
    "var.var_relampago_veloz_v1.summary"   = "Mobilidade extrema, paralisia e reflexo automatico."
    "var.var_relampago_veloz_v1.arc"       = "Palma -> Raio Celeste -> Velocidade Relampago."
    "var.var_elastico_adesivo_v1.name"     = "Maestria do Truque"
    "var.var_elastico_adesivo_v1.summary"  = "Reposicionamento forcado com fio elastico e ilusoes."
    "var.var_elastico_adesivo_v1.arc"      = "Cartas -> Fio Elastico -> Textura Enganosa."

    # 22 Skills Ultra-Fieis
    "skill.infinito_barreira_assintotica.name" = "Barreira do Infinito"
    "skill.infinito_barreira_assintotica.desc" = "Ativa Passiva (Ligar/Desligar): cria a barreira assintotica que desacelera e bloqueia projeteis e golpes nao-dominio enquanto ligada. Consome 6 Fluxo/s no inicio, subindo +2/s ate 26/s (desliga ao clicar novamente ou ao acabar a energia)."
    "skill.infinito_lapso_azul.name"           = "Lapso: Singularidade Azul"
    "skill.infinito_lapso_azul.desc"           = "Cria um vacuo gravitacional azul que puxa continuamente inimigos em raio 3 para o centro esmagando-os por 2 segundos."
    "skill.infinito_reversao_vermelho.name"    = "Reversao: Repulsao Carmesim"
    "skill.infinito_reversao_vermelho.desc"    = "Condensa esfera carmesim (0,45s) e dispara explosao repulsiva que arremessa inimigos 5 SQMs, atordoando contra paredes."
    "skill.infinito_roxo_imaginario.name"      = "Massa Imaginaria: Roxo"
    "skill.infinito_roxo_imaginario.desc"      = "Converge Azul e Vermelho (0,7s) e lanca esfera roxa colossal 3x3 que atravessa 10 SQMs pulverizando paredes e tudo no caminho."
    "skill.infinito_dominio_vazio.name"        = "Expansao: Horizonte Infinito"
    "skill.infinito_dominio_vazio.desc"        = "Envolve raio 6 em um universo cosmico que paralisa totalmente inimigos sem contramedida por sobrecarga sensorial."

    "skill.santuario_desmantelar.name"         = "Desmantelar"
    "skill.santuario_desmantelar.desc"         = "Dispara rajada instantanea de cortes invisiveis afiados em linha, rasgando inimigos e destruindo paredes temporarias."
    "skill.santuario_clivar.name"              = "Clivar"
    "skill.santuario_clivar.desc"              = "Tecnica de contato que adapta o corte a resistencia do alvo, gravando uma teia carmesim e desferindo 4 cortes ultra-rapidos."
    "skill.santuario_fornalha_chama.name"      = "Fornalha: Flecha Solar"
    "skill.santuario_fornalha_chama.desc"      = "Canaliza flecha de chamas divinas (0,85s) criando pilar termobarico gigante; dentro do Altar dos Cortes, detona TODO o dominio!"
    "skill.santuario_dominio_altar.name"       = "Expansao: Altar dos Cortes"
    "skill.santuario_dominio_altar.desc"       = "Dominio aberto de raio 7: ergue um altar colossal no centro enquanto uma chuva incessante de cortes fatia inimigos a cada 0,25s."

    "skill.divergente_impacto_duplo.name"      = "Punho Divergente"
    "skill.divergente_impacto_duplo.desc"      = "Soco fisico imediato seguido por uma segunda onda azul de energia que explode no corpo do inimigo 0,65s depois."
    "skill.divergente_faisca_negra.name"       = "Faisca Negra"
    "skill.divergente_faisca_negra.desc"       = "Golpe de distorcao espacial com raios negro-carmesim, impacto congelado e inversao de cor que ativa o estado Zona (120% potencial)."
    "skill.divergente_salto_demolidor.name"    = "Salto Demolidor"
    "skill.divergente_salto_demolidor.desc"    = "Salta em alta velocidade estilhacando o chao em uma onda cinetica que arremessa inimigos e quebra barreiras."

    "skill.triade_pedra.name"                  = "Triade: Pedra"
    "skill.triade_pedra.desc"                  = "Postura de carga dourada (0,9s) seguida de soco colossal que arremessa o inimigo 4 SQMs causando dano massivo e stun em paredes."
    "skill.triade_tesoura.name"                = "Triade: Tesoura"
    "skill.triade_tesoura.desc"                = "Carga breve (0,35s) que projeta uma lamina longa de aura dourada varrendo inimigos a frente em arco cortante."
    "skill.triade_papel.name"                  = "Triade: Papel"
    "skill.triade_papel.desc"                  = "Carga breve (0,35s) emitindo uma esfera flamejante de aura que atravessa o campo em linha reta e detona ao impactar."
    "skill.triade_voto_absoluto.name"          = "Voto de Sacrificio Absoluto"
    "skill.triade_voto_absoluto.desc"          = "Sacrifica vitalidade invocando coluna negro-dourada aos ceus: dano e velocidade extremos por 10s sob voto severo."

    "skill.relampago_palma_eletrica.name"      = "Palma Relampago"
    "skill.relampago_palma_eletrica.desc"      = "Avanca instantaneamente com descarga eletrica azul-branca que paralisa brevemente o alvo ao toque."
    "skill.relampago_raio_celeste.name"        = "Raio Celeste"
    "skill.relampago_raio_celeste.desc"        = "Convoca um relampago vertical colossal caindo do ceu sobre a area 3x3 com flash branco-azul e paralisia."
    "skill.relampago_velocidade_divina.name"   = "Velocidade Relampago"
    "skill.relampago_velocidade_divina.desc"   = "Ativa Passiva (Ligar/Desligar): envolve o corpo em carga eletrica com +65% velocidade, pos-imagens e Redemoinho (contra-ataque automatico). Consome 12 Fluxo/s (subindo +1,5/s ate 24/s) e +6 Fluxo a cada contra-ataque."

    "skill.elastico_goma_adesiva.name"         = "Fio Elastico Adesivo"
    "skill.elastico_goma_adesiva.desc"         = "1o uso fixa fio rosa elastico visivel no inimigo; 2o uso contrai o fio puxando o alvo violentamente com impacto e atordoamento."
    "skill.elastico_rajada_cartas.name"        = "Rajada de Cartas Afiadas"
    "skill.elastico_rajada_cartas.desc"        = "Dispara 3 cartas cortantes energizadas em sequencia rapida; causa dano extra em alvos presos pelo Fio Elastico."
    "skill.elastico_textura_enganosa.name"     = "Textura Enganosa"
    "skill.elastico_textura_enganosa.desc"     = "Cria clone holografico no tile atual enquanto voce entra em furtividade; o clone explode em cartas se for atacado."

    # Falas de canalizacao (Speech Bubbles)
    "speech.reversao_vermelho" = "Reversao... Vermelho!"
    "speech.roxo_imaginario"   = "Tecnica Imaginaria... Roxo!"
    "speech.dominio_vazio"     = "Expansao de Dominio: Horizonte Infinito!"
    "speech.fornalha_abra"     = "Fornalha... Abra!"
    "speech.dominio_altar"     = "Expansao de Dominio: Altar dos Cortes!"
    "speech.triade_pedra"      = "Primeiro vem... PEDRA!"
    "speech.triade_tesoura"    = "Primeiro vem... TESOURA!"
    "speech.triade_papel"      = "Primeiro vem... PAPEL!"
    "speech.voto_absoluto"     = "Eu entrego tudo... por este instante!"
    "vow.voto_sacrificio_total.desc" = "Voto extremo: sacrifica 22% da vida e proibe autocura tecnica em troca de pico absoluto por 10s."

    # Pontes tematicas
    "br.br_infinito_cortes.name" = "Fenda Cortante"
    "br.br_infinito_cortes.desc" = "Sinergia entre controle espacial e cortes direcionais (+22% dano em combo)."
    "br.br_infinito_raio.name"   = "Pulso Eletromagnetico"
    "br.br_infinito_raio.desc"   = "Sinergia entre gravidade e descargas eletricas (+20% dano em combo)."
    "br.br_cortes_divergente.name" = "Frenesi de Impacto"
    "br.br_cortes_divergente.desc" = "Sinergia entre cortes rapidos e golpes de impacto (+22% dano em combo)."
    "br.br_chama_voto.name"      = "Chama do Voto"
    "br.br_chama_voto.desc"      = "Sinergia entre chamas termobaricas e votos de carga (+25% dano em combo)."
    "br.br_zona_triade.name"     = "Auge da Zona"
    "br.br_zona_triade.desc"     = "Sinergia entre estado Zona e votos fisicos (+24% dano em combo)."
    "br.br_impacto_volt.name"    = "Soco Trovejante"
    "br.br_impacto_volt.desc"    = "Sinergia entre golpes cineticos e relampagos (+20% dano em combo)."
    "br.br_triade_elastico.name" = "Puxao Esmagador"
    "br.br_triade_elastico.desc" = "Sinergia entre fio elastico e golpe carregado (+22% dano em combo)."
    "br.br_voto_spatial.name"    = "Contrato do Vazio"
    "br.br_voto_spatial.desc"    = "Sinergia entre votos de sacrificio e controle espacial (+24% dano em combo)."
    "br.br_raio_elastico.name"   = "Fio Condutor"
    "br.br_raio_elastico.desc"   = "Sinergia entre eletricidade e fio elastico (+22% dano em combo)."
    "br.br_speed_slash.name"     = "Corte na Velocidade da Luz"
    "br.br_speed_slash.desc"     = "Sinergia entre alta velocidade e laminas (+22% dano em combo)."
    "br.br_elastico_spatial.name"= "Armadilha Gravitacional"
    "br.br_elastico_spatial.desc"= "Sinergia entre fio elastico e atracao espacial (+22% dano em combo)."
    "br.br_ilusao_zona.name"     = "Finta Letal"
    "br.br_ilusao_zona.desc"     = "Sinergia entre ilusao holografica e estado Zona (+22% dano em combo)."

    # Internal monster innate skills
    "mskill.crimson_wave_slash.name"     = "Onda Cortante"
    "mskill.crimson_wave_slash.desc"     = "Ataque frontal de criatura."
    "mskill.umbral_lance_bolt.name"      = "Lanca Sombria"
    "mskill.umbral_lance_bolt.desc"      = "Projetil sombrio de criatura."
    "mskill.bipolar_frostfire_wall.name" = "Pulso Elemental"
    "mskill.bipolar_frostfire_wall.desc" = "Area elemental de criatura."
    "mskill.quickdraw_glyph_pierce.name" = "Disparo Rapido"
    "mskill.quickdraw_glyph_pierce.desc" = "Projetil rapido de criatura."
    "mskill.sentinel_echo_summon.name"   = "Eco Sombrio"
    "mskill.sentinel_echo_summon.desc"   = "Onda sombria de criatura."
    "mskill.lunar_crescent_beam.name"    = "Feixe Crescente"
    "mskill.lunar_crescent_beam.desc"    = "Feixe telegrafado de chefe."
}

foreach ($kv in $coreStrings.GetEnumerator()) { $i18nDict[$kv.Key] = $kv.Value }
foreach ($kv in $i18nAdditions.GetEnumerator()) { $i18nDict[$kv.Key] = $kv.Value }

$i18nDict | ConvertTo-Json -Depth 4 | Set-Content $i18nPath -Encoding UTF8

Write-Output "=== WAVE 1 CLEAN CATALOG GENERATED: 12 JJK + 10 HxH + 6 Monster Innate | 6 Individualities | 66 Curated Nodes | 12 Bridges ==="
