# 05 — Roadmap de Desenvolvimento

> **Estratégia:** Vertical Slice incremental — cada fase entrega um marco executável e testável de ponta a ponta antes de empilhar a próxima camada.  
> **Última atualização:** 2026-12-12

```mermaid
flowchart LR
    F0["Fase 0: Fundacao & Memory Bank"] --> F1["Fase 1: Vertical Slice (Rede + ASCII + BTA)"]
    F1 --> F2["Fase 2: Nucleo RPG (FF7, Equip, Classes, Procedural)"]
    F2 --> F3["Fase 3: Motor IA Local (DSL, Skill Trees, Itens, Monstros)"]
    F3 --> F4["Fase 4: Mundo Vivo (NPCs, Economia, Eventos, Social/PvP)"]
    F4 --> F5["Fase 5: Endgame (Masmorras Tematicas, Raids, Release)"]
```

---

## Fase 0 — Fundação & Memory Bank *(Concluída)*
- [x] Definir arquitetura geral, estratégia de IA local, game design e melhorias.
- [x] Criar estrutura completa do `memory-bank/` e `AGENTS.md`.
- [x] Fechar as 5 decisões técnicas/design em [`07-active-context.md`](./07-active-context.md) (`C# / .NET`, `SadConsole`, `RTX 5060 Ti 16 GB`, `PvP Duelos + Zonas Abertas com drop parcial`, `PT-BR`).
- [x] Inicializar solução `Slopia.sln` (`Slopia.Core`, `Slopia.Server`, `Slopia.Client`, `Slopia.AI`, `Slopia.Tests`) e pasta `data/`.

## Fase 1 — Vertical Slice Jogável (Multiplayer + ASCII + BTA) *(Concluída)*
**Critério de Pronto:** Rodar `slopia-server` e conectar **2 instâncias** de `slopia-client` (Windows/Linux) no mesmo mapa ASCII, ver um ao outro andar, iniciar combate contra um monstro e o 2º jogador entrar na batalha visível para ajudar usando BTA em tempo real.
- [x] Tick loop autoritativo de 20 Hz no servidor + persistência SQLite (WAL) inicial.
- [x] Protocolo de rede cliente ↔ servidor (`WebSockets` + JSON polimórfico) com snapshots periódicos.
- [x] Cliente ASCII funcional em `SadConsole` (MonoGame DesktopGL) com telas de conexão, mapa/exploração, HUD FF7, chat e combate BTA com atalhos rápidos.
- [x] Motor BTA base (`0..1000`, `DEX`, `Atacar`, `Defender`, `Fugir`, anti-AFK, pré-seleção de ação e entrada em batalha em andamento) + testes `xUnit`.

## Fase 2 — Núcleo RPG (FF7 + Classes Duplas + Equipamentos + Mapa Procedural) *(Concluída)*
**Critério de Pronto:** Criar personagem com 15 pontos aleatórios + Classe de Nascença (aleatória) + Classe Especializada (escolhida), evoluir de nível ganhando pontos de stat/skill, equipar itens nos 9 slots e explorar overworld procedural com biomas.
- [x] Fórmulas completas de stats primários e derivados FF7 + testes unitários (Lv 1–100) + alocação manual de pontos (`[C]`).
- [x] Catálogo data-driven de 8 classes base em `data/classes/classes.json` (PT-BR) com lore, afinidades, restrições temáticas e árvores iniciais.
- [x] Sistema de 9 slots de equipamento (incluindo lógica 1H/2H/Escudo/Dual-Wield + 2 anéis), raridades (`Comum` a `Mítico`) e drops procedurais em combate (`[I]`).
- [x] Gerador procedural de Overworld multi-bioma (`96×54`: Vila Segura, Planícies, Floresta, Pântano, Deserto, Fronteira PvP, 3 Portais de Masmorra) com câmera no cliente SadConsole.
- [x] Executor determinístico da **Effect DSL v1** no `BtaEngine` (todas as 11 operações atômicas, status FF7 e passivas reativas) + casting direto em combate (`[4]..[9]`).

## Fase 3 — Camada de IA Local (Prompts + Power Budget + Geração Controlada) *(Concluída)*
**Critério de Pronto:** Servidor conectado ao `Ollama` / `llama.cpp` local gerando Skill Trees por Tier, monstros no Bestiário e efeitos de itens raros+ sem travar o tick loop de 20 Hz e sempre passando pelo Power Budget Gate.
- [x] Cliente HTTP para API local compatível com OpenAI (`/v1/chat/completions` + JSON mode) em `Slopia.AI` (`OpenAiCompatibleLlmClient`).
- [x] Sistema de prompts em 6 camadas (`data/ai-prompts/00..05`) + `PromptRegistry` com sanitização anti-prompt-injection.
- [x] `PowerBudgetValidator` / Power Budget Gate (clamping, remoção de efeitos excedentes, redução de AoE, retry + fallback procedural).
- [x] Fila assíncrona priorizada (`AiJobDispatcher` + `AiWorkerHostedService`) + Pool pré-gerado de itens (`ai_item_pool`) + mecânica **`[R] Identificar Item`** para relíquias Épicas/Lendárias.
- [x] Geração de Skill Trees por Tier (`T2..T5` pré-gerados em background nos níveis `16, 36, 56, 76` e persistidos em `player_skill_trees`).
- [x] Bestiário Evolutivo do mundo (`bestiary_templates`) salvando skills de IA por espécie/bioma/faixa de nível no SQLite.

## Fase 4 — Mundo Vivo, NPCs, Economia e Social *(Concluída)*
**Critério de Pronto:** Jogadores conversam com NPCs reativos (com fila assíncrona de diálogo e ações válidas), preços reagem a eventos mundiais e reputação, jogadores trocam itens com segurança, usam chat/party e participam de PvP.
- [x] Chat segmentado (`Global`, `Local`, `Party`, `Whisper` + atalhos `/g /l /p /w`), sistema de Party (até 5 membros, bônus co-op e proteção contra fogo amigo) e Troca Segura atômica em 2 etapas (`Lock` + `Confirm` + `ExecuteAtomicTrade`).
- [x] Regras de PvP (`data/balance/pvp.json`): duelos consensuais (sem perda de itens) e zonas de PvP aberto com Combat Lock (`30s` anti-logout), Amuleto de Proteção (*Amulet of Loss*) e drop parcial de itens/ouro em `Corpse Container` transacional estilo Tibia.
- [x] Sistema de NPCs (`Aldo`, `Bram`, `Capita Valeria`, `Sabia Lyra`) com memória/reputação por jogador (`-100..+100` em `npc_memories`), `NpcDialogueJob` assíncrono (zero bloqueio do tick loop), missões dinâmicas e ações válidas (comércio, pechincha `-10%`, auxílio de guarda em BTA, recusa e hostilidade).
- [x] Motor econômico 100% determinístico (`EconomyEngine`: Oferta/Demanda × Evento Regional × Reputação × Pechincha limitada) com `economy_ledger` transacional e proteção anti-prompt-injection/arbitragem.
- [x] World Director: eventos de mapa (*Invasão de Cidade*, *Queda de Meteoro*, *NPC em Perigo*) alterando spawns, preços locais e recompensas em tempo real + UI completa no `Slopia.Client` (SadConsole) + 26/26 testes `xUnit`.

## Fase 5 — Masmorras Temáticas, Raids e Empacotamento Cross-Platform *(Concluída)*
**Critério de Pronto:** Masmorras por faixa de nível (1–100) com Bosses temáticos, Raids multi-fase para 4–8+ jogadores com aggro e telegraphs ASCII, e builds prontos de distribuição para Windows e Linux.
- [x] Gerador de Masmorras Temáticas instanciadas por faixa de 10 níveis (`1-10`..`91-100`, 10 faixas em `EndgameCatalog` + `DungeonInstanceGenerator`) com salas, baús (`$`), armadilhas (`!`), isolamento AOI, escala por Party e Boss final.
- [x] Sistema de Raids (4 Raids: Lv 40, 60, 80 e 100): Threat/Aggro priorizado, 3 fases de Boss com transições narradas em ASCII, Telegraphs `[CONJURANDO: ...]` no BTA, mecânica de interrupção (`[0]` `BattleActionType.Interrupt` + Stun/Silence/AtbShift), loot **Mítico** (`CreateMythicRaidDrop`) e persistência ACID em `raid_progress`.
- [x] Balanceamento geral da curva Lv 1–100 (`data/balance/progression.json` + auditoria automatizada Lv 1–100) e teste de carga (20 jogadores simultâneos + fila assíncrona de IA muito abaixo do orçamento de `50ms` / 20 Hz).
- [x] Empacotamento e guia de execução para Windows (`scripts/publish.ps1`) e Linux (`scripts/publish.sh`) + `README.md` atualizado + 31/31 testes `xUnit` em Release.

---

## Backlog (Melhorias Futuras)
- [ ] **Melhoria das Sprites e das Animações (`QudTilesetFactory.cs`, `CombatAnimator.cs`, `SlopiaRootScreen.cs`):**
  - Refinar a qualidade artística, silhuetas, sombreamento e variedade visual das sprites de personagens (por classe/equipamento), NPCs, monstros, chefes, biomas e objetos do cenário.
  - Expandir e suavizar as animações no mapa e na arena de combate BTA (mais quadros de animação, efeitos visuais distintos por elemento/escola, animações de conjuração, transformações, invocações, domínios e habilidades lendárias/míticas).
