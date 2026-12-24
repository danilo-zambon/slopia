# 07 — Contexto Ativo

> **Fase Atual:** **Fase 4 Concluída — Iniciando Fase 5 (Mundo Multi-Andar em Dados, IA Tática de Bosses, Contas 1:N, PvP Corpse & Economia ACID)**  
> **Última atualização:** 2026-12-24

## 1. Decisões Arquiteturais Travadas pelo Usuário
1. **Identidade (`1.A`):** Origem/Fonte de Poder Dupla + Individualidade Inata Única (Fontes de Poder originais em dados substituindo as antigas 36 classes mistas).
2. **IA (`2`):** **Sem IA no servidor**; LLM local (`Ollama`) e referências às 18 obras ficam exclusivamente em `tools/ApprovalStudio` (privado).
3. **Combate (`3`):** **100% grid-discreto em tempo real igual ao Tibia** (`sqm`, body-block, diagonal `2×`, *Target Lock*, auto-attack, ondas/feixes/crosshair e grupos de exaustão).
4. **Arte (`4`):** Reaproveitar integralmente as sprites de `PixelArt/` e `data/sprites/` para mundo, paredes, objetos, itens, heróis/Paperdoll, NPCs e monstros — **exceto** efeitos visuais (VFX) de skills, que são 100% procedurais próprios.
5. **Workspace (`5`):** Utilizar a pasta atual, mantendo o antigo projeto em turnos arquivado em `backup-v6-turnos/` (ignorado no Git para manter histórico limpo de IP, preservando `PixelArt/` na raiz).

## 2. Entregas Concluídas na Fase 0
- [x] Arquivar projeto v6.5 baseado em turnos em `backup-v6-turnos/` preservando `PixelArt/` (393.688 sprites) e `data/sprites/`.
- [x] Atualizar `.gitignore`, `AGENTS.md`, `Directory.Build.props` (`TreatWarningsAsErrors=true`) e `memory-bank/00..07`.
- [x] Estruturar nova solution `Slopia.sln` (`Slopia.Contracts`, `Slopia.Content`, `Slopia.Simulation`, `Slopia.Server`, `Slopia.Client`, `tools/ApprovalStudio`, `tests/Slopia.Tests`).
- [x] Implementar protocolo binário TCP (`PacketCodec`), schemas data-driven (`ContentSchemaValidator`), glossário `i18n` (`GlossaryCatalog`), hot-reload atômico entre ticks (`HotReloadContentStore`), grid 3D determinístico + LoS (`WorldGrid3D`, `TileMaskGeometry`), calculador de Índice de Poder assimétrico (`PowerIndexCalculator`), ponte gráfica (`SpritePackLoader` Zero-LOH + `ProceduralSkillVfxSynthesizer`), scanner anti-IP (`IpLeakScanner`), persistência relacional assíncrona (`RelationalAccountStore` `accounts 1:N characters`) e suíte `xUnit` (`10/10` aprovados, `0` avisos, `0` erros).
- [x] Documentar em `docs/00-overview.md`, `docs/01-data-schemas.md` e `docs/02-approval-pipeline.md`.
