# 07 — Contexto Ativo (Estado Atual do Projeto)

> **Fase Atual:** Fase 1 Concluída → Pronto para Iniciar **Fase 2 (Núcleo RPG: FF7, Classes Duplas, 9 Slots e Effect DSL v1)**  
> **Última atualização:** 2026-12-12

## 1. O Que Foi Concluído Recentemente
- **Fase 0 (commit `6993d1a`):** Memory Bank completo (`00`–`07`), `AGENTS.md`, `.gitignore` e fechamento das 5 decisões estruturais.
- **Fase 1 (Vertical Slice Jogável):**
  - Solução `Slopia.sln` criada em `.NET 10` (`Slopia.Core`, `Slopia.AI`, `Slopia.Server`, `Slopia.Client`, `Slopia.Tests`).
  - `Slopia.Core`: Stats FF7 (com rolagem inicial de 15 pontos aleatórios sobre piso 5), modelos de mundo/batalha, protocolo polimórfico JSON e motor determinístico `BtaEngine` (BTA `0..1000`, pré-seleção de ações, entrada de aliados mid-battle e proteção anti-AFK).
  - `Slopia.Server`: Servidor ASP.NET Core WebSocket (`/ws` + `/health`), tick loop autoritativo fixo de **20 Hz**, persistência **SQLite em modo WAL**, gerador procedural de mapa ASCII (Vila Segura + Terras PvE + Fronteira PvP) e simulação multiplayer completa.
  - `Slopia.Client`: Janela gráfica ASCII dedicada em **SadConsole 10.10.1 + MonoGame DesktopGL** (Windows & Linux) com tela de conexão, mapa ASCII colorido, marcadores de batalha pulsantes (`X`), arena BTA interativa (`[1]` Atacar, `[2]` Defender, `[3]` Fugir, `[Tab]` Alvo), HUD FF7 e chat global.
  - `Slopia.Tests`: **7/7 testes xUnit aprovados** (incluindo integração de 2 jogadores cooperando em batalha BTA + persistência SQLite) e smoke test real do servidor + WebSocket validado.

## 2. Decisões Estruturais Fechadas

| # | Decisão | Escolha Definitiva |
| :--- | :--- | :--- |
| 1 | **Stack / Linguagem** | **C# / .NET 10** (`Slopia.sln`) |
| 2 | **Renderização ASCII** | **SadConsole 10.10.1 + MonoGame.Framework.DesktopGL** (janela gráfica ASCII 60 FPS Windows/Linux) |
| 3 | **Hardware-alvo da IA Local** | **RTX 5060 Ti 16 GB VRAM** (`Ollama` + `Qwen2.5-14B-Instruct` `Q4_K_M`) |
| 4 | **Regras de PvP** | **Duelos consensuais** + **Zonas de PvP aberto** com drop parcial de itens + Combat Lock (estilo Tibia) |
| 5 | **Idioma** | **Apenas Português (PT-BR)** |

## 3. Como Executar o Vertical Slice (Fase 1)
1. Subir o servidor dedicado:
   ```powershell
   dotnet run --project src/Slopia.Server
   ```
2. Abrir 1 ou 2 clientes ASCII (em terminais separados):
   ```powershell
   dotnet run --project src/Slopia.Client -- --name Danilo --autoconnect
   dotnet run --project src/Slopia.Client -- --name Aliado --autoconnect
   ```
3. Rodar testes:
   ```powershell
   dotnet test Slopia.sln
   ```

## 4. Próximos Passos Imediatos (Fase 2 — Núcleo RPG)
1. Criar catálogo data-driven das **8 classes base** em `data/classes/` (PT-BR) e fluxo de **criação de personagem** com Classe de Nascença (aleatória) + Classe Especializada (escolhida) + alocação manual de pontos de stat/skill do nível 1 ao 100.
2. Implementar o sistema de **9 slots de equipamento** (`2 mãos` com suporte 1H/2H/Escudo/Dual-Wield + capacete, armadura, calça, bota, 2 anéis, amuleto), inventário e raridades.
3. Implementar o executor determinístico da **Effect DSL v1** no `Slopia.Core` (suportando skills ativas/passivas, status FF7 como Haste/Slow/Burn/Poison/Barrier e consumo de MP) antes de conectar o LLM local na Fase 3.
4. Evoluir o gerador procedural de Overworld (biomas, múltiplas zonas/chunks e cidades).
