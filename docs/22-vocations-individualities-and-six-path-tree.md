# 22 — 26 Vocações, 18 Individualidades × 3 Variantes (75 Nós + Pontes) e Árvore Completa de 6 Caminhos

## 1. Arquitetura Data-Driven
Todo o sistema é declarativo em dados versionados, compilado em `data/bundles/world_v1.pak` e auditado pelos 4 portões determinísticos do `ApprovalStudio` (zero código por skill/personagem, zero IA em runtime, zero nomes de obras/personagens nos dados públicos):

- **26 Vocações (`data/vocations/vocations.json`):** mantêm as 26 classes como base de atributos (`BaseMaxHp`, `BaseMaxEnergy`, `BaseAttackPower`, `BaseDefense`, crescimento por nível), categorias de armas preferidas e comportamento da energia (`SteadyRegen`, `MomentumOnHit`, `ComboCadence`, `SacrificeAndDrain`, `BurstReserve`, `NullificationCounter`, `TacticalFocus`).
- **18 Individualidades × 3 Variantes (`data/customization/individualities/`):**
  - Cobertura equilibrada de todas as 18 obras canônicas, com prioridade de peso (`PriorityTier = 1`) nas Top 5 (*Jujutsu Kaisen*, *Hunter x Hunter*, *Bleach*, *Black Clover*, *Jujutsu Kaisen Modulo*). Referências originais existem apenas em `tools/ApprovalStudio/private-references/individuality_variants_dossiers.json`.
  - **54 variantes distintas** (`PlaystyleArchetype` único por individualidade), cada uma com **75 nós** (`15 ativas`, `12 modificadores`, `40 passivas`, `6 keystones`, `2 supremas`) distribuídos nos 3 estágios de evolução (`Early / Mid / Late`), totalizando **4.050 nós base**.
- **Pontes por Marcadores (`6` a `10` por variante, além dos 75 nós):**
  - 8 pontes por variante (**432 pontes** no catálogo), definidas por marcadores semânticos (`RequiredLeftMarkers`, `RequiredRightMarkers`, `EmittedMarkers`), nunca por pares fixos de árvores.
  - Uma ponte só aparece na árvore do personagem se ambos os lados forem utilizáveis pelos caminhos presentes.
  - **Proibição de laços infinitos:** validação estática por DFS 3-cores (`SixPathTreeEngine.DetectBridgeCycles`), estratificação acíclica de marcadores e teste automático em 20 Hz (`HeadlessCombatSimulator.SimulateBridgeCombos`).
- **Regras da Árvore (`data/balance/tree_rules.json`):**
  - Personagem possui de **2 a 6 individualidades** e sempre monta **6 caminhos partindo do centro** (~450 nós base + pontes elegíveis).
  - Cada individualidade ocupa de **1 a 3 caminhos**, sem repetir variante e respeitando o limite de variantes aprovadas disponíveis (`IsApproved`).
  - Distribuição sorteada deterministicamente pelo servidor com `TreeSeed` persistida em SQLite (`RelationalAccountStore` migração não-destrutiva `v2 -> v3`).
  - Orçamento de **150 pontos no nível máximo** e **Respec pago em ouro** (`BaseRespecGoldCost + RespecCount * 150 + AllocatedNodes * 10`), 100% autoritativos em `AuthoritativeWorldLoop`.

## 2. Relatório de Aceite — Simulação de 1.000 Personagens (`ThousandCharacterAcceptanceTests`)

| Métrica | Resultado Medido |
|---|---|
| Personagens simulados | `1.000` |
| Árvores inválidas | `0` |
| Personagens com nós/pontes inalcançáveis (BFS) | `0` |
| Personagens com ciclos em pontes | `0` |
| Pares comparados / Pares idênticos | `499.500` / `0` |
| Similaridade Jaccard — Individualidades (média) | `13,02%` |
| Similaridade Jaccard — 6 Caminhos/Variantes (média) | `6,54%` |
| Similaridade Jaccard — Nós alocados 150 pts (média / P50 / P95 / máx) | `2,98%` / `0,00%` / `16,67%` / `83,87%` |
| Cobertura exercitada | `26/26` vocações · `18/18` individualidades · `54/54` variantes |
| Combos de pontes testados automaticamente (100 árvores) | `100%` aprovados · `0` ciclos |
