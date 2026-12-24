# Movimento Dinâmico, Posturas de Luta, Recargas (GCD) & Áreas com Impacto Atrasado

## 1. Conversão de Turnos para Tempo Real
- Base canônica em `SimClock.LegacyTurnBaseDurationMs` e `data/balance/combat_rules.json`: **`1 turno = 2000 ms`**, ajustável individualmente por skill nos tempos declarativos (`cooldownMs`, `durationMs`, `tickIntervalMs`, `impactDelayMs`).

## 2. Velocidade Tile-a-Tile Dinâmica (`WorldGrid3D`)
- Duração ortogonal calculada a cada passo a partir de `BaseOrthogonalStepTicks`, atrito declarativo do terreno (`data/balance/terrain_movement.json`, ex.: `Road = 0.75`, `Grass = 1.00`, `DungeonFloor = 1.15`, `Sand = 1.35`), atributos (`Agility` + escalonamento por nível) e operação `SpeedModifier` (*Haste* `> 1.0` / *Slow* `< 1.0`).
- Passos diagonais custam exatamente `2×` o passo ortogonal resultante e respeitam bloqueio de quina fechada.

## 3. Modos de Luta & Perseguição (`SetCombatModesIntentPacket`)
- **Posturas (`FightStance`):** `Offensive` (`1.20×` ataque / `0.75×` defesa), `Balanced` (`1.00×` / `1.00×`) e `Defensive` (`0.75×` ataque / `1.30×` defesa), parametrizadas em `combat_rules.json`.
- **Perseguição (`ChaseMode`):** `Stand` mantém posição; `Chase` caminha automaticamente no servidor até o alcance de ataque do alvo travado, cedendo prioridade imediata a passos manuais de esquiva.

## 4. Recargas e Áreas com Esquiva Posicional
- **3 camadas de recarga:** intervalo global curto (`globalCooldownMs = 250 ms`), exaustão por grupo (`attack`, `healing`, `support`, `special`, `movement`, `domain`) e recarga individual por skill (`cooldownMs`).
- **Geometrias (`data/combat/tile_masks.json`):** linha, cone, raio preenchido, anel oco, cruz e desenho livre.
- **Impacto atrasado (`impactDelayMs > 0`):** projeta alerta nos tiles e avalia colisão apenas no tick de detonação — qualquer entidade que saia do tile antes do impacto escapa integralmente.
