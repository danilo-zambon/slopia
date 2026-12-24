# Slopia — MMORPG 2D em Tempo Real

Núcleo autoritativo e determinístico (`20 Hz`) em **C# / .NET 10** com jogabilidade 2D em grade discreta (`sqm`) estilo Tibia, personalização extrema (**8 Fontes de Poder em pares duplos + Individualidades Inatas modulares + Votos Vinculativos + Constelação Radial**), conteúdo 100% orientado a dados publicável via *hot-reload* (`.pak` Brotli + SHA-256) sem novo deploy, sprites de mundo/criaturas/itens via `PixelArt/` e **VFX/SFX de habilidades 100% procedurais**.

## Execução Rápida
- **Servidor Autoritativo (20 Hz / TCP 7171):** `iniciar-servidor.bat` (ou `dotnet run --project src\Slopia.Server -c Release`)
- **Cliente MonoGame (60 FPS):** `abrir-client.bat` (ou `dotnet run --project src\Slopia.Client -c Release`)
- **Auditoria & Empacotamento Live (`.pak`):** `dotnet run --project tools\ApprovalStudio -c Release -- validate data`

## Documentação Técnica (`docs/`) e Memory Bank (`memory-bank/`)
- [`docs/00-overview.md`](./docs/00-overview.md) — Visão geral da arquitetura cliente-servidor 20 Hz
- [`docs/01-data-schemas.md`](./docs/01-data-schemas.md) — Schemas declarativos, glossário `i18n` e faixas assimétricas de Grau
- [`docs/02-approval-pipeline.md`](./docs/02-approval-pipeline.md) — Pipeline privado de aprovação em 4 portões e scanner anti-IP
- [`docs/03-realtime-combat.md`](./docs/03-realtime-combat.md) — Combate em tempo real estilo Tibia (`sqm`, LoS, Target Lock, exaustão)
- [`docs/04-spatial-effect-dsl.md`](./docs/04-spatial-effect-dsl.md) — Effect DSL espacial (14 operações, *Domain Clash*, simulador 20 Hz)
- [`docs/05-studio-ai-curation.md`](./docs/05-studio-ai-curation.md) — Curadoria offline em 2 passes com `Ollama` no `ApprovalStudio`
- [`docs/06-customization-and-constellation.md`](./docs/06-customization-and-constellation.md) — Individualidade Inata, Constelação, PvP `???` e Ressonâncias
- [`docs/07-world-pvp-and-economy.md`](./docs/07-world-pvp-and-economy.md) — Mundo 6 andares (`Z = -3..+2`), Bosses, Trade/Depot ACID e PvP Tibia
- [`docs/08-live-operations-and-hot-reload.md`](./docs/08-live-operations-and-hot-reload.md) — Catálogo das 18 obras, hot-reload `.pak`, áudio procedural e carga CCU
- [`docs/09-movement-stances-and-delayed-areas.md`](./docs/09-movement-stances-and-delayed-areas.md) — Velocidade dinâmica, modos de luta/perseguição, GCD e áreas atrasadas esquiváveis
- [`docs/10-monster-ai-items-loot-and-death.md`](./docs/10-monster-ai-items-loot-and-death.md) — IA tática de monstros, poções, runas, peso (`Cap`), corpos com loot e penalidade de morte
- [`docs/11-tibia-ui-and-latency-buffering.md`](./docs/11-tibia-ui-and-latency-buffering.md) — Interface estilo Tibia (minimapa, equipamentos, crosshair, chat) e fluidez sob 150 ms
- [`docs/12-pvp-feature-flag-and-aggressor-system.md`](./docs/12-pvp-feature-flag-and-aggressor-system.md) — PvP atrás de feature flag, marcação de agressor, legítima defesa e PZ lock
- [`docs/13-deterministic-replay-latency-and-load-acceptance.md`](./docs/13-deterministic-replay-latency-and-load-acceptance.md) — Replay determinístico, combate multi-cliente a 150 ms e aceite de carga do Plano 0
