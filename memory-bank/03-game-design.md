# 03 — Game Design (Tibia Tempo Real + Assimetria Fiel aos Animes)

> **Última atualização:** 2026-12-23

## 1. Combate em Tempo Real no Grid (`20 Hz`)
- **Movimento Discreto em `sqm`:** 8 direções; ocupação física de *tile* (*body-block* em corredores); diagonal exige `2×` o tempo do passo ortogonal e respeita bloqueio de quina fechada.
- **Target Lock & Auto-Attack:** Selecionar um alvo na tela ou na *Battle List* inicia ataques básicos cadenciados respeitando alcance da arma/estilo e *Line of Sight* (Bresenham), sem travar o movimento.
- **Grupos de Exaustão & Cooldowns (em Dados):** Cada skill define `cooldownMs`, `castTimeMs` e seu `exhaustGroupId` (`attack`, `healing`, `support`, `movement`, `domain`), reproduzindo o ritmo tático do Tibia.
- **Geometria Espacial (`TileMask` & Projéteis):** Habilidades operam no mapa real via alvo travado, projétil físico, onda/feixe direcional (`N/S/L/O`), área centrada, *crosshair* em tile, armadilha em `(X,Y,Z)`, invocação com corpo físico ou **Expansão de Domínio Espacial** `(X,Y,Z,Raio)` com barreira, *sure-hit* e *Domain Clash*.

## 2. Personalização Extrema (26 Vocações + 2–6 Individualidades + Árvore de 6 Caminhos)
- **26 Vocações Base (`data/vocations/vocations.json`):** Mantêm as 26 classes como base de atributos, armas compatíveis e comportamento da energia (`SteadyRegen`, `MomentumOnHit`, `ComboCadence`, `SacrificeAndDrain`, `BurstReserve`, `NullificationCounter`, `TacticalFocus`), preservando as 8 Fontes de Poder como taxonomia das skills.
- **Individualidades & 3 Variantes de 75 Nós (`data/customization/individualities/`):** Cada Individualidade (cobrindo as 18 obras canônicas, com prioridade Top 5: JJK, HxH, Bleach, Black Clover, JJK Modulo) possui até **3 variantes distintas de árvore**, cada uma com **75 nós** (`15 ativas, 12 modificadores, 40 passivas, 6 keystones, 2 supremas`), linha de evolução própria (começo/meio/fim) e **6 a 10 pontes por marcadores** (nunca pares fixos).
- **Personagem & Árvore Completa (~450 nós):** Todo personagem recebe de **2 a 6 Individualidades** e sempre monta **6 caminhos partindo do centro** (1 a 3 caminhos por individualidade, sem repetir variante e respeitando variantes aprovadas), sorteados deterministicamente pelo servidor com `TreeSeed` persistida em SQLite.
- **Orçamento, Pontes e Respec:** Limite de **150 pontos no nível máximo** (`data/balance/tree_rules.json`), **Respec pago em ouro**, pontes exibidas apenas quando ambos os lados são utilizáveis por marcadores e proibição formal de laços infinitos (DAG validado + teste automático de combos no simulador 20 Hz).

## 3. Índice de Poder Assimétrico (Substitui o Antigo Limite `-25%..+30%`)
- Poderes **não são nivelados**. Diferenças grandes de impacto são intencionais e governadas por:
  1. **`PowerIndex` calculado** (`RawOutputScore / ConstraintDivisor`, ponderando custo de recurso/HP, recarga, vulnerabilidade de conjuração, rigidez de condições e penalidades de voto);
  2. **Faixas por Grau** definidas em `data/balance/grade_bands.json` (Grau 4 → Grau Especial / Anomalia);
  3. **Raridade de obtenção** e pré-requisitos de evolução;
  4. **Simulador Headless Tempo Real** bloqueando apenas loops degenerados (ex.: *stun-lock* 100% infinito sem contrajogo).

## 4. Skills Exclusivas de Item, Raridade & Sinergias por Grau (`data/balance/item_skill_rules.json`)
- **Sorteio determinístico por instância (`DeterministicRng`):** Comum e Incomum (`0`), Raro (`0..1`, poder moderado), Épico (`1..2`, poder alto) e Lendário (`1..3`, poder muito alto).
- **Exclusividade estrita Árvore ↔ Item:** skills de item (`SkillScope.Item`) nunca aparecem em árvores e skills de árvore (`SkillScope.Tree`) nunca aparecem em itens — garantido tanto pelo `ContentSchemaValidator` quanto por triggers SQLite.
- **Equipado e sem teto simultâneo:** skills de item funcionam apenas enquanto o item estiver equipado, sem limite artificial de skills de item ativas simultâneas.
- **Grau do Item (`Grade4` a `SpecialGrade`):** habilita sinergias declarativas de equipamentos; itens de **`SpecialGrade`** são raros (`Épico`/`Lendário`) e exclusivos de Bosses/Raids.

## 5. Energia, Cura Reversa, Crítico Especial, Domínio, Votos, Origens, Clãs, Maldições & Bestiário
- **Energia:** recurso único com **Reserva**, **Saída** e **Controle**, Aprimoramento Corporal, Exaustão e uso próprio por vocação (`data/balance/energy_combat_systems.json`).
- **Cura Reversa:** custo alto, Controle mínimo, recarga em segundos, afinidade em `clerigo`, `paladino` e `xama`; **nunca revive**.
- **Golpe Crítico Especial ("Faísca Negra", provisório):** chance base `1%..3%` com teto, crescendo em sequência e concedendo **Zona** (em segundos).
- **Expansão de Domínio (provisório) & Votos:** Evolução III, duração em segundos, acerto garantido, queima temporária da individualidade, contramedidas, confronto e 5 categorias de Votos com orçamento, slots e penalidade por quebra (`data/balance/domain_and_vows.json`).
- **Origens (80/14/4/2), 10 Clãs, Graus/Missões, Véus (apenas Raids/Exames), Maldições (exorcismo/absorção com perda definitiva + fragmentos de boss), Bosses Adaptativos e Bestiário/Registro Público** (`data/world/origins_and_clans.json`, `grades_and_missions.json`, `curses_and_bestiary.json`).
