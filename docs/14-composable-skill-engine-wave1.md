# Onda 1 — Fundação do Motor Componível (`P01`–`P06-base`), Prioridades e VFX/SFX Pixel Art Únicos

## 1. Schemas Universais e Guardrails Declarativos
- **`ComposableSkillModels` (`Slopia.Content`):** Define os 16 blocos ortogonais (`P01`..`P12` e `S01`..`S04`) em JSON versionado, mantendo retrocompatibilidade integral com `SpatialSkillDefinition`.
- **Arquivos de Regras em Dados:**
  - `data/balance/resolution_priorities.json`: precedência determinística entre Reversão Causal (`100`), Tempo vs. Resistência Temporal (`90`), Domínio/Lei de Área vs. Anulação (`80`), *Sure-Hit*/Penetração/Corte por Percepção (`70`) e Barreira/Intangibilidade/Permeação (`65`).
  - `data/combat/context_policies.json`: políticas próprias para `PvE`, `PvP`, `Boss` e `Raid` (incluindo bloqueio temporário de `10000 ms` em roubo de skill PvP, sem remoção permanente).
  - `data/balance/safety_limits.json`: teto de recursão de gatilhos (`3`), alcance (`18 sqm`), células reativas por chunk (`96`) e **ausência de limite fixo artificial de entidades ativas por jogador** (`enforceFixedActiveEntityCapPerPlayer: false`).
- **Diagnóstico `"missing_mechanic"` e Unicidade Visual:** `ContentSchemaValidator` registra explicitamente `missing_mechanic` quando uma skill pede mecânica inexistente (sem simplificação silenciosa) e rejeita qualquer par de skills com `VisualSignatureFingerprinter` idêntico (`duplicate_visual`).

## 2. Peças Executáveis Entregues na Onda 1
- **`P01`–`P05`:** Gatilhos reativos com trava de recursão, condição de olhar e selos por ação do alvo; ricochete/corrente e geometria corporal; dano em camadas, armadura de energia, cura guardada, sacrifício, intensidade `%` com *backlash* e medidores próprios/bipolares; marcas em tiles/projéteis, juros compostos com falência e execução por flanco; teleporte por marca, troca atômica de posições, telecinese com colisão em parede, gravidade direcional e **permeação sólida** com ejeção elástica determinística.
- **`P06-base`:** Barreira espacial, defesa automática, intangibilidade com fraqueza fixa, penetração/corte por percepção de material, anulação simétrica de área, reflexo de projétil, redirecionamento de dano, desarme temporário de slot e prevenção de morte por medidor.
- **VFX Pixel Art Estilo Tibia & SFX Procedural (`Slopia.Client`):** Sprites procedurais separados para projétil, impacto e área com dithering Bayer `2×2`, contorno escuro `1px`, camadas temporizadas, tremor de câmera e mixagem sonora procedural com *pitch* por skill.
