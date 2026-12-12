# 00 — Project Brief (Visão Geral do Slopia)

> **Status:** Todas as Fases (0–5) Concluídas — Produto Completo v1.0 pronto para distribuição Windows & Linux  
> **Última atualização:** 2026-12-12

## 1. Conceito Central
**Slopia** é um RPG multiplayer online para **desktop (Windows e Linux)**, 100% em **Português (PT-BR)**, renderizado em **ASCII** (janela gráfica dedicada com `SadConsole` em **C# / .NET**), estruturado no modelo **servidor dedicado + cliente leve** (semelhante ao Minecraft), que combina mecânicas clássicas de RPG (*Final Fantasy VII* — atributos e combate BTA) com **IA generativa local rodando exclusivamente ao lado do servidor** para criar conteúdo dinâmico e reativo sem sair do escopo e do balanceamento do jogo.

## 2. Pilares do Jogo
1. **Servidor Autoritativo + Cliente ASCII Cross-Platform:** O servidor processa toda a lógica, persistência e chamadas de IA; o cliente desktop (Windows/Linux) renderiza o mundo e a interface em ASCII e envia inputs.
2. **IA Local Criativa, Mas Controlada:** Um LLM local ao lado do servidor gera Skill Trees, efeitos de itens, habilidades de monstros, reações/diálogos de NPCs e ambientação temática dentro de um extenso sistema de instruções e contratos rígidos (JSON Schema + Effect DSL + Power Budget).
3. **RPG Profundo Inspirado em FF7:** Stats primários e derivados clássicos, combate **BTA (Batalha em Tempo Ativo)** adaptado para multiplayer online, progressão do nível 1 ao 100 e sistema de **Classe Dupla** (Nascença aleatória + Especializada escolhida).
4. **Mundo Procedural e Vivo:** Mapas abertos e masmorras temáticas procedurais por nível com bosses, eventos dinâmicos de mapa (invasões, meteoros, NPCs em perigo), economia reativa e NPCs com memória comportamental.
5. **Multiplayer Cooperativo e Competitivo:** Assistência dinâmica em batalhas visíveis na mesma área, PvP, comunicação, trocas seguras e **Raids** de alta dificuldade que exigem coordenação entre múltiplos jogadores.

## 3. Requisitos Funcionais Principais (Checklist Mestre)
- [x] Arquitetura Cliente-Servidor (estilo Minecraft Dedicated Server) para Windows e Linux (`Slopia.Server` 20 Hz + `Slopia.Client` SadConsole).
- [x] Runtime de IA local acessível exclusivamente pelo servidor (`Ollama` / `llama.cpp` via `OpenAiCompatibleLlmClient` + `AiWorkerHostedService`).
- [x] Sistema extenso de instruções/contexto para a IA (`data/ai-prompts/00..05` + `PromptRegistry` + `PowerBudgetValidator`).
- [x] Gráficos e interface renderizados em ASCII (`SadConsole 10.10.1` + `MonoGame.Framework.DesktopGL`).
- [x] Sistema de atributos baseado em *Final Fantasy VII* original (`STR`, `VIT`, `MAG`, `SPR`, `DEX`, `LCK` + derivados).
- [x] Criação de personagem com 15 pontos de atributos distribuídos aleatoriamente (sobre piso base 5).
- [x] Combate BTA (Batalha em Tempo Ativo) multiplayer (ativo `0..1000`, status FF7, pré-seleção, anti-AFK, Effect DSL v1).
- [x] Progressão de níveis `1` a `100` (+1 ponto de Skill Tree e +1 ponto de Stat por nível).
- [x] Classes base predefinidas com contexto rico para a IA (`data/classes/classes.json` — 8 classes em PT-BR).
- [x] Sistema de Classe Dupla: 1 Classe de Nascença (aleatória) + 1 Classe Especializada (escolhida).
- [x] Skill Trees geradas por IA vinculadas às classes do personagem (Tier 1 base + Tiers 2–5 gerados assincronamente em `player_skill_trees`).
- [x] Equipamentos em 9 slots: 2 mãos (regras 1H/2H/Escudo/Dual-Wield), capacete, armadura, calça, bota, 2 anéis, 1 amuleto.
- [x] Itens com raridade, atributos distribuídos aleatoriamente e efeitos/skills gerados por IA (`ai_item_pool` + mecânica `[R] Identificar Item`).
- [x] Overworld procedural multi-bioma (`96×54`) e **Masmorras Temáticas** instanciadas por faixa de 10 níveis (`Lv 1-10` .. `Lv 91-100`) com salas, baús (`$`), armadilhas (`!`), escala dinâmica por grupo e Boss final.
- [x] Monstros procedurais com drops de itens e skills geradas por IA salvas no Bestiário (`bestiary_templates`).
- [x] Assistência em batalhas visíveis na mesma área (`X` pulsante), chat segmentado (Global/Local/Party/Whisper), sistema de Party, troca segura em 2 etapas (Lock + Confirm ACID), duelos consensuais (sem perda) e PvP aberto estilo Tibia com Combat Lock (`30s`), Amuleto de Proteção e drop parcial em `Corpse Container` transacional.
- [x] NPCs reativos ao comportamento do jogador e eventos mundiais (`Aldo`, `Bram`, `Capita Valeria`, `Sabia Lyra`) com memória/reputação (`-100..+100`), diálogo IA assíncrono (`NpcDialogueJob`) + whitelist estrita de ações, missões dinâmicas, auxílio de guarda e hostilidade.
- [x] Economia viva 100% determinística (`EconomyEngine`: Oferta/Demanda × Evento Regional × Reputação × Pechincha máx `-10%`) com compra/venda transacional ACID e proteção contra prompt injection/arbitragem.
- [x] Eventos de mapa dinâmicos via World Director (*Invasão de Cidade*, *Queda de Meteoro*, *NPC em Perigo*) alterando spawns, preços locais e recompensas em tempo real.
- [x] **Raids Endgame** (4 Raids: Lv 40, 60, 80 e 100) para 4–8+ jogadores com Threat/Aggro, múltiplas fases de Boss, Telegraphs `[CONJURANDO: ...]` no BTA, mecânica de interrupção (`[0]`), loot **Mítico** e persistência atômica em `raid_progress`.

## 4. Definição de Sucesso
- **MVP / Vertical Slice (Fase 1):** 2 jogadores em Windows/Linux conectam a um servidor local, exploram um mapa ASCII procedural e cooperam em uma batalha BTA contra monstros sem travamentos.
- **Produto Completo (Fase 5):** Loop completo do nível 1 ao 100 com IA local operando sem causar lag no servidor, economia livre de exploits, mundo procedural persistente e Raids funcionais em grupo.
