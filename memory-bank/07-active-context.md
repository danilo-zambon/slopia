# 07 — Contexto Ativo (Estado Atual do Projeto)

> **Fase Atual:** Fase 4 Concluída → Pronto para Iniciar **Fase 5 (Masmorras Temáticas Instanciadas, Raids Endgame & Empacotamento Cross-Platform)**  
> **Última atualização:** 2026-12-12

## 1. O Que Foi Concluído Recentemente
- **Fase 0 (`6993d1a`):** Memory Bank (`00`–`07`), `AGENTS.md`, `.gitignore` e decisões estruturais.
- **Fase 1 (`2470bd9`):** Vertical Slice jogável (Servidor 20 Hz + WebSockets + SQLite WAL + SadConsole + BTA cooperativo).
- **Fase 2 (`d2b2db0`):** Núcleo RPG completo (8 classes base PT-BR, Classe Dupla, 9 slots de equipamento, raridades, Effect DSL v1 + status FF7, Overworld multi-bioma `96×54`).
- **Fase 3 (`a0af6c6`):** Camada de IA Local completa (prompts em 6 camadas `data/ai-prompts/00..05`, `PromptRegistry` anti-injection, `PowerBudgetValidator`, `OpenAiCompatibleLlmClient`, `AiJobDispatcher` + `AiWorkerHostedService`, `[R] Identificar Item`, Bestiário Evolutivo, `ai_item_pool`, Skill Trees T2–T5).
- **Fase 4 (`2364e61`):** Mundo Vivo, NPCs Reativos, Economia Determinística, Social & PvP Estilo Tibia:
  - **Sistemas Sociais (`WorldSimulation.Social.cs`):** Chat segmentado (`Global`, `Local`, `Party`, `Whisper` + comandos `/g /l /p /w /party /duel /trade /pvp /evento`), sistema de **Party** (até 5 membros, bônus de `+10%` XP co-op, proteção contra fogo amigo em PvP) e **Troca Segura em 2 Etapas** (`Lock` + `Confirm`, auto-reset em edições anti-golpe e commit via `ExecuteAtomicTrade` no SQLite).
  - **PvP Estilo Tibia (`WorldSimulation.Pvp.cs`, `data/balance/pvp.json`):**
    - **Duelos Consensuais:** Combate BTA competitivo sem perda de itens ou ouro;
    - **Zonas de PvP Aberto (`Fronteira PvP`):** **Combat Lock (`30s`)** anti-logout (personagem permanece vulnerável no mundo ao desconectar até o timer encerrar), **drop parcial** (`50%` inventário, `30%` ouro, `10%` por slot equipado) em `Corpse Container` (`%`) saqueável com janela prioritária de `15s` para o vencedor (`ExecuteAtomicPvpDeathCorpse` + `ExecuteAtomicLootCorpse`), e **Amuleto de Proteção** (*Amulet of Loss* consumido na morte salvando 100% dos equipamentos).
  - **NPCs Reativos & Economia Determinística (`WorldNpcCatalog.cs`, `WorldSimulation.NpcEconomy.cs`, `EconomyEngine.cs`):**
    - 4 NPCs na Vila Segura (`Aldo`, `Bram`, `Capita Valeria`, `Sabia Lyra`) com memória/reputação (`-100..+100`) persistidas em `npc_memories`, diálogo IA assíncrono (`NpcDialogueJob` Prioridade Alta fora do tick loop de 20 Hz) + whitelist estrita de ações (`open_shop`, `small_discount`, `offer_quest`, `join_party_assist`, `refuse_service`, `turn_hostile`), missões dinâmicas, consumíveis (`UseItemIntent`) e auxílio da Guarda em batalha BTA.
    - Motor econômico 100% determinístico (`Preço = Base * OfertaDemanda * EventoRegional * Reputacao * PechinchaLimitada(-10%)`) com `economy_ledger` transacional e invariante `Venda < Compra` (zero arbitragem).
  - **World Director (`WorldSimulation.Director.cs`):** Eventos de mapa *Invasão de Cidade*, *Queda de Meteoro* e *NPC em Perigo* alterando spawns, preços locais (`+35%` na invasão / `-20%` desconto de Defensor), reputação e loot Raro+ garantido.
  - **Persistência SQLite WAL v4 (`WorldDatabase.cs`):** Auto-migração de `players.gold` + tabelas `npc_memories`, `economy_ledger`, `corpses`, `world_state` e transações ACID para trocas, lojas e PvP.
  - **Cliente ASCII SadConsole (`SlopiaRootScreen.cs`, `SlopiaRootScreen.Phase4.cs`):** Renderização de NPCs (`M/F/G/Q/!`), Corpses (`%`), banners de Eventos Mundiais, HUD com Ouro/Combat Lock/Party, overlays `[E]` NPC/Loja/IA, `[P]` Social/Party/PvP, `[T]` Troca Segura 2 Etapas, arena BTA PvP bilateral e chat segmentado (`[TAB]` troca canal).
  - **Qualidade:** **26/26 testes xUnit aprovados** em `0,28s` (**0 avisos, 0 erros** no build completo de `Slopia.sln`).

## 2. Variáveis de Ambiente do Servidor (IA Local)
- `SLOPIA_AI_ENABLED` (`true` padrão | `false` força modo fallback)
- `SLOPIA_AI_URL` (`http://127.0.0.1:11434` padrão — Ollama ou `llama.cpp server`)
- `SLOPIA_AI_MODEL` (`qwen2.5:14b` padrão — ideal para RTX 5060 Ti 16 GB)
- `SLOPIA_AI_TIMEOUT` (`30` segundos padrão)

## 3. Próximos Passos Imediatos (Fase 5 — Masmorras Temáticas, Raids & Empacotamento Cross-Platform)
1. **Masmorras Temáticas Instanciadas:** Entrada pelos portais `O` do mapa, faixas de 10 em 10 níveis (`1-10`..`91-100`), layout procedural (salas/corredores/tesouro/Boss), suporte solo e Party.
2. **Sistema de Raids (4–8+ jogadores):** Threat/Aggro avançado, múltiplas fases de Boss com transições ASCII, telegraphs no BTA (`[CONJURANDO: ...]`) com mecânicas de interrupção e drops **Míticos** + persistência em `raid_progress`.
3. **Balanceamento & Carga (Lv 1–100):** Testes de estresse do tick loop 20 Hz + fila de IA e validação da curva de progressão.
4. **Empacotamento Cross-Platform:** Scripts/guias `dotnet publish` para Windows (`win-x64`) e Linux (`linux-x64`).
