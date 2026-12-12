# 07 — Contexto Ativo (Estado Atual do Projeto)

> **Fase Atual:** Fase 3 Concluída → Pronto para Iniciar **Fase 4 (Mundo Vivo: NPCs Reativos, Economia Determinística, Eventos de Mapa, Troca Segura, Party e PvP Estilo Tibia)**  
> **Última atualização:** 2026-12-12

## 1. O Que Foi Concluído Recentemente
- **Fase 0 (`6993d1a`):** Memory Bank (`00`–`07`), `AGENTS.md`, `.gitignore` e decisões estruturais.
- **Fase 1 (`2470bd9`):** Vertical Slice jogável (Servidor 20 Hz + WebSockets + SQLite WAL + SadConsole + BTA cooperativo).
- **Fase 2 (`d2b2db0`):** Núcleo RPG completo (8 classes base PT-BR, Classe Dupla, 9 slots de equipamento, raridades, Effect DSL v1 + status FF7, Overworld multi-bioma `96×54`).
- **Fase 3 (`a0af6c6`):** Camada de IA Local completa:
  - **Sistema de Prompts em 6 Camadas (`data/ai-prompts/`):** `00-system-core`, `01-effect-dsl-spec`, `02-skill-tree-contract`, `03-item-effect-contract`, `04-monster-skill-contract`, `05-npc-dialogue-contract` + `PromptRegistry` com sanitização anti-prompt-injection (`<player_utterance>`).
  - **Power Budget Gate (`PowerBudgetValidator`):** Calcula `PowerScore`, limita parâmetros individuais, normaliza multiplicadores, remove efeitos excedentes/AoE em nível baixo e garante que nenhuma skill gerada por LLM quebre o balanceamento.
  - **Runtime Local (`OpenAiCompatibleLlmClient` + `LocalAiContentService`):** Conecta a `Ollama` / `llama.cpp` (`http://127.0.0.1:11434`, baseline `qwen2.5:14b` para RTX 5060 Ti 16 GB) com retry e fallback determinístico automático se o Ollama estiver offline.
  - **Fila Assíncrona Priorizada (`AiJobDispatcher` + `AiWorkerHostedService`):** Processa jobs fora do tick loop de 20 Hz:
    - **Prioridade Alta:** `[R] Identificar Item` para relíquias Épicas/Lendárias seladas;
    - **Prioridade Média:** Skill Trees por Tier (`T2..T5` pré-gerados nos níveis `16, 36, 56, 76`) e **Bestiário Evolutivo** (`bestiary_templates`);
    - **Prioridade Baixa:** Reabastecimento do pool pré-gerado de itens (`ai_item_pool`).
  - **Persistência SQLite WAL v3:** Novas tabelas `bestiary_templates`, `ai_item_pool` e `player_skill_trees`, expostas também no `/health`.
  - **Qualidade:** **16/16 testes xUnit aprovados** em `0,71s` (**0 avisos, 0 erros**).

## 2. Variáveis de Ambiente do Servidor (IA Local)
- `SLOPIA_AI_ENABLED` (`true` padrão | `false` força modo fallback)
- `SLOPIA_AI_URL` (`http://127.0.0.1:11434` padrão — Ollama ou `llama.cpp server`)
- `SLOPIA_AI_MODEL` (`qwen2.5:14b` padrão — ideal para RTX 5060 Ti 16 GB)
- `SLOPIA_AI_TIMEOUT` (`30` segundos padrão)

## 3. Próximos Passos Imediatos (Fase 4 — Mundo Vivo, NPCs, Economia, Social & PvP Tibia)
1. **Sistemas Sociais:** Chat segmentado (Local/Party/Global/Whisper), sistema de **Party** (grupo) e **Troca Segura em 2 Etapas** (transação atômica SQLite).
2. **PvP Estilo Tibia:** Duelos consensuais (sem perda) + **Zonas de PvP Aberto** com **Combat Lock (`30s`)** e **drop parcial de itens ao morrer** em `Corpse Container` saqueável no mapa (transação atômica SQLite).
3. **NPCs Reativos + Economia Viva:**
   - NPCs posicionados na Vila Segura (Mercador, Ferreiro/Identificador, Capitão da Guarda, Guia de Missões) com memória e reputação por jogador (`-100..+100`) usando `GenerateNpcReplyAsync` + whitelist estrita de ações permitidas.
   - Motor econômico determinístico (`Preço = Base * OfertaDemanda * EventoRegional * Reputação`) + compra/venda transacional.
4. **World Director (Eventos de Mapa):** *Invasão de Cidade*, *Queda de Meteoro* e *NPC em Perigo* alterando spawns, preços locais e recompensas em tempo real!
