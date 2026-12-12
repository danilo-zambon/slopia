# 07 — Contexto Ativo (Estado Atual do Projeto)

> **Fase Atual:** Fase 0 Concluída → Pronto para Iniciar **Fase 1 (Scaffolding `Slopia.sln` + Vertical Slice)**  
> **Última atualização:** 2026-12-11

## 1. O Que Foi Concluído Recentemente
- Inspeção do ambiente (`.NET SDK 10.0.405` instalado, Git configurado).
- Aprovação do plano inicial de arquitetura, IA local, game design e roadmap (`implementation_plan.md`).
- Criação e atualização completa do **Memory Bank** (`memory-bank/00` a `07`) e do protocolo `AGENTS.md`.
- Definição de todas as **5 decisões estruturais** do projeto (ver tabela abaixo).

## 2. Decisões Estruturais Fechadas

| # | Decisão | Escolha Definitiva |
| :--- | :--- | :--- |
| 1 | **Stack / Linguagem** | **C# / .NET** (`.NET SDK 10.0.405` instalado; solution `Slopia.sln`) |
| 2 | **Renderização ASCII** | **Janela Gráfica ASCII dedicada com `SadConsole` (MonoGame)** — 60 FPS, fonte quadrada consistente e UX idêntica em Windows e Linux |
| 3 | **Hardware-alvo da IA Local** | **RTX 5060 Ti 16 GB VRAM** — baseline `Ollama` + `Qwen2.5-14B-Instruct` (`Q4_K_M`, contexto 8k–16k) |
| 4 | **Regras de PvP** | **Duelos consensuais** (sem perda) + **Zonas de PvP aberto** com **drop parcial de itens ao morrer** em `Corpse Container` + **Combat Lock** (estilo Tibia) |
| 5 | **Idioma do Jogo e da IA** | **Apenas Português (PT-BR)** (chaves JSON/enums da Effect DSL permanecem em inglês técnico) |

## 3. Próximos Passos Imediatos (Início da Fase 1)
1. Inicializar a solution `Slopia.sln` com os projetos `Slopia.Core`, `Slopia.Server`, `Slopia.Client` (SadConsole), `Slopia.AI` e `Slopia.Tests` (validando compatibilidade dos pacotes `SadConsole` / `MonoGame` com `.NET 10` ou multi-target `net9.0`/`net8.0` se necessário).
2. Implementar o **Vertical Slice da Fase 1**:
   - Servidor autoritativo com tick loop de 20 Hz + WebSocket gateway + SQLite WAL base.
   - Mapa ASCII simples com 2 clientes conectados andando e vendo um ao outro em tempo real.
   - Combate **BTA** inicial contra monstro de teste com marcador de batalha visível (`⚔`) e entrada de aliado no meio da batalha.
3. Criar testes unitários iniciais (`Slopia.Tests`) cobrindo tick BTA e contratos do protocolo.

## 4. Riscos Monitorados
- **Compatibilidade de versão do MonoGame/SadConsole com `.NET 10`:** Verificar na criação da Fase 1 se `SadConsole.Host.MonoGame` compila diretamente em `net10.0` ou se é mais seguro fixar o target em `net8.0`/`net9.0` (ambos suportados pelo SDK 10).
- **Latência de LLM local:** Mitigado por design via filas assíncronas, pools pré-gerados, Bestiário em cache, streaming de diálogo e *Identificar Item* (ver `04-ai-architecture.md`).
- **Integridade de itens em PvP (estilo Tibia) e Trocas:** Exigir transações atômicas SQLite e Combat Lock no servidor desde a implementação de inventário/PvP.
