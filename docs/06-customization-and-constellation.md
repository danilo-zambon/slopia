# Personalização Extrema: Fontes Duplas, Individualidades Modulares, Constelação & Ressonância

## 1. Combinação Quase Infinita 100% em Dados (`data/customization/`)
Todo personagem nasce da fusão determinística (`SHA-256` + `DeterministicRng`) de:
- **2 Fontes de Poder distintas** (`data/power-sources/sources.json`);
- **3 Slots Modulares de Individualidade** (`CoreEssence × TriggerRule × PayoffMutation` em `innate_fragments.json`), ponderados por raridade de Grau (`Grade4` → `Anomaly`);
- **Semente Visual Única** permutando arquétipo e paleta procedural de 3 canais;
- **Votos Vinculativos** opcionais e escolhas de rota na **Constelação Radial** (`constellation_nodes.json`), com marcos de Despertar nos níveis `1`, `30`, `60` e `90` e Respec atômico.

## 2. Mistério Tático PvP (`???`) e Ressonância Cooperativa no Mapa
- **Em PvP:** a Individualidade começa oculta (`"???"`) para adversários e revela progressivamente `Fenômeno → Gatilho → Identidade Completa` conforme habilidades são disparadas no campo de visão (ou revela de imediato caso o portador tenha aceitado um Voto Vinculativo com `exposesPositionOrAura: true`).
- **Em Co-op:** quando o Jogador A planta uma semente de fenômeno em um inimigo e o Jogador B acerta um fenômeno complementar dentro de `5s` (`100 ticks`), o servidor aciona a reação declarativa de `phenomenon_resonances.json` com explosão extra, escudo para ambos e VFX procedural.
