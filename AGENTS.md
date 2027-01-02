# AGENTS.md — Projeto Slopia (Núcleo Tempo Real v7+)

Este repositório utiliza um **Memory Bank** estruturado em [`memory-bank/`](./memory-bank/) e documentação técnica enxuta em [`docs/`](./docs/) como fonte única de verdade para arquitetura tempo real estilo Tibia, conteúdo data-driven, fidelidade/assimetria de poder e pipeline privado de aprovação.

> O projeto legado em turnos (v6.5) está arquivado localmente em `backup-v6-turnos/` apenas para consulta histórica.

## Protocolo Obrigatório para Sessões de Desenvolvimento

1. **Antes de planejar ou alterar código**, leia pelo menos:
   - [`memory-bank/07-active-context.md`](./memory-bank/07-active-context.md) — estado atual, decisões travadas e próximos passos.
   - [`memory-bank/06-dos-and-donts.md`](./memory-bank/06-dos-and-donts.md) — regras invioláveis e antipadrões proibidos.
2. **Consulte o documento do domínio correspondente** antes de implementar qualquer sistema:
   - Visão e escopo: [`memory-bank/00-project-brief.md`](./memory-bank/00-project-brief.md)
   - Arquitetura cliente-servidor TCP e simulação 20 Hz: [`memory-bank/01-architecture.md`](./memory-bank/01-architecture.md)
   - Stack tecnológica e arte (`PixelArt/` + VFX procedurais): [`memory-bank/02-tech-stack.md`](./memory-bank/02-tech-stack.md)
   - Combate tempo real estilo Tibia, Fontes de Poder, Individualidades e Índice de Poder: [`memory-bank/03-game-design.md`](./memory-bank/03-game-design.md)
   - Software Privado de Aprovação, IA offline, Effect DSL espacial e anti-IP: [`memory-bank/04-ai-architecture.md`](./memory-bank/04-ai-architecture.md)
   - Fases e marcos do projeto: [`memory-bank/05-roadmap.md`](./memory-bank/05-roadmap.md)
3. **Ao concluir um marco ou tomar uma decisão arquitetural**, atualize imediatamente `07-active-context.md`, o documento afetado e `docs/`.
4. **Regras Invioláveis:**
   - Servidor 100% autoritativo e determinístico (cliente nunca decide dano, loot, acerto ou movimento válido).
   - Conteúdo é dado, não código (`data/` versionado + *Content Bundles* com hot-reload entre ticks sem novo deploy).
   - Zero IA em runtime no servidor e nunca executar código gerado por IA (IA só produz JSON validado por schema dentro de `tools/ApprovalStudio`).
   - Termos do universo ficam em glossário/`i18n`. Nomes de obras, personagens ou técnicas originais jamais aparecem no jogo.
   - **Padrão Oficial de Geração de Sprites e VFX (Gerador Local Offline):** Toda e qualquer geração de sprites (criaturas, invocações, animações de andar, itens, equipamentos, cenários e VFX de skills em `data/sprites/vfx/` e `data/sprites/summons/`) deve usar **por padrão o gerador local offline (`tools/local-image-gen/generate_slopia_local.py`, ComfyUI + Qwen-Image-Edit-2511 na GPU local)**, nunca reutilizando efeitos mágicos de `PixelArt/` ou `otsp`. Geradores em nuvem/externos (ex.: Nano Banana) são **exceção estrita** e só podem ser usados quando explicitamente solicitados pelo usuário. Usar sprites existentes em `PixelArt/` e `data/sprites/` apenas para mundo, itens, heróis, NPCs e monstros já catalogados.
   - **Auditoria Obrigatória de Impacto em Todo o Sistema:** Sempre que um recurso, modelo, atributo, regra de combate ou contrato existente for alterado ou expandido, **varrer toda a base de código** (`src/`, `tools/`, `data/`, `tests/`) para localizar e atualizar **todos os sistemas dependentes** que consumiam o comportamento antigo (skills especiais, invocações, equipamentos, clãs, simuladores, UI, persistência e testes) antes de encerrar a entrega.
5. **Versionamento Contínuo:** Ao concluir cada entrega validada (`dotnet build -c Release` com 0 erros/avisos e suíte `xUnit` aprovada), faça **`git commit` e `git push` automaticamente** com mensagens semânticas (Conventional Commits) em entregas pequenas.
