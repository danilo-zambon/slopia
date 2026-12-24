# Visão Geral — Arquitetura MMORPG 2D em Tempo Real

## Regras Estruturais
1. **Servidor Autoritativo e Determinístico (`20 Hz` / `50 ms`):** `Slopia.Simulation` e `Slopia.Server` validam passos discretos em `sqm`, colisão física (*body-block*), tempo diagonal `2×`, *Line of Sight* (Bresenham), grupos de exaustão, recargas e dano. O cliente envia apenas intenções em pacotes binários (`TCP_NODELAY`).
2. **Conteúdo é Dado Versionado (`data/` → `.pak`):** Fontes de Poder, matrizes espaciais (`TileMask`), skills em tempo real, faixas de poder por Grau, monstros e glossário `i18n` residem em JSONs compiláveis em pacotes `.pak` (Brotli + SHA-256), aplicáveis via `HotReloadContentStore` exatamente na fronteira entre ticks sem novo deploy.
3. **Zero IA no Servidor & Anti-IP:** `Slopia.Server` não possui cliente de IA. O `ApprovalStudio` (privado) valida schemas, varre vazamentos de nomes protegidos (`IpLeakScanner`) e calcula o **Índice de Poder Assimétrico** (`PowerIndexCalculator`).
4. **Arte:** `SpritePackLoader` consome `PixelArt/` e `data/sprites/` para mundo, paredes, objetos, itens, Paperdoll, NPCs e monstros; **100% dos efeitos visuais de skills** são gerados por `ProceduralSkillVfxSynthesizer`.
