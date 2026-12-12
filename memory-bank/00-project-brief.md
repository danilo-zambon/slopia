# 00 — Project Brief (Visão Geral do Slopia)

> **Status:** Fase 0 — Fundação e Planejamento  
> **Última atualização:** 2026-12-11

## 1. Conceito Central
**Slopia** é um RPG multiplayer online para **desktop (Windows e Linux)**, 100% em **Português (PT-BR)**, renderizado em **ASCII** (janela gráfica dedicada com `SadConsole` em **C# / .NET**), estruturado no modelo **servidor dedicado + cliente leve** (semelhante ao Minecraft), que combina mecânicas clássicas de RPG (*Final Fantasy VII* — atributos e combate BTA) com **IA generativa local rodando exclusivamente ao lado do servidor** para criar conteúdo dinâmico e reativo sem sair do escopo e do balanceamento do jogo.

## 2. Pilares do Jogo
1. **Servidor Autoritativo + Cliente ASCII Cross-Platform:** O servidor processa toda a lógica, persistência e chamadas de IA; o cliente desktop (Windows/Linux) renderiza o mundo e a interface em ASCII e envia inputs.
2. **IA Local Criativa, Mas Controlada:** Um LLM local ao lado do servidor gera Skill Trees, efeitos de itens, habilidades de monstros, reações/diálogos de NPCs e ambientação temática dentro de um extenso sistema de instruções e contratos rígidos (JSON Schema + Effect DSL + Power Budget).
3. **RPG Profundo Inspirado em FF7:** Stats primários e derivados clássicos, combate **BTA (Batalha em Tempo Ativo)** adaptado para multiplayer online, progressão do nível 1 ao 100 e sistema de **Classe Dupla** (Nascença aleatória + Especializada escolhida).
4. **Mundo Procedural e Vivo:** Mapas abertos e masmorras temáticas procedurais por nível com bosses, eventos dinâmicos de mapa (invasões, meteoros, NPCs em perigo), economia reativa e NPCs com memória comportamental.
5. **Multiplayer Cooperativo e Competitivo:** Assistência dinâmica em batalhas visíveis na mesma área, PvP, comunicação, trocas seguras e **Raids** de alta dificuldade que exigem coordenação entre múltiplos jogadores.

## 3. Requisitos Funcionais Principais (Checklist Mestre)
- [ ] Arquitetura Cliente-Servidor (estilo Minecraft Dedicated Server) para Windows e Linux.
- [ ] Runtime de IA local acessível exclusivamente pelo servidor.
- [ ] Sistema extenso de instruções/contexto para a IA (lore, classes, formatos esperados, guardrails).
- [ ] Gráficos e interface renderizados em ASCII.
- [ ] Sistema de atributos baseado em *Final Fantasy VII* original (`STR`, `VIT`, `MAG`, `SPR`, `DEX`, `LCK` + derivados).
- [ ] Criação de personagem com 15 pontos de atributos distribuídos aleatoriamente.
- [ ] Combate BTA (Batalha em Tempo Ativo) multiplayer.
- [ ] Progressão de níveis `1` a `100` (+1 ponto de Skill Tree e +1 ponto de Stat por nível).
- [ ] Classes base predefinidas com contexto rico para a IA.
- [ ] Sistema de Classe Dupla: 1 Classe de Nascença (aleatória) + 1 Classe Especializada (escolhida).
- [ ] Skill Trees geradas por IA vinculadas às classes do personagem.
- [ ] Equipamentos em 9 slots: 2 mãos, capacete, armadura, calça, bota, 2 anéis, 1 amuleto.
- [ ] Itens com raridade, atributos distribuídos aleatoriamente e efeitos/skills gerados por IA.
- [ ] Mapas procedurais e masmorras temáticas por nível com Boss final (solo ou grupo).
- [ ] Monstros procedurais com grande variedade, drops de itens e skills geradas por IA.
- [ ] Sistema online: assistir/entrar em batalhas da mesma área, duelos consensuais, zonas de PvP aberto com drop parcial de itens ao morrer (estilo Tibia), chat e trocas entre jogadores.
- [ ] NPCs reativos ao comportamento do jogador e eventos mundiais (comércio, missões, auxílio ou combate).
- [ ] Economia viva com preços flutuantes por acontecimentos do mundo e comportamento do jogador.
- [ ] Eventos de mapa dinâmicos (invasão de cidade, queda de meteoro, NPC em perigo, etc.).
- [ ] Raids com bosses muito fortes e recompensas superiores exigindo vários jogadores simultâneos.

## 4. Definição de Sucesso
- **MVP / Vertical Slice (Fase 1):** 2 jogadores em Windows/Linux conectam a um servidor local, exploram um mapa ASCII procedural e cooperam em uma batalha BTA contra monstros sem travamentos.
- **Produto Completo (Fase 5):** Loop completo do nível 1 ao 100 com IA local operando sem causar lag no servidor, economia livre de exploits, mundo procedural persistente e Raids funcionais em grupo.
