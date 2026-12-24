# Onda 4 — Subsistemas Irredutíveis (`S01` Tempo, `S02` Topologia/Bolsos, `S03` Filtro Perceptual AOI, `S04` Terreno Reativo)

## 1. Motor Temporal Localizado e Reversão de Estado (`S01`)
- **Ring Buffer Circular (`120 ticks` / `6 s` a `20 Hz`):** Grava snapshots leves por tick permitindo `RewindSnapshot` (revertendo posição, vida, status e reconstruindo paredes recentes) e `UndoEnemyActionToZero` (`Tier 100` na matriz de prioridades).
- **Bolha de Parada de Tempo e Trecho Apagado:** Congela entidades e acumula impulsos/projéteis recebidos para liquidação atômica no tick de retomada; respeita `TemporalResistanceAllowMs`, aplica teto de `1500 ms` + imunidade em PvP e converte-se em super-lentidão (`ClockScale = 0.35`) contra Bosses. No `SkippedTimeSegment`, inimigos repetem sua última intenção enquanto o usuário reposiciona-se intangível sem causar dano direto durante o salto.

## 2. Grafo Topológico e Bolsos Dimensionais (`S02`)
- **Portais Bidirecionais:** Ligam dois tiles `A ↔ B` tanto para passos de atores quanto para voo de projéteis lineares preservando direção e alcance restante.
- **Elos Elásticos e Bolsos/Cápsulas:** Limite físico de afastamento, espelhamento opcional de passos e isolamento fora da malha/AOI com liberação garantida por tempo (`3500 ms` PvP) ou por dano sofrido pelo portador (`15% MaxHP`).

## 3. Filtro Perceptual Autoritativo por Observador (`S03`) e Terreno Celular Reativo (`S04`)
- **Segurança Anti-MapHack no AOI (`CanObserverPerceiveActor`):** O servidor omite pacotes de entidades furtivas, em memória apagada ou fora do alcance de sentidos privados, revelando-as apenas para aliados de Party ou portadores de `DetectIntentEnergyOrSound` (que também escala defesa/contra-ataque pela agressividade do atacante) e transmitindo `PerceptualProjectionDeltaPacket` para previsão, análise e rastreamento entre andares `Z`.
- **Reações Elementais e Destruição Regenerativa:** Superfícies persistentes reagem segundo `data/combat/terrain_reactions.json` (água congelando em gelo, gelo explodindo com fogo, chama eterna resistindo a gelo) e paredes desmontadas/reerguidas regeneram o mapa base automaticamente via `_terrainRegenJournal`.
