# 01 — Arquitetura do Sistema (Tempo Real 20 Hz)

> **Última atualização:** 2026-12-23

## 1. Topologia Modular (`Slopia.sln`)
- **`Slopia.Contracts`:** Protocolo binário enxuto (`TCP_NODELAY` + framing `4 bytes` tamanho/opcode via `BinaryPrimitives`), intenções do cliente, deltas espaciais do servidor e chaves `i18n`.
- **`Slopia.Content`:** Modelos puramente declarativos, `GlossaryCatalog` (`i18n`), `ContentSchemaValidator`, compilador de `ContentBundle` (`.pak` com manifesto SHA-256) e `HotReloadContentStore` (swap atômico `Interlocked.Exchange` exclusivamente na fronteira entre dois ticks).
- **`Slopia.Simulation`:** Núcleo determinístico puro (`20 Hz`, `50 ms/tick`), PRNG `DeterministicRng` (`SplitMix64`), `WorldGrid3D` (`Z = -3..+2`, ocupação física/body-block, diagonal `2×`), `LineOfSight` (Bresenham), rotação de matrizes `TileMask` (`N/E/S/W`), executor espacial da Effect DSL e `PowerIndexCalculator`.
- **`Slopia.Server`:** Gateway TCP assíncrono, indexação espacial `SpatialAoiGrid` (`16×16` tiles por andar `Z`), `AuthoritativeTickRunner` sem I/O bloqueante e `AsyncPersistenceChannel` (*Write-Behind* relacional `accounts 1:N characters` em SQLite WAL local ou PostgreSQL em produção). **Zero dependência de IA.**
- **`Slopia.Client`:** Cliente gráfico 2D em `MonoGame.Framework.DesktopGL` (60 FPS, sem `SadConsole`), carregando mundo/criaturas/itens/Paperdoll de `PixelArt/` + `data/sprites/` e renderizando **100% dos VFX de skills** via `ProceduralSkillVfxSynthesizer`.
- **`tools/ApprovalStudio`:** Ferramenta privada offline para curadoria assistida por `Ollama`, `IpLeakScanner`, validação de schema, cálculo de Índice de Poder, Simulador Headless e exportação de `.pak`.

## 2. Metas de Escala (CCU)
- **MVP / Alpha:** `150–300 CCU` em 1 VPS (`< 4 ms/tick` p99).
- **1 Mundo Contínuo (escala Tibia clássico):** `800–1.500 CCU` em 1 dedicado 8 vCPU (`< 14 ms/tick` p99 dentro do orçamento de `50 ms`).
- **Multi-Mundo:** `5.000+ CCU` particionados por *Game World* + instâncias dedicadas sob o mesmo serviço de Contas.
