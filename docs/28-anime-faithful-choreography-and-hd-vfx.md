# 28 — Coreografia Multi-Fase Fiel aos Animes, VFX 2D HD (Nano Banana) & Catálogo Wave 1 + Wave 2

> **Status:** Implementado, auditado (`SchemaErrors=0 | IpLeaks=0 | SkillsAudited=52 | Simulated=52/52 | Approved=True`) e empacotado em `data/bundles/world_v1.pak`.

---

## 1. Visão Geral

Para fazer as habilidades do **Slopia** parecerem e se comportarem exatamente como nos animes em combate tempo real a **20 Hz** (sem custos externos de nuvem e mantendo 100% da autoridade determinística no servidor), o sistema foi reestruturado em quatro pilares:

1. **Reset Limpo do Catálogo de Skills de Jogador (Wave 1):**
   - Todas as skills legadas genéricas foram removidas de `data/skills/` e `data/customization/individualities/variants/`.
   - O catálogo de jogadores da **Wave 1** entrega **6 Individualidades curadas** com **22 skills ultra-fiéis** distribuídas nos 6 caminhos da Skill Tree radial (`66` nós curados com espinha `Skill → Melhoria Tier-1 → Sub-melhoria Tier-2` + `12` pontes semânticas), mais **6 habilidades internas de monstros** isoladas em `data/skills/monster_innate_skills.json` com `SkillScope.Monster` (nunca expostas a jogadores).
2. **Motor Declarativo de Coreografia Multi-Fase no Servidor (`AuthoritativeWorldLoop.AnimeChoreography.cs`):**
   - `SkillChoreographySpec` (`src/Slopia.Content/SkillChoreographyModels.cs`) descreve passo a passo o comportamento de cada técnica sem hardcode por personagem: canalização real (`castTimeMs` com trava opcional de movimento, balão de fala `channelSpeechKey` e interrupção por Hard CC), esferas móveis destrutivas 3×3 (`MovingDestructiveOrb`), vórtices gravitacionais contínuos (`ContinuousGravityVortex`), empurrão com esmagamento em parede + stun (`WallSlamKnockback`), Domínios Espaciais com identidade própria (`ExpandAnimeDomain` — paralisia sensorial ou chuva contínua de cortes a cada 250 ms com contramedida de Domínio Simples e sinergia de detonação termobárica), detonação retardada ancorada no corpo (`DelayedBodyExplosion`), impacto com *hitstop* + inversão cromática + estado Zona (`BlackFlashStrike`), barreira assintótica que para ataques não-domínio (`ToggleAsymptoticBarrier`), aura elétrica com pós-imagens e contra-ataque automático (`ToggleGodspeedWhirlwind`), elo elástico vivo com puxão em 2º cast (`ElasticTetherAttachOrYank`), rajada rápida de 3 disparos com bônus em alvos conectados (`RapidCardVolley`), clone/isca + furtividade (`DecoyStealthSwap`), pacto de sacrifício com exaustão pós-expiração (`SacrificeVowTransformation`) e **Ativas Passivas / Skills Toggle (`AnimeSustainedToggleSpec`)** com suporte aos **4 modelos de manutenção** (Mana/s fixo ou crescente até teto + custo extra por proc, HP/s fixo ou crescente com piso seguro, reserva/redução de HP Máximo enquanto ativa e reserva/redução de Mana Máxima enquanto ativa, restaurados integralmente ao desligar ou morrer).
   - Na Wave 1, operam como **Ativas Passivas (Ligar/Desligar)**: `infinito_barreira_assintotica` (`6 → 26 Fluxo/s`, rampa `+2/s`, recarga `2,0s` ao desligar) e `relampago_velocidade_divina` (`12 → 24 Fluxo/s`, rampa `+1,5/s` + `6 Fluxo` por contra-ataque Redemoinho, recarga `3,0s` ao desligar), com indicador visual **`ON` pulsante** na Hotbar e resumo de manutenção na Skill Tree/tooltips.
3. **Protocolo Binário Cinemático (`0xA0..0xA4`):**
   - `SkillCinematicVfxPacket (0xA0)` — dispara sprite sheets 2D HD ancoradas no mundo, no ator, em feixe direcional, em esfera móvel ou do céu ao chão.
   - `ActiveDomainSyncPacket (0xA1)` — sincroniza domínios ativos (centro, raio circular, tema, backdrop/centerpiece e tempo restante).
   - `ActiveTetherSyncPacket (0xA2)` — sincroniza elos elásticos vivos entre entidades ou pontos no mundo.
   - `ActorAuraAndChannelSyncPacket (0xA3)` — sincroniza progresso de canalização, auras persistentes, pós-imagens, Barreira Assintótica e estado Zona.
   - `CinematicImpactEventPacket (0xA4)` — dispara *hitstop* local visual, flash/inversão de tela (`BlackFlashInvert`, `ElectricWhiteFlash`, `GoldenImpactFlash`, `CosmicDomainTint`, `CrimsonDomainTint`) e shake de câmera.
4. **Renderizador Multi-Camadas 2D HD no Cliente (`CinematicAnimeVfxRenderer.cs`):**
   - Sobre o mapa clássico 2.5D do Tibia, o cliente executa 4 passadas dedicadas no `DrawWorldViewport`:
     1. `DrawDomainsUnderEntities` — fundos cósmicos/santuários circulares abaixo das entidades.
     2. `DrawAfterimagesAndOpaqueCores` — trilhas de pós-imagens elétricas e núcleos opacos (`AlphaBlend`) como o Santuário central e pilares de sacrifício.
     3. `DrawAdditiveAnimeVfxAurasAndTethers` — sprite sheets 2D HD (`128px–384px`, RGBA 32-bit, `BlendState.Additive` + `SamplerState.LinearClamp`), auras de canalização, barreira assintótica, esferas móveis, feixes, elos elásticos ondulantes em tempo real e cortes cinemáticos.
     4. `DrawScreenPostFx` — *hitstop* visual breve, inversão de cor estilo Faísca Negra, vinhetas de domínio e flashes de impacto.

---

## 2. Catálogo Wave 1 (Anti-IP & Fidelidade Mecânica)

Todos os textos públicos ficam em `data/i18n/pt-BR.json` com **0 vazamentos de IP** (`IpLeakScanner`), enquanto as fichas de referência canônicas permanecem exclusivamente offline em `tools/ApprovalStudio/private-references/anime_fidelity_blueprints.json`.

| Individualidade (ID) | Skills Curadas | Destaques de Comportamento 20 Hz |
|---|---|---|
| `ind_infinito_espacial` | `infinito_barreira_assintotica`, `infinito_lapso_azul`, `infinito_reversao_vermelho`, `infinito_vazio_purpura`, `infinito_dominio_vazio` | Barreira assintótica contínua, vórtice de sucção, repulsão com wall-slam, esfera 3×3 que apaga Magic Walls e Domínio Cósmico com paralisia sensorial |
| `ind_santuario_cortes` | `santuario_desmantelar`, `santuario_clivar`, `santuario_fornalha_chama`, `santuario_dominio_altar` | Feixe cortante, teia multi-hit 4×, Domínio Aberto com chuva de cortes a cada 250 ms e sinergia termobárica que incendeia todo o domínio ativo |
| `ind_impacto_divergente` | `divergente_impacto_duplo`, `divergente_faisca_negra`, `divergente_arremesso_escombros` | Segundo golpe retardado ancorado no alvo após 650 ms, golpe crítico com *hitstop* + inversão cromática + Zona e arremesso de escombros |
| `ind_triade_voto` | `triade_pedra`, `triade_tesoura`, `triade_papel`, `triade_voto_absoluto` | Canalização vocal com trava, soco wall-slam, lâmina em cone, orbe projétil e Pacto de Sacrifício com pilar vertical + exaustão posterior |
| `ind_relampago_divino` | `relampago_palma_eletrica`, `relampago_raio_celeste`, `relampago_velocidade_divina` | Dash elétrico com atordoamento, raio vertical do céu ao chão e Velocidade Divina com pós-imagens e contra-ataque automático ao entrar no alcance |
| `ind_elastico_ilusao` | `elastico_goma_adesiva`, `elastico_rajada_cartas`, `elastico_textura_enganosa` | Elo elástico vivo (1º cast prende, 2º cast puxa contra paredes), rajada de 3 cartas (+45% em alvos presos) e isca explosiva com furtividade |

---

## 3. Pipeline Offline de VFX 2D HD (`data/sprites/vfx/`)

- Manifesto: `data/sprites/vfx/vfx_manifest.json` (50 folhas PNG RGBA 32-bit em `192px–384px`, 4–8 quadros horizontais por efeito — **33 Nano Banana + 17 HD 2D RGBA Synth** aguardando upgrade na próxima janela de cota do Nano Banana).
- Processador: `tools/vfx-pipeline/process_vfx_sheets.ps1` (C# `System.Drawing` `LockBits`, sem dependências externas pagas):
  - Converte os brutos gerados pelo **Nano Banana** arquivados em `data/sprites/vfx/raw/` (remoção de fundo preto/chroma-green → canal alpha luminoso limpo + centralização por quadro).
  - **Wave 1 (`26/26` Nano Banana)** + **Wave 2 (`7/24` assinaturas Nano Banana + `17/24` folhas HD 2D RGBA dedicadas)** processadas em `data/sprites/vfx/`.
- Geradores de Catálogo: `tools/vfx-pipeline/build_wave1_clean_catalog.ps1` e `tools/vfx-pipeline/build_wave2_catalog.ps1`.
- Migração automática de contas legadas: `TcpRealtimeServer.cs` sorteia deterministicamente **6 de 12 Individualidades** na criação de personagem ou fallback, mantendo o limite fixo de 6 caminhos para jogadores normais.

---

## 4. Expansão Wave 2 (6 Novas Individualidades / 24 Skills Ultra-Fiéis + Painel Admin `Darkaivos`)

- **Total atual no jogo:** **12 Individualidades / 46 Skills de Jogador + 6 Skills Internas de Monstros = 52 Skills** (`138` nós curados `Skill → Melhoria Tier-1 → Sub-melhoria Tier-2` + `24` pontes semânticas), com **0 vazamentos de IP** em `data/i18n/pt-BR.json` e nomes originais exclusivamente no overlay local gitignored (`data/i18n/pt-BR.local.json`).
- **6 Novos Passos Coreográficos (`ChoreographyStepKind 20..25`):** `AbsorbCurseOrb` (acervo de cargas), `ConsumeStockpileSpiralBeam` (fusão de invocações + cargas escalando o feixe espiral), `AdaptiveGuardianSummon` (invocações físicas + guardião com Roda Dourada reduzindo dano recebido em `15%/carga` até `60%`), `SonicCommandFreeze` (cone sônico paralisante), `ReflectiveWordBarrier` (barreira reflexiva que devolve `115%` do golpe + repulsão) e `DrainAllEnergySolarBeam` (drena toda a energia restante para escalar o feixe solar + exaustão), além de `BypassesShields`, `HealSelfPotency`, `CleanseDebuffs` (utilizável mesmo sob stun/root para purificar CC) e auras periódicas de dreno/roubo de vida em toggles (`PeriodicDrainAuraRadiusSqm`).
- **3 Novas Ativas Passivas (Ligar/Desligar) na Wave 2:**
  - `escarlate_tempo_imperador`: reserva `15%` da Vida Máxima (restaurada ao desligar) + dreno crescente `12 → 32 HP/s` (piso `25 HP`) concedendo `+45%` em todas as skills `escarlate_*`.
  - `abissal_massa_devoradora`: dreno crescente `10 → 26 Fluxo/s` mantendo miasma roxo com olhos (`AlphaBlend` sob o conjurador em raio 4) que desacelera e drena HP + Mana a cada `0,5s` com roubo de vida.
  - `espelho_manifestacao_guardia`: dreno crescente `10 → 24 Fluxo/s` concedendo `+35%` dano, `+15%` velocidade e `+45%` no `espelho_raio_puro`.
- **Regra dos 6 Caminhos & Conta Admin Exclusiva `Darkaivos`:**
  - Jogadores normais sempre recebem **6 caminhos sorteados aleatoriamente** dentre as 12 Individualidades sem escolha livre.
  - Somente a conta autenticada com login **`Darkaivos`** (`IsAdminAccount` verificado autoritativamente no servidor em `TcpRealtimeServer.cs` e `AuthoritativeWorldLoop.SixPathTree.cs`) recebe acesso ao pacote `AdminSetIndividualitiesIntentPacket (0x1D)`, ao comando `/adminpaths [onda1|onda2|list|id1,...]` e ao botão **`ADMIN: 6 CAMINHOS`** dentro da Skill Tree (`SkillTreeModalController.cs`). Qualquer outra conta recebe `Acesso negado`.
