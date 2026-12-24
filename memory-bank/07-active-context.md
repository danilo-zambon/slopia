# 07 — Contexto Ativo

> **Fase Atual:** **Fases 0 a 6 Concluídas (Núcleo Tempo Real v7+ Completo, Validado e Publicável via `.pak`)**  
> **Última atualização:** 2026-12-24

## 1. Decisões Arquiteturais Travadas pelo Usuário
1. **Identidade (`1.A`):** Origem/Fonte de Poder Dupla (8 Fontes de Poder originais em dados = 28 pares) + 1 Individualidade Inata Única sintetizada por fragmentos modulares + Votos Vinculativos + Constelação Radial.
2. **IA (`2`):** **Zero IA no servidor de jogo**; LLM local (`Ollama`) e dossiês privados das 18 obras ficam exclusivamente em `tools/ApprovalStudio` (produzindo apenas JSON validado em 4 portões determinísticos).
3. **Combate (`3`):** **100% grid-discreto em tempo real igual ao Tibia** (`20 Hz`, `sqm`, body-block, diagonal `2×`, *Target Lock*, auto-attack cadenciado, Bresenham *LoS*, ondas/feixes/crosshair, grupos de exaustão e Domínios Espaciais com *Domain Clash*).
4. **Arte e Áudio (`4`):** Reaproveitamento integral das sprites de `PixelArt/` e `data/sprites/` para mundo, paredes 3D, objetos, itens, heróis/Paperdoll, NPCs e monstros — com **VFX de skills (`ProceduralSkillVfxSynthesizer`) e SFX táticos (`ProceduralSfxSynthesizer`) 100% procedurais próprios**.
5. **Workspace (`5`):** Projeto tempo real na raiz do repositório atual, mantendo o antigo projeto em turnos arquivado localmente em `backup-v6-turnos/` (ignorado no Git).

## 2. Resumo Geral das Entregas Concluídas (Fases 0–6)
- [x] **Fase 0:** Arquitetura 7 projetos (`Slopia.Contracts`, `Slopia.Content`, `Slopia.Simulation`, `Slopia.Server`, `Slopia.Client`, `ApprovalStudio`, `Slopia.Tests`), codec binário TCP, glossário `i18n`, scanner anti-IP, calculador de `PowerIndex` assimétrico e persistência relacional assíncrona.
- [x] **Fase 1:** Combate tempo real estilo Tibia (`ProtectionZone`, movimento 8 direções, escadas `Z`, *Target Lock*, projéteis, IA chase/kiting, respawn) + cliente MonoGame 60 FPS com `GpuSpriteCache` Zero-LOH.
- [x] **Fase 2:** Todas as 14 operações da Effect DSL espacial (DoT, escudos, drenagem, CC com retornos decrescentes, empurrão/puxão/dash, Parry/Riposte em ticks, marcas, paredes sólidas, armadilhas, invocações e *Domain Clash*) + `HeadlessCombatSimulator` 20 Hz.
- [x] **Fase 3:** Curador `Ollama` em 2 passes (Gerador → Crítico 4 portões) em `tools/ApprovalStudio` + pacote prioritário das Top 5 obras em todas as 7 faixas de Grau.
- [x] **Fase 4:** Motor de personalização extrema (24 fragmentos modulares de Individualidade Inata, Constelação Radial em dados com pontes e ápices, revelação progressiva PvP `???` e Ressonâncias Cooperativas no mapa aberto).
- [x] **Fase 5:** Mundo 6 andares (`Z = -3..+2`) com validação de conectividade BFS, Boss 3×3 com telegrafia espacial no chão e leash, economia ACID (9 slots, Trade bifásico, Depot), corpos físicos de PvP estilo Tibia, Combat Lock de 30s, Amuleto de Proteção, Party e Guildas.
- [x] **Fase 6:** Cobertura equilibrada de todas as **18 obras canônicas** (`50` skills curadas distribuídas em `8` Fontes de Poder com `0` vazamentos de IP), bundle oficial `data/bundles/world_v1.pak`, `LiveBundleReloadWatcher` para hot-reload atômico entre ticks sem derrubar sessões, `ProceduralSfxSynthesizer` espacial 2D e benchmark CCU de 250 atores simultâneos a 20 Hz com determinismo bit-a-bit.
