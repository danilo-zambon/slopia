# IA Completa de Monstros, Poções, Runas, Peso (`Cap`), Corpos com Loot, Party & Penalidade de Morte

## 1. IA de Monstros em Tempo Real
- **Fuga com pouca vida (`fleeBelowHpPercent`):** abaixo do limiar configurado no template JSON, a criatura inverte o vetor tático e foge do agressor (`TryStepAwayFrom`).
- **Manutenção de distância (*kiting*):** criaturas com `preferredRangeSqm >= 2` recuam quando o alvo cola em corpo a corpo.
- **Troca dinâmica de alvo (`targetSwitchChance`):** reavalia adversários na `SpatialAoiGrid` periodicamente ou ao ficar bloqueada por *body-block*.
- **Invocação e Áreas:** percorre toda a lista `skillIds`, respeitando `maxSummons` em `SummonEntity` e disparando feixes, áreas e efeitos atrasados.

## 2. Poções, Runas, Equipamentos & Capacidade (`Cap`)
- **Peso (`weightOz`) e Capacidade (`Cap`):** `BaseCapacityOz + (Level - 1) * CapacityPerLevelOz + Might * CapacityPerMightOz`. O saque transfere apenas a quantidade que cabe na capacidade livre; o excedente permanece no corpo físico.
- **Uso de Itens (`UseItemIntentPacket`):** aceita `instanceId` (clique na mochila) ou `templateId` (hotkey), suportando `Self` (poções de vida/fluxo), `TargetActor` (runas direcionadas/cura aliada) e `TargetTile` (runas de campo/explosão via crosshair) sem consumir o recurso primário do conjurador.
- **Equipamentos (`EquipItemIntentPacket`):** recalcula ataque, defesa, vida máxima e agilidade de forma idempotente, desequipando `OffHand` automaticamente ao empunhar armas de duas mãos.

## 3. Corpos com Loot, Party & Penalidade de Morte
- **Corpos de Monstros e Jogadores (`CorpseSpawnPacket` / `LootCorpseIntentPacket`):** todo monstro abatido rola `minGoldDrop..maxGoldDrop` e `lootTable` em dados, gerando corpo físico saqueável com prioridade temporária para o vencedor e sua Party (`PartyActionIntentPacket`).
- **Penalidade de Morte (PvE e PvP):** perda percentual configurável de XP acumulada (com regressão segura até o piso Nv.1 / 0 XP) e drop de mochila/equipamentos, mitigados/protegidos pelo Amuleto de Proteção (`protectsDropsOnDeath`).
