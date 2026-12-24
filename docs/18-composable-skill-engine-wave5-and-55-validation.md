# Onda 5 — Pacote Oficial das 55 Skills Difíceis, Replay Bit-a-Bit e Operação `.pak`

## 1. Cobertura Integral do Teste Obrigatório (`55` Skills Componíveis + `50` Base = `105` Skills)
- **Dados Públicos (`data/skills/composable_55_mastery_pack.json` + `data/i18n/pt-BR.json`):** `55` habilidades complexas expressas exclusivamente pela combinação declarativa dos **16 blocos (`P01`..`P12` e `S01`..`S04`)**, sem nenhuma classe ou *switch* C# por personagem/skill e com **`0` vazamentos de IP** auditados pelo `IpLeakScanner`.
- **Referências Privadas (`tools/ApprovalStudio/private-references/mandatory_55_stress_test_dossiers.json`):** Ignorado no Git (`.gitignore`), vincula as `55` habilidades (`1` Roleta de 9 Armas + `3` skills difíceis de cada uma das `18` obras canônicas, cobrindo personagens `Principais` e `Secundarios`) às mecânicas originais validadas.
- **Unicidade Visual e Sonora:** Todas as `105` skills possuem impressões digitais distintas em `VisualSignatureFingerprinter`, sprites pixel art procedurais por fase (projétil, impacto e área com contorno `1px`), tremor de câmera e síntese sonora procedural dedicada.

## 2. Portão de 4 Etapas, Replay Determinístico e Orçamento `20 Hz`
- **4 Portões 100% Aprovados:** `SchemaErrors = 0`, `IpLeaks = 0`, `105/105` aprovadas no `PowerIndexCalculator` assimétrico por Grau e `105/105` aprovadas em 300 ticks no `HeadlessCombatSimulator`, gerando o pacote oficial `data/bundles/world_v1.pak`.
- **Replay Bit-a-Bit & Tempo Real:** `Wave5Mandatory55SkillsReplayAndBenchmarkTests` executa todas as `55` skills no `AuthoritativeWorldLoop` a `20 Hz` e comprova paridade bit-a-bit de estado SHA-256 e contagem de pacotes via `DeterministicReplayRunner`.
