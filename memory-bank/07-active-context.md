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
  - **Qualidade:** **31/31 testes xUnit aprovados** em `0,25s` (**0 avisos, 0 erros** no build `Release` de `Slopia.sln`).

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
