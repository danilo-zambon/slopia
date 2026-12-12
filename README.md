# Slopia — RPG ASCII Multiplayer (Windows & Linux)

RPG desktop cliente-servidor inspirado em *Final Fantasy VII* (stats + combate **BTA**) e *Minecraft Dedicated Server*, renderizado em ASCII com **SadConsole (MonoGame)** em **C# / .NET 10**, projetado para integração com **IA generativa local** exclusivamente no servidor.

Consulte [`AGENTS.md`](./AGENTS.md) e [`memory-bank/`](./memory-bank/) para a arquitetura completa, game design, regras de IA e roadmap.

## Como Rodar (Fase 1 — Vertical Slice)

### Pré-requisitos
- [.NET 10 SDK](https://dotnet.microsoft.com/) (Windows ou Linux)

### 1. Iniciar o Servidor Dedicado
```bash
dotnet run --project src/Slopia.Server
```
- WebSocket: `ws://127.0.0.1:5050/ws`
- Healthcheck: `http://127.0.0.1:5050/health`
- Persistência SQLite (WAL): criada automaticamente em `worlds/default/slopia.db` (personalizável via variável `SLOPIA_DB_PATH` e porta via `SLOPIA_PORT`).

### 2. Abrir Dois Clientes ASCII (Teste Cooperativo)
Em dois terminais separados:
```bash
dotnet run --project src/Slopia.Client -- --name Danilo --autoconnect
dotnet run --project src/Slopia.Client -- --name Aliado --autoconnect
```

### 3. Controles no Jogo
- **Exploração:** `WASD` ou `Setas` para andar | `E` (ou `Espaço`) para atacar monstro próximo, **entrar em batalha aliada visível (`X` pulsante)** ou descansar na Vila Segura | `Enter` para chat global.
- **Combate BTA:** `[1]` Atacar | `[2]` Defender | `[3]` Fugir | `Tab` trocar alvo (você pode pré-selecionar a ação antes mesmo de a barra BTA completar 100%!).

### 4. Executar Testes Automatizados
```bash
dotnet test Slopia.sln
```
