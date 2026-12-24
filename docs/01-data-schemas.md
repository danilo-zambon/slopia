# Esquemas de Dados & Glossário (`data/`)

## Estrutura de Pastas
- `data/i18n/pt-BR.json`: Dicionário único de textos e termos do universo com interpolação `{{term.*}}`.
- `data/balance/grade_bands.json`: Faixas assimétricas de `PowerIndex` por Grau (`Grade4` → `Anomaly`), peso de raridade, mínimo de restrições/votos e limite anti-stunlock (`maxCrowdControlDutyCycle`).
- `data/balance/exhaust_groups.json`: Grupos de exaustão estilo Tibia em milissegundos (`attack`, `healing`, `support`, `movement`, `domain`).
- `data/combat/tile_masks.json`: Matrizes `sqm` orientadas ao Norte (`C` = conjurador/origem, `X` = origem também atingida, `1` = tile atingido, `.` = vazio), rotacionadas automaticamente para `N/E/S/W`.
- `data/power-sources/sources.json`: Fontes/Escolas de Poder do universo (Decisão `1.A`).
- `data/skills/*.json`: Habilidades em tempo real (`SpatialSkillDefinition`) com `cooldownMs`, `castTimeMs`, `resourceCost`, `hpPercentCost`, `conditions`, `bindingVow`, `effects` e `visual` procedural.
- `data/monsters/*.json`: Criaturas (`MonsterTemplateDefinition`) com porte (`1x1` a `3x3`), cadência em `ms` e alcance preferencial em `sqm`.
