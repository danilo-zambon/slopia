# Slopia — RPG ASCII Multiplayer (Windows & Linux)

RPG desktop cliente-servidor inspirado em *Final Fantasy VII* (stats + combate **BTA**) e *Minecraft Dedicated Server*, renderizado em ASCII com **SadConsole (MonoGame)** em **C# / .NET 10**, projetado para integração com **IA generativa local** exclusivamente no servidor.

Consulte [`AGENTS.md`](./AGENTS.md) e [`memory-bank/`](./memory-bank/) para a arquitetura completa, game design, regras de IA e roadmap.

## Como Rodar (Fase 2 — Núcleo RPG)

### Pré-requisitos
- [.NET 10 SDK](https://dotnet.microsoft.com/) (Windows ou Linux)

### 1. Iniciar o Servidor Dedicado
```bash
dotnet run --project src/Slopia.Server
```
- WebSocket: `ws://127.0.0.1:5050/ws`
- Healthcheck: `http://127.0.0.1:5050/health`
- Persistência SQLite (WAL): criada automaticamente em `worlds/default/slopia.db` (personalizável via `SLOPIA_DB_PATH` e `SLOPIA_PORT`).

### 2. Abrir Um ou Mais Clientes ASCII (Teste Cooperativo)
Você pode escolher a **Classe Especializada** na tela inicial (`guerreiro`, `ladino`, `mago`, `clerigo`, `guardiao`, `cacador`, `necromante`, `cronomante`) ou passar por argumento:
```bash
dotnet run --project src/Slopia.Client -- --name Danilo --class cronomante --autoconnect
dotnet run --project src/Slopia.Client -- --name Aliado --class guardiao --autoconnect
```
*(Ao criar um personagem novo, o servidor sorteia automaticamente a **Classe de Nascença** e distribui **15 pontos de atributo aleatórios** sobre o piso base 5!)*

### 3. Controles no Jogo
- **Exploração:** `WASD` / `Setas` mover | `[E]` atacar monstro, **entrar em batalha aliada (`X` pulsante)** ou descansar na Vila Segura | `[ENTER]` chat global.
- **Menus RPG:**
  - `[I]` **Equipamentos (9 Slots)** & Inventário (`TAB` alterna slots/mochila, `ENTER` equipa/desequipa com regras 1H/2H/Dual-Wield).
  - `[C]` **Ficha de Personagem & Atributos FF7** (`1`..`6` alocam pontos ganhos ao subir de nível).
  - `[K]` **Árvores de Habilidades** (2 classes; `ENTER` desbloqueia nós com pontos de skill).
- **Combate BTA:** `[1]` Atacar | `[2]` Defender | `[3]` Fugir | `[4]`..`[9]` Conjurar **Skills da Effect DSL** | `[TAB]` Trocar alvo.

### 4. Executar Testes Automatizados
```bash
dotnet test Slopia.sln
```
