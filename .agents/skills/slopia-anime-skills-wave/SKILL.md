---
name: slopia-anime-skills-wave
description: >-
  Use this skill whenever the user asks to create new anime-faithful skills,
  add new characters/individualities, run Wave 2+ content expansions, or
  generate/replace HD 2D anime or pixel-art VFX and summon sprite sheets using
  the local offline generator (default) in Slopia.
---

# Slopia — Fluxo Padrão de Skills Fiéis aos Animes (Onda 2+)

Siga este procedimento completo sempre que adicionar novos personagens, novas ondas ou novas habilidades fiéis a animes no projeto Slopia.

## 1. Pesquisa, Fidelidade & Aprovação Obrigatória do Kit
1. Leia `memory-bank/07-active-context.md` e `docs/28-anime-faithful-choreography-and-hd-vfx.md`.
2. Pesquise cada personagem e técnica solicitada via `search_web` para replicar exatamente fases, tempos, colisões, efeitos visuais, entidades e contrajogos do anime.
   - **Nunca invente nem recorte conjuntos canônicos:** se a técnica possui uma lista fechada conhecida no anime (ex.: as 10 Sombras, roleta de armas, etc.), pesquise **todos** os membros/efeitos reais na internet e inclua o conjunto completo no design.
   - **Sem teto artificial de 4 skills por personagem:** um personagem pode ter **4, 5 ou mais skills** quando o kit icônico exigir (ex.: Domínio + Ativa Passiva Toggle + habilidades centrais).
3. Registre as fichas canônicas exclusivamente em `tools/ApprovalStudio/private-references/` (gitignored).
4. **Classificação Obrigatória do Modo de Ativação de Cada Skill (3 Modos Reais no Motor):**
   - **Ativa Normal (`OnManualCast`):** skill conjurada manualmente na Hotbar / Auto-Combat.
   - **Ativa Passiva / Toggle (`AnimeSustainedToggleSpec`):** liga e desliga manualmente mantendo custo contínuo enquanto ligada (Mana/s progressivo, HP/s progressivo, reserva de HP Máximo ou reserva de Mana Máxima), ex.: Infinito do Gojo, Emperor Time do Kurapika, Roda do Mahoraga. **Não transforme todas as skills em toggle**; em caso de dúvida, pergunte ao usuário.
   - **Passiva Pura / Reativa Permanente (Sem Custo e Sem Desligar):** podem e devem ser criadas skills 100% passivas sempre que for necessário para deixar o kit mais fiel ao anime ou melhor para a jogabilidade — quando no anime a habilidade protege/dispara sozinha sem o personagem precisar ativar ou pagar mana (ex.: **Rika do Yuta** aparecendo automaticamente ao sofrer um ataque e reduzindo `-20%` de dano).
     - **COMO MODELAR CORRETAMENTE NO JSON (OBRIGATÓRIO):** `SpatialSkillDefinition.IsPassiveActivation` é calculado exclusivamente a partir de `composablePieces` (`P01_TriggerAndGate` com `trigger != "OnManualCast"` — ex.: `"OnDamageTaken"`, `"OnHitDealt"`, `"OnKill"`, `"OnLowVitals"`, `"OnStepMoved"`, `"OnParrySuccess"`). **NUNCA** crie apenas campos soltos `isPassiveActivation` no JSON — sempre declare o bloco `composablePieces: [ { kind: "P01_TriggerAndGate", triggerGate: { trigger: "...", maxRecursionDepth: 1 } } ]` com `resourceCost: 0` e sem `sustainedToggle`.
     - Assim que desbloqueada na árvore, fica **sempre ativa permanentemente**, não entra na Hotbar nem na fila de Auto-Combat, não pode ser desligada, bloqueia cast manual e exibe **`Skill Passiva (Ativacao Automatica)`** na Skill Tree. Sempre valide `Assert.True(skill.IsPassiveActivation)` no teste `xUnit`!
   - **Abas Especiais & Barras Dedicadas de Controle de Skill (UI Modular do Cliente):** sempre que uma skill tiver escolhas, coleções ou gerenciamento próprio no anime (ex.: seletor das **10 Sombras** do Megumi com opção Aleatório, lista estilo Battle das **Maldições Capturadas** do Geto ou barra dedicada de **Skills Copiadas** com `Ctrl+1..0` do Yuta), **podem e devem ser criadas abas especiais no `TibiaSidebarWindowManager` ou barras dedicadas no HUD** para melhorar o controle e a fidelidade da skill.
     - **Regra de Visibilidade Condicional:** toda aba especial de skill **só deve existir** (auto-abrir e aparecer no menu de botão direito) enquanto o personagem tiver a skill correspondente desbloqueada, fechando automaticamente caso a perca (ex.: respec ou troca de caminhos).
5. **Regra Inviolável — Zero Atalhos Genéricos (Fidelidade Mecânica Real Acima de Simplificação):**
   - **NUNCA** substitua a mecânica central de um personagem do anime por contadores genéricos, buffs simples (`+% dano`), ou invocações fixas genéricas só para entregar mais rápido.
   - Se a identidade do personagem exige um subsistema próprio de jogo (ex.: **Suguru Geto** capturar monstros reais do mundo, persistir em SQLite, invocar sem limite até morrerem e a IA executar exatamente as skills originais de cada monstro capturado; cópia vitalícia de skills de inimigos + Domínio invocando o acervo copiado; 10 Sombras canônicas com fusão Quimera e Roda de adaptação por assinatura de skill; Zetsu forçado bloqueando casts; sentença condicional no coração), **construa o subsistema real e data-driven** (mesmo que exija migração de SQLite, nova IA, novo pacote de rede ou mais código/peso em runtime).
   - **Checklist de Sinais de Alerta Proibidos (bloqueiam a entrega se aparecerem):**
     - Invocação icônica reaproveitando `OutfitId` genérico de monstro do Tibia em vez de sprite própria;
     - Cópia/roubo de skill que só dá buff de dano em vez de copiar e lançar a skill real;
     - Silêncio/Zetsu ou pacto/sentença que não bloqueia/pune de verdade no servidor;
     - Área/chuva estacionária que persegue o alvo (ou projétil que deveria ser área fixa por X segundos);
     - Invocação com timer curto quando no anime permanece até morrer;
     - Skill com nome canônico apenas reaproveitando passo genérico de outra obra sem o comportamento próprio.
6. **Classificação Obrigatória de Grau & Raridade de Sorteio (Estilo JJK — `data/balance/individuality_grade_weights.json`):**
   - Toda individualidade nova **DEVE** ser classificada em `data/customization/individualities/catalog.json` com seu `grade` (`PowerGrade`) e `rollWeight` correspondente à sua força real, seguindo a escada de feiticeiros de JJK (quanto mais forte, menor o peso e mais rara no sorteio):
     - `Grade4` (`rollWeight: 55.0`) — Grau 4
     - `Grade3` (`rollWeight: 32.0`) — Grau 3
     - `Grade2` (`rollWeight: 18.0`) — Grau 2
     - `Grade1` (`rollWeight: 9.0`) — Grau 1
     - `SemiSpecial` (`rollWeight: 4.0`) — Semi-Grau Especial
     - `SpecialGrade` (`rollWeight: 1.5`) — Grau Especial
     - `Anomaly` (`rollWeight: 0.0001`, `fixedRollChance: 0.0001`) — Acima do Grau Especial (**0,01% exato por personagem**, reservado exclusivamente para classes transcendentes absolutas como o Arconte da Origem).
   - O sorteio de personagens em `SixPathTreeEngine.RollIndividualitiesForCharacter` usa automaticamente essa tabela de raridade; jamais coloque `rollWeight: 1` genérico ou sorteio uniforme.
7. **Portão Obrigatório de Aprovação ANTES de Codificar:**
   - Antes de alterar código, catálogo ou gerar VFX, apresente ao usuário uma tabela concisa por personagem listando **todas as skills propostas, a mecânica exata 20 Hz de cada uma, quais são Toggle ou Passiva Pura, se há Domínio (e se é Barreira Fechada ou Barreira Aberta `IsOpenBarrier`), se alguma skill exige aba especial ou barra dedicada no HUD, quais sinergias com os 24 atributos terão, se há persistência/SQLite e quais sprites únicas de invocações serão criadas**.
   - **Aguarde a aprovação explícita do usuário** (ou os ajustes solicitados) antes de iniciar a implementação.

## 1.5. Integração Obrigatória com os 24 Atributos, Domínios, Invocações & Balanceamento
Toda skill nova já deve nascer integrada aos subsistemas modernos do motor (evitando retrabalho posterior):
1. **Checklist dos 24 Atributos (`AuthoritativeWorldLoop.SixPathTree.cs` — Zero Hardcode):**
   - **Buffs, Formas, Domínios, Barreiras, Furtividade e Escudos:** sempre usar `ComputeBuffTicks(actor, rawTicks)`, `ApplyBuffPotencyToHaste` e `GetEffectiveStatusPotencyBonus(actor)`.
   - **Debuffs, Stuns, Zetsu, Marcas, Lentidão e Exaustão pós-forma:** sempre usar `ComputeDebuffTicks(caster, target, rawTicks)`, `ApplyDebuffPotencyToSlow` e `ApplyAnimeStun(target, durationMs, caster)` (sempre passando `caster`).
   - **Qualquer Área de Efeito (Domínio, AoE, Orbe, Vórtice, Feixe, Isca, Golpe de Invocação):** usar `ScaleAreaRadius(...)`, `ScaleAreaVfxTiles(...)` e `ExpandAoETilesByAreaBonus(...)` para que tanto a hitbox quanto o VFX escalem juntos respeitando os tetos seguros.
   - **Qualquer RNG (Sorteios, Roletas, Cópias Aleatórias, Cartas Extras, Procs):** integrar `GetEffectiveLuckBonus(actor)` com retornos assintóticos seguros (nunca banalizar em `100%`).
   - **Velocidade, Crítico, Esquiva e Penetração:** integrar `GetEffectiveAttackSpeedBonus`, `GetEffectiveCritChance`, `GetEffectiveCritDamageBonus`, `GetEffectiveEvasionChance` e `GetEffectiveDefensePenetration`.
2. **Padrão "Zero-Drift" para Formas, Toggles e Zonas:**
   - **Nunca** somar/subtrair bônus temporários diretamente em campos permanentes do `LiveActorState` ao ativar formas/toggles/zonas (ex.: Kanmuru, Emperor Time, Forma Adulta, Zona). Sempre calcular nos getters `GetEffective*` e emitir `EmitCharacterAttributesSync(actor, outbox)` ao ligar/desligar, garantindo zero drift ao expirar e visualização ao vivo na aba `ATRIB [P]`.
3. **Domínios — Barreira Fechada vs Barreira Aberta (`IsOpenBarrier`):**
   - **Barreira Fechada (`IsOpenBarrier = false`, padrão):** bloqueia cruzar o perímetro a pé (entrada/saída) em `_animeDomains` e `_activeDomains`; raio máximo `12 SQMs`.
   - **Barreira Aberta (`IsOpenBarrier = true`, fiel a domínios sem barreira como Santuário do Sukuna):** **jamais** impede entrada/saída de ninguém (`_animeDomains` e `_activeDomains`), mas escala `+25%` mais rápido com `Área de Efeito` até o teto de `14 SQMs`.
4. **Skills de Dupla Ação / Canalização Dinâmica & `PowerIndex`:**
   - Quando uma skill tiver comportamento condicional (ex.: canalização de `3s` ao liberar reserva e `0s` instantâneo ao recolher, ou `0s` CD real), declarar o `castTimeMs` real no JSON e evitar efeitos *dummy* (como `ShieldBarrier` desnecessário) que inflam o `PowerIndexCalculator` no `ApprovalStudio`, implementando a condição limpa em `TryBeginAnimeCastChannel` e `HandleUseSkillIntent`.
5. **Invocações, Auto-Combat & Balanceamento de `Reset de Skill`:**
   - Invocações devem usar seleção inteligente de skills na IA, passagem livre para o dono (`AreEntitiesPassThrough`, nunca dando body-block no conjurador), zero fogo amigo e herança automática de `SummonPower`/`SummonDuration` (nunca alterando invocações permanentes `ulong.MaxValue`).
   - Novas skills de cura, purificação, buff ou toggle devem ser compatíveis com o Auto-Combat inteligente e respeitar o escalonamento de `SkillResetChance` por cooldown (`<15s: 100%`, `15–30s: 65%`, `>30s: 40%`, máx. 2 consecutivos, nunca em toggles/passivas/0s CD).

## 2. Geração de VFX 2D HD / HD Pixel Art & Sprites Únicas de Invocações (Gerador Local Padrão)
1. **Regra Padrão de Geração de Sprites no Projeto:**
   - **TODA geração de sprites** (VFX de skills em `data/sprites/vfx/`, sprites base e animações 4 frames de invocações/criaturas em `data/sprites/summons/` e `data/sprites/creatures/`, itens, etc.) deve usar **por padrão o Gerador Local Offline em `tools/local-image-gen/generate_slopia_local.py` (ComfyUI + Qwen-Image-Edit-2511 Q4_K_M + Lightning 8-steps LoRA na GPU local — zero tokens, sem cota)**.
   - **Exceções somente sob pedido explícito do usuário:** ferramentas em nuvem (como o subagente `image-generator` / Nano Banana) **NÃO** devem ser acionadas por padrão; use-as apenas quando o usuário solicitar explicitamente.
2. **VFX de Skills (`data/sprites/vfx/`) + Sprites Únicas de Invocações (`data/sprites/summons/outfit_90xx.png` / `92xx.png`):**
   - Toda skill deve ter VFX próprio fiel ao anime/classe (em 2D HD estilo anime ou HD Pixel Art quando especificado).
   - **Toda invocação icônica** (shikigami, guardião, quimera, clone especial, criatura colossal, etc.) deve ter:
     - **sprite própria** em `data/sprites/summons/outfit_XXXX.png`,
     - **animação de andar 4 frames** em `data/sprites/summons/outfit_XXXX_walk.png` (2×2 `chroma_green` via gerador local usando a sprite base como referência `image1`), e
     - **VFX próprio e exclusivo de ataque** em `data/sprites/vfx/` (nunca reutilizar VFX de ataque de outro personagem ou sprite genérica de monstro do Tibia).
3. **Regras dos prompts de sprite sheet (Gerador Local ComfyUI):**
   - `additive_black` (VFX luminosos): fundo preto puro `#000000`, grade `2x2` sem linhas/bordas/texto/personagens, margem preta generosa em cada quadrante.
   - `chroma_green` (núcleos negros/estruturas opacas/pilares escuros **e todas as sprites de invocações/criaturas**): fundo verde chroma-key plano `#00FF00` sem sombras/gradientes.
   - Centerpieces/domínios/pilares verticais/criaturas base: quadro único (`1x1`).
   - Sempre registrar novos itens em `tools/vfx-pipeline/nano_banana_queue.json` (fila central de geração local) e rodar `tools\local-image-gen\.venv\Scripts\python.exe tools\local-image-gen\generate_slopia_local.py --category <categoria>` (fora do sandbox apenas se o servidor local precisar abrir porta HTTP `127.0.0.1:8188`).
4. Adicione os novos assets em `tools/vfx-pipeline/process_vfx_sheets.ps1` (VFX), `tools/vfx-pipeline/generate_archon_assets.ps1` (Arconte) e/ou `tools/vfx-pipeline/generate_summon_sprites.ps1` (invocações) e execute os scripts correspondentes para gerar os PNGs RGBA 32-bit finais e atualizar o `vfx_manifest.json`.
5. Audite visualmente os PNGs gerados em `data/sprites/vfx/` e `data/sprites/summons/` com `read_file` para confirmar transparência limpa, fidelidade visual e centralização.

## 3. Catálogo, Coreografia 20 Hz & Anti-IP + Overlay Local
1. Modele cada skill em `data/skills/` usando `SkillChoreographySpec` (canalização `castTimeMs`, orbes móveis, vórtices, wall-slam, domínios, tethers, hitstop, inversão cromática, etc.). Se algum novo comportamento canônico não existir no motor, implemente a primitiva genérica (nunca hardcoded por personagem) em `AuthoritativeWorldLoop.AnimeChoreography.cs` / `AuthoritativeWorldLoop.Wave2AnimeSystems.cs` (ou arquivo modular equivalente).
2. Integre as novas Individualidades/Variantes na Skill Tree (`data/customization/individualities/`) respeitando `Skill -> Melhoria Tier-1 -> Sub-melhoria Tier-2` e pontes semânticas.
3. **Separação Estrita Anti-IP:**
   - Em `data/i18n/pt-BR.json`, JSONs públicos, código C# e testes: use **apenas nomes/termos adaptados** (`IpLeaks = 0`).
   - Adicione os nomes originais dos animes e falas icônicas **somente** em `data/i18n/pt-BR.local.json` (ignorado pelo `.gitignore`, carregado em memória pelo `GlossaryCatalog`).

## 4. Validação Obrigatória, Testes Comportamentais & Versionamento
1. **Testes `xUnit` Comportamentais (Não Apenas Smoke Tests):**
   - Cada nova mecânica canônica deve ter teste `xUnit` validando **a regra real do anime** (ex.: monstro capturado soltando a própria skill sem fogo amigo e sumindo do acervo ao morrer; alvo sob Zetsu bloqueado ao tentar castar; tempestade estacionária permanecendo fixa após o alvo sair do tile; Roda reduzindo dano especificamente do mesmo ataque em `30%→60%→85%→100%`; Domínio sorteando skills do cofre vitalício), **sinergia ao vivo com os 24 atributos em `BuildAttributesSyncPacket`**, **comportamento de perímetro em Domínios (fechado bloqueando vs aberto permitindo entrada/saída)**, **`Assert.True(skill.IsPassiveActivation)`** em passivas puras e existência de todas as sprites únicas e VFX.
2. Build Release no Windows sandbox:
   `dotnet build Slopia.sln -c Release --no-restore -p:UseSharedCompilation=false -nr:false -m:1`
3. Validação e empacotamento `.pak`:
   `dotnet run --project tools\ApprovalStudio -c Release --no-build -- validate data`
   `dotnet run --project tools\ApprovalStudio -c Release --no-build -- pack data data\bundles\world_v1.pak`
4. Suíte `xUnit` via `vstest`:
   `dotnet vstest tests\Slopia.Tests\bin\Release\net10.0\Slopia.Tests.dll`
5. Self-checks de runtime:
   `dotnet run --project src\Slopia.Client -c Release --no-build -- --verify-assets`
   `dotnet run --project src\Slopia.Server -c Release --no-build -- --self-check`
6. Confirme que `data/i18n/pt-BR.local.json` continua ignorado (`git check-ignore`), atualize `memory-bank/07-active-context.md` e `docs/28-anime-faithful-choreography-and-hd-vfx.md`, faça `git commit` semântico e `git push`.
