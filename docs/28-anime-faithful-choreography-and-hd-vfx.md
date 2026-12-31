# 28 — Coreografia Multi-Fase Fiel aos Animes, VFX 2D HD (Nano Banana) & Catálogo Wave 1 + Wave 2

> **Status:** Implementado, auditado (`SchemaErrors=0 | IpLeaks=0 | SkillsAudited=54 | Simulated=54/54 | Approved=True`) e empacotado em `data/bundles/world_v1.pak`.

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

## 3. Pipeline Offline de VFX 2D HD (`data/sprites/vfx/`) & Sprites Únicas de Invocações (`data/sprites/summons/`)

- Manifesto VFX: `data/sprites/vfx/vfx_manifest.json` (**51 folhas PNG RGBA 32-bit** em `192px–384px`, 4–8 quadros horizontais por efeito — **33 Nano Banana + 18 HD 2D RGBA Synth**, incluindo `vfx_yuta_domain_katanas.png`).
- Sprites Únicas de Invocações (`data/sprites/summons/outfit_9001.png .. outfit_9013.png`): geradas por `tools/vfx-pipeline/generate_summon_sprites.ps1` e carregadas diretamente por `GpuSpriteCache.GetOutfitTexture` / `Slopia.Client/Program.cs` (centralizadas e espelháveis por direção):
  - **10 Sombras canônicas** (`9001` Cão Divino Branco, `9002` Cão Divino Preto, `9003` Nue, `9004` Grande Serpente, `9005` Sapo, `9006` Elefante Máximo, `9007` Fuga de Coelhos, `9008` Cervo Redondo, `9009` Boi Perfurante, `9010` Funeral do Tigre, `9011` General Mahoraga), **Rika** (`9012`) e **Quimera das Sombras** (`9013`).
- Fila Nano Banana (`tools/vfx-pipeline/nano_banana_queue.json`): registra as **13 sprites de criaturas** (`chroma_green` em `data/sprites/summons/raw/`) + **18 folhas VFX restantes** prontas para substituição automática assim que a janela de cota do Nano Banana renovar.
- Processador: `tools/vfx-pipeline/process_vfx_sheets.ps1` (C# `System.Drawing` `LockBits`, sem dependências externas pagas).
- Geradores de Catálogo: `tools/vfx-pipeline/build_wave1_clean_catalog.ps1` e `tools/vfx-pipeline/build_wave2_catalog.ps1`.
- Migração automática de contas legadas: `TcpRealtimeServer.cs` sorteia deterministicamente **6 de 12 Individualidades** na criação de personagem ou fallback, mantendo o limite fixo de 6 caminhos para jogadores normais.

---

## 4. Expansão Wave 2 (6 Individualidades / 26 Skills — Reforma Zero Atalhos Genéricos & Painel Admin `Darkaivos`)

- **Total atual no jogo:** **12 Individualidades / 48 Skills de Jogador + 6 Skills Internas de Monstros = 54 Skills** (`144` nós curados `Skill → Melhoria Tier-1 → Sub-melhoria Tier-2` + `24` pontes semânticas), com **0 vazamentos de IP** em `data/i18n/pt-BR.json` e nomes originais exclusivamente no overlay local gitignored (`data/i18n/pt-BR.local.json`).
- **Regra Inviolável — Zero Atalhos Genéricos (`.agents/skills/slopia-anime-skills-wave/SKILL.md`):** Nenhuma mecânica central de anime pode ser aproximada por contador genérico, buff genérico ou invocação fixa; cada sistema central é implementado no servidor 20 Hz em `AuthoritativeWorldLoop.Wave2AnimeSystems.cs` + `ChoreographyStepKind 20..35` e persistido em SQLite v10 (`captured_spirits_json` e `copied_skills_json`):
  1. **Manipulação de Acervo (`ind_acervo_espirito` — 4 skills):** `acervo_esfera_absorcao` captura monstros selvagens reais (`<= 40% HP` ou `>= 10` níveis abaixo) no cofre persistente `CapturedSpirits` preservando sprite, atributos e `SkillIds` originais; `acervo_enxame_centopeias` invoca 1 entidade capturada por vez **sem limite de quantidade e sem timer de expiração** (`ulong.MaxValue`), lutando com **todas as skills originais do monstro** sem fogo amigo até morrer (a morte remove definitivamente do cofre); `acervo_exercito_maldicoes` solta TODA a reserva simultaneamente ou recolhe sobreviventes salvando o HP (mais comando `/acervo`); `acervo_espiral_maxima` sacrifica permanentemente todas as entidades invocadas em campo para escalar sem teto artificial.
  2. **Dez Sombras Canônicas (`ind_dez_sombras` — 5 skills):** Registro das **10 Sombras canônicas** com habilidades próprias (`ExecuteTenShadowAbility`) e sprites únicas (`outfit_9001..9011.png`): `sombras_invocar_shikigami` (invoca 1 das 10 Sombras por 30s — múltiplas entidades para Cães Divinos 2×, Sapos 2× e Coelhos 5×), `sombras_quimera_fusao` (funde aleatoriamente 1–3 das 10 Sombras numa Quimera `outfit_9013.png` por 30s somando poderes e skills), `sombras_habilidade_emprestada` (sorteia e executa diretamente a habilidade de 1 das 10 Sombras), `sombras_jardim_quimera` (Expansão de Domínio raio 6 por 12s que **invoca TODAS as 10 Sombras simultaneamente**) e `sombras_roda_adaptacao` (**Ativa Passiva Toggle**: `10 → 30 Fluxo/s`, rampa `+2,5/s`, gira a Roda Dourada adaptando especificamente por assinatura de skill/elemento em `30% → 60% → 85% → 100% IMUNE` + cura `12%` do HP Máximo a cada giro).
  3. **Rainha do Espelho (`ind_rainha_espelho` — 5 skills):** `espelho_manifestacao_guardia` (**Toggle** `10 → 24 Fluxo/s`) manifesta fisicamente a Guardiã (`outfit_9012.png`) lutando ao lado do jogador enquanto ativa; `espelho_lamina_copiada` copia a última skill usada pelo alvo (ou skill principal do monstro) para o **cofre vitalício permanente `CopiedSkillVault`** (SQLite v10 — sobrevive morte e logout!) e permite dispará-la no próximo uso; `espelho_dominio_amor_verdadeiro` (**Domínio `TrueMutualLove`**, raio 6 por 9s, `vfx_yuta_domain_katanas`) invoca katanas a cada `1,0s` sorteando e disparando skills reais do cofre vitalício de skills já copiadas; `espelho_decreto_vocal` (cone sônico paralisante) e `espelho_raio_puro` (feixe `+45%` com a Guardiã ativa).
  4. **Correntes Escarlates (`ind_correntes_escarlate` — 4 skills):** `escarlate_tempo_imperador` (**Toggle**: reserva `15%` do HP Máximo + drena `12 → 32 HP/s`, piso `25 HP`, `+45%` em todas as `escarlate_*`), `escarlate_corrente_prisao` (**Zetsu Forçado** — corrente dourada `4s` prendendo o alvo, removendo escudos/toggles e bloqueando qualquer skill via `ZetsuSilencedUntilTick`), `escarlate_corrente_cura` (cura + purifica CC utilizável mesmo sob stun/root) e `escarlate_corrente_julgamento` (**Sentença no Coração `6s`** — se a vítima tentar lançar qualquer skill OU andar `> 2 SQMs` da âncora, sofre execução letal ignorando escudos/defesa).
  5. **Verbo Abissal (`ind_verbo_abissal` — 4 skills):** `abissal_chuva_espadas` fixa uma **zona estacionária de 5 segundos (raio 3)** no tile do inimigo mirado (não persegue se o alvo sair), chovendo espadas a cada `0,5s`; `abissal_decreto_retorne` (reflexão `115%` + repulsão), `abissal_tridente_submundo` (perfura escudos e destrói Magic Walls) e `abissal_massa_devoradora` (**Toggle** `10 → 26 Fluxo/s` com miasma roxo `AlphaBlend` drenando HP + Mana com roubo de vida).
  6. **Cem Palmas (`ind_cem_palmas` — 4 skills):** `palmas_primeira_mao` (palma vertical com stun), `palmas_terceira_mao` (onda wall-slam), `palmas_nonagesima_nona` (`RapidPalmBarrageWithKnockback` dedicado: 6 impactos rápidos com empurrão wall-slam de 4 SQMs no 6º golpe) e `palmas_mao_zero` (drena toda a energia restante escalando feixe solar que ignora escudos + exaustão).
- **Regra dos 6 Caminhos & Conta Admin Exclusiva `Darkaivos`:**
  - Jogadores normais sempre recebem **6 caminhos sorteados aleatoriamente** dentre as 12 Individualidades sem escolha livre.
  - Somente a conta autenticada com login **`Darkaivos`** (`IsAdminAccount` verificado autoritativamente no servidor em `TcpRealtimeServer.cs` e `AuthoritativeWorldLoop.SixPathTree.cs`) recebe acesso ao pacote `AdminSetIndividualitiesIntentPacket (0x1D)`, ao comando `/adminpaths [onda1|onda2|list|id1,...]` e ao botão **`ADMIN: 6 CAMINHOS`** dentro da Skill Tree (`SkillTreeModalController.cs`). Qualquer outra conta recebe `Acesso negado`.
