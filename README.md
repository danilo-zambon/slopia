# Slopia — RPG ASCII Multiplayer (Windows & Linux)

RPG desktop cliente-servidor inspirado em *Final Fantasy VII* (stats + combate **BTA**) e *Minecraft Dedicated Server*, renderizado em ASCII com **SadConsole (MonoGame)** em **C# / .NET 10**, com **IA generativa local** rodando exclusivamente ao lado do servidor (`Ollama` / `llama.cpp`).

Consulte [`AGENTS.md`](./AGENTS.md) e [`memory-bank/`](./memory-bank/) para a arquitetura completa, game design, regras de IA e roadmap.

## Como Rodar (Fase 3 — IA Local + Núcleo RPG)

### Pré-requisitos
- [.NET 10 SDK](https://dotnet.microsoft.com/) (Windows ou Linux)
- *(Opcional para IA generativa real)* [Ollama](https://ollama.com/) com `ollama pull qwen2.5:14b` (ideal para RTX 5060 Ti 16 GB). **Se o Ollama estiver offline, o servidor usa automaticamente o Fallback Procedural Balanceado sem travar.**

### 1. Iniciar o Servidor Dedicado
```bash
dotnet run --project src/Slopia.Server
```
Variáveis opcionais:
- `SLOPIA_PORT` (padrão `5050`)
- `SLOPIA_DB_PATH` (padrão `worlds/default/slopia.db`)
- `SLOPIA_AI_URL` (padrão `http://127.0.0.1:11434`)
- `SLOPIA_AI_MODEL` (padrão `qwen2.5:14b`)
- `SLOPIA_AI_ENABLED` (`true`/`false`)

Endpoints:
- WebSocket: `ws://127.0.0.1:5050/ws`
- Healthcheck (inclui status da IA, fila, Bestiário e pool de itens): `http://127.0.0.1:5050/health`

### 2. Abrir Um ou Mais Clientes ASCII (Teste Cooperativo)
```bash
dotnet run --project src/Slopia.Client -- --name Danilo --class cronomante --autoconnect
dotnet run --project src/Slopia.Client -- --name Aliado --class guardiao --autoconnect
```

### 3. Controles no Jogo
- **Exploração:** `WASD` / `Setas` mover | `[E]` atacar monstro, **entrar em batalha aliada (`X` pulsante)** ou descansar na Vila Segura | `[ENTER]` chat global.
- **Menus RPG:**
  - `[I]` **Equipamentos (9 Slots)** & Inventário (`TAB` alterna slots/mochila, `ENTER` equipa/desequipa, **`[R]` Identificar relíquias seladas com IA!**).
  - `[C]` **Ficha de Personagem & Atributos FF7** (`1`..`6` alocam pontos ganhos ao subir de nível).
  - `[K]` **Árvores de Habilidades (Tiers 1–5)** (`ENTER` desbloqueia nós com pontos de skill).
- **Combate BTA:** `[1]` Atacar | `[2]` Defender | `[3]` Fugir | `[4]`..`[9]` Conjurar **Skills da Effect DSL** | `[TAB]` Trocar alvo.

### 4. Executar Testes Automatizados
```bash
dotnet test tests/Slopia.Tests/Slopia.Tests.csproj
```
