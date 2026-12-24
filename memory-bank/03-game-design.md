# 03 — Game Design (Tibia Tempo Real + Assimetria Fiel aos Animes)

> **Última atualização:** 2026-12-23

## 1. Combate em Tempo Real no Grid (`20 Hz`)
- **Movimento Discreto em `sqm`:** 8 direções; ocupação física de *tile* (*body-block* em corredores); diagonal exige `2×` o tempo do passo ortogonal e respeita bloqueio de quina fechada.
- **Target Lock & Auto-Attack:** Selecionar um alvo na tela ou na *Battle List* inicia ataques básicos cadenciados respeitando alcance da arma/estilo e *Line of Sight* (Bresenham), sem travar o movimento.
- **Grupos de Exaustão & Cooldowns (em Dados):** Cada skill define `cooldownMs`, `castTimeMs` e seu `exhaustGroupId` (`attack`, `healing`, `support`, `movement`, `domain`), reproduzindo o ritmo tático do Tibia.
- **Geometria Espacial (`TileMask` & Projéteis):** Habilidades operam no mapa real via alvo travado, projétil físico, onda/feixe direcional (`N/S/L/O`), área centrada, *crosshair* em tile, armadilha em `(X,Y,Z)`, invocação com corpo físico ou **Expansão de Domínio Espacial** `(X,Y,Z,Raio)` com barreira, *sure-hit* e *Domain Clash*.

## 2. Personalização Extrema (Decisão `1.A`)
- **2 Fontes/Escolas de Poder do Universo + 1 Individualidade Inata Única:** Todo personagem nasce com a combinação de duas Fontes de Poder distintas (ex.: Fluxo Vital, Vínculo Espiritual, Grimório Astral, Pacto Abissal, Pulso Cinético, Aura de Voto) fundidas por uma **Individualidade única** declarativa.
- **Evolução Fiel à Fantasia:** Condições reais de ativação, *Votos Vinculativos* (restrições severas em troca de saltos reais de potência), despertares por marcos/feitos em jogo e Constelação Radial carregada 100% de dados.

## 3. Índice de Poder Assimétrico (Substitui o Antigo Limite `-25%..+30%`)
- Poderes **não são nivelados**. Diferenças grandes de impacto são intencionais e governadas por:
  1. **`PowerIndex` calculado** (`RawOutputScore / ConstraintDivisor`, ponderando custo de recurso/HP, recarga, vulnerabilidade de conjuração, rigidez de condições e penalidades de voto);
  2. **Faixas por Grau** definidas em `data/balance/grade_bands.json` (Grau 4 → Grau Especial / Anomalia);
  3. **Raridade de obtenção** e pré-requisitos de evolução;
  4. **Simulador Headless Tempo Real** bloqueando apenas loops degenerados (ex.: *stun-lock* 100% infinito sem contrajogo).
