# AGENTS.md — Projeto Slopia

Este repositório utiliza um **Memory Bank** estruturado em [`memory-bank/`](./memory-bank/) como fonte única de verdade para arquitetura, game design, regras de IA local, roadmap e contexto ativo.

## Protocolo Obrigatório para Sessões de Desenvolvimento

1. **Antes de planejar ou alterar código**, leia pelo menos:
   - [`memory-bank/07-active-context.md`](./memory-bank/07-active-context.md) — estado atual, decisões pendentes e próximos passos.
   - [`memory-bank/06-dos-and-donts.md`](./memory-bank/06-dos-and-donts.md) — regras invioláveis e antipadrões proibidos.
2. **Consulte o documento do domínio correspondente** antes de implementar qualquer sistema:
   - Visão e escopo: [`memory-bank/00-project-brief.md`](./memory-bank/00-project-brief.md)
   - Arquitetura cliente-servidor e rede: [`memory-bank/01-architecture.md`](./memory-bank/01-architecture.md)
   - Stack tecnológica e dependências: [`memory-bank/02-tech-stack.md`](./memory-bank/02-tech-stack.md)
   - Regras de RPG, BTA, classes, economia e raids: [`memory-bank/03-game-design.md`](./memory-bank/03-game-design.md)
   - IA local, prompts, Effect DSL e guardrails: [`memory-bank/04-ai-architecture.md`](./memory-bank/04-ai-architecture.md)
   - Fases e marcos do projeto: [`memory-bank/05-roadmap.md`](./memory-bank/05-roadmap.md)
3. **Ao concluir um marco ou tomar uma decisão arquitetural**, atualize imediatamente `07-active-context.md` e o documento específico afetado.
4. **Regra de Ouro:** Nunca implemente features que violem [`06-dos-and-donts.md`](./memory-bank/06-dos-and-donts.md) (ex: bloquear o tick loop do servidor aguardando resposta de LLM, confiar em cálculos do cliente ou deixar a IA alterar preços/dano sem validação determinística).
5. **Versionamento Contínuo:** Ao concluir cada entrega, marco ou correção validada (build `Release` com 0 erros/avisos e suíte `xUnit` aprovada), faça **`git commit` e `git push` automaticamente** com mensagens semânticas (Conventional Commits) em entregas menores e mais frequentes.
