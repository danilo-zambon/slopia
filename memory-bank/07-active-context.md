# 07 — Contexto Ativo (Estado Atual do Projeto)

> **Fase Atual:** **Todas as Fases (0–5) Concluídas — Slopia v1.0 Completo**  
> **Última atualização:** 2026-12-12

## 1. Marcos Concluídos
- **Fase 0 (`6993d1a`):** Memory Bank (`00`–`07`), `AGENTS.md`, `.gitignore` e decisões estruturais.
- **Fase 1 (`2470bd9`):** Vertical Slice jogável (Servidor 20 Hz + WebSockets + SQLite WAL + SadConsole + BTA cooperativo).
- **Fase 2 (`d2b2db0`):** Núcleo RPG completo (8 classes base PT-BR, Classe Dupla, 9 slots de equipamento, raridades, Effect DSL v1 + status FF7, Overworld multi-bioma `96×54`).
- **Fase 3 (`a0af6c6`):** Camada de IA Local completa (prompts em 6 camadas `data/ai-prompts/00..05`, `PromptRegistry` anti-injection, `PowerBudgetValidator`, `OpenAiCompatibleLlmClient`, `AiJobDispatcher` + `AiWorkerHostedService`, `[R] Identificar Item`, Bestiário Evolutivo, `ai_item_pool`, Skill Trees T2–T5).
- **Fase 4 (`2364e61`):** Mundo Vivo, NPCs Reativos, Economia Determinística, World Director, Chat Segmentado, Party, Troca Segura em 2 Etapas (ACID) e PvP Estilo Tibia (Duelos + PvP Aberto com Combat Lock `30s`, Amuleto de Proteção e `Corpse Container` transacional).
- **Fase 5 (`e0f620a`):** Masmorras Temáticas, Raids Endgame & Empacotamento Cross-Platform:
  - **Masmorras Temáticas Instanciadas (`DungeonInstanceGenerator.cs`, `WorldSimulation.Instances.cs`):** 10 faixas de 10 em 10 níveis (`Lv 1-10` .. `Lv 91-100`) com salas, corredores, baú de tesouro (`$`), armadilhas com esquiva por DEX/LCK (`!`), portal de saída (`O`), isolamento AOI por instância, escala dinâmica para solo/Party e limpeza automática após inatividade.
  - **Sistema de Raids Endgame (`Phase5Models.cs`, `BtaEngine.cs`):** 4 Raids (`Cidadela das Cinzas Lv.40`, `Abismo do Crono-Arquivista Lv.60`, `Santuario do Eclipse Eterno Lv.80`, `Trono do Devorador de Mundos Lv.100`) para 4–8+ jogadores simultâneos com **Threat/Aggro** focado no líder de ameaça, **3 fases de Boss** com narração ASCII, **Telegraphs `[CONJURANDO: ...]`**, mecânica de **Interrupção (`[0]` `BattleActionType.Interrupt` + Stun/Silence/AtbShift)** e drops **Míticos** exclusivos (`CreateMythicRaidDrop`).
  - **Persistência SQLite WAL v5 (`WorldDatabase.cs`):** Nova tabela `raid_progress` e transação atômica `RecordRaidClearAtomic` (loot Mítico + XP + ouro + clears/melhor tempo).
  - **Cliente SadConsole (`SlopiaRootScreen.cs`, `SlopiaRootScreen.Phase5.cs`):** Renderização de instâncias (`=`, `$`, `!`, `O`), overlay `[M] Masmorras & Raids`, cabeçalho de Fase/Aggro e barra piscante de Telegraph + atalho `[0] Interromper` no BTA.
  - **Balanceamento, Carga & Empacotamento:** `data/balance/progression.json`, auditoria automatizada Lv 1–100, teste de carga com 20 jogadores simultâneos + IA assíncrona sob 20 Hz, scripts `scripts/publish.ps1` (Windows) e `scripts/publish.sh` (Linux) e `README.md` completo.
  - **Qualidade:** **41/41 testes xUnit aprovados** (**0 avisos, 0 erros** no build `Release` de `Slopia.sln`).
- **Polimento Visual & UX v1.1–v1.2 (Caves of Qud 4K + Loop Hero Combate + Auto-Battle + Mouse + Fila de 3 Ações):**
  - **Escala 4K & Tela Cheia (`Program.cs`, `SlopiaRootScreen.cs`):** Janela padrão em escala **`2×` (`1600×1408` px)** com sprites Qud `32×32`, suporte a `--scale 1|2|3`, janela redimensionável (`WindowResizeOptions.Fit`) e atalho **`[F11]` / botão Tela Cheia** para preencher monitores 4K com nitidez pixel-perfect.
  - **Gráficos Estilo Caves of Qud (`QudTilesetFactory.cs`, `QudTheme.cs`, `AsciiUiHelpers.cs`):** Atlas procedural pixel-art `16×16` (53 sprites com 3 níveis de sombreamento + efeitos de combate/partículas), ondas de água defasadas, partículas ambientes por bioma, molduras CP437 ornamentadas (`╔══╡ TÍTULO ╞══╗`) e alternância `[V]` Qud 16px / ASCII.
  - **Animação de Combate Estilo Loop Hero (`CombatAnimator.cs`, `BattleVisualEventDto`):** Palco animado lateral (`32×11` sprites Qud) com aliados à esquerda vs inimigos à direita, respiração idle, investida (lunge) ao atacar, cortes/bolas de fogo/raios arcanos/curas/escudos, hit-flash com recuo, screen-shake em críticos e números flutuantes nítidos em camada dedicada.
  - **Auto-Battle (`AutoBattlePlanner.cs`, desligado por padrão):** Botão `[A] Auto: OFF/ON` na arena; quando ativado, interrompe Telegraphs com prioridade máxima, defende/cura com HP baixo, usa skills inteligentes e nunca sobrescreve ações manuais na fila.
  - **Interface 100% Utilizável com Mouse (`SlopiaRootScreen.Mouse.cs`):** Clique/segure no mapa para mover, clique em entidades/alvos no palco Loop Hero, clique direito interage, tooltips ao passar o mouse, scroll nas listas e botões clicáveis em todos os painéis.
  - **Fila de Combate BTA de 3 Ações (`BtaEngine.cs`, `BattleModels.cs`):** `MaxQueuedActions = 3` com 3 cartões visuais `[1:...] [2:...] [3:...]`, feedback otimista + sincronização autoritativa, fallback de compatibilidade, limpeza `[Backspace]`/`[Limpar]` e prioridade tática de `Interrupt`.
- **Skill Tree Ramificada v1.4 (200 Nós + Animações Próprias por Habilidade + Revisão 100% PT-BR):**
  - **Árvore Ramificada de 200 Nós (`MassiveSkillTreeBuilder.cs`, `ClassModels.cs`):** Exatos **200 nós únicos** (`100` por classe × `2` árvores) com **topologia não linear** (Raiz Central que bifurca lateralmente, pontes cruzadas entre caminhos adjacentes e portais de convergência multi-pais com desbloqueio por qualquer pai conectado). **100% original do universo Slopia** (zero nomes externos de animes ou jogos).
  - **Variedade Completa + Ordenação por Força + Anomalias Raras (`EffectDsl.cs`, `BtaEngine.cs`):** 5 caminhos temáticos (**Fúria & Lâmina**, **Luz & Cura**, **Domínio & Tempo**, **Invocação & Forma**, **Devorador & Sombra**) cobrindo curas, **Invocações reais (`EffectOp.Summon`)** que lutam/curam na arena, **Transformações reais (`EffectOp.Transform`)** com bônus de poder/escudo/aura, **Execuções (`EffectOp.Execute`)**, **Roubo de Técnica (`EffectOp.StealSkill`)**, buffs e maldições. Todos os nós são organizados estritamente por `PowerRating` (mais fraco → mais forte), com chance rara (**~2,5% por personagem**) de despertar habilidades **Anomalia Proibida** (`IsRareAnomaly`) extremamente fortes e únicas.
  - **Animações Próprias no Combate & Mira Corrigida (`QudTilesetFactory.cs`, `CombatAnimator.cs`):** +10 sprites pixel-art `16×16` (`FxLightning`, `FxMeteor`, `FxDomainRing`, `FxSummonCircle`, `FxTransformBurst`, `FxDevourVortex`, `FxCurseSkull`, `FxChronoClock`, `FxAnomalyStar`, `SummonAlly`) com sequências coreografadas para cada tipo de habilidade, além da correção do alinhamento da seleção de inimigo (destaque dourado + colchetes `> <` diretamente **sobre o próprio sprite** do alvo, nunca no slot de cima).
  - **Revisão 100% PT-BR (`PtBrLabels.cs`, `SlopiaRootScreen*.cs`):** Eliminados termos em inglês da interface e combate (`OnKill` → `Ao Abater`, `OnHit` → `Ao Acertar`, `Lifesteal` → `Roubo de Vida`, `Haste` → `Aceleração`, `Stop` → `Paralisia Temporal`, `SingleEnemy`/`AllEnemies` → `1 Inimigo`/`Todos Inimigos`, `Auto:OFF/ON` → `Auto:DES/LIG`, `Boss` → `Chefe`, `Aggro` → `Ameaça`, `Lock` → `Trava`, etc.).

## 2. Variáveis de Ambiente do Servidor (IA Local)
- `SLOPIA_PORT` (`5050` padrão)
- `SLOPIA_DB_PATH` (`worlds/default/slopia.db` padrão)
- `SLOPIA_AI_ENABLED` (`true` padrão | `false` força modo fallback)
- `SLOPIA_AI_URL` (`http://127.0.0.1:11434` padrão — Ollama ou `llama.cpp server`)
- `SLOPIA_AI_MODEL` (`qwen2.5:14b` padrão — ideal para RTX 5060 Ti 16 GB)
- `SLOPIA_AI_TIMEOUT` (`30` segundos padrão)

## 3. Ideias Opcionais Pós-v1.0 (Backlog Futuro)
- Publicar binários assinados / releases CI (GitHub Actions) para `win-x64` e `linux-x64`.
- Streaming token-a-token via SSE na janela ASCII de diálogo com NPCs.
- Sistema de Guildas, Banco Seguro na Vila (para guardar ouro/itens antes da Fronteira PvP) e Ranking de Melhor Tempo em Raids (`/ranking`).
