# Slopia — RPG ASCII Multiplayer (Windows & Linux)

RPG desktop cliente-servidor 100% em **Português (PT-BR)** inspirado em *Final Fantasy VII* (stats + combate **BTA**), *Tibia* (PvP aberto com Combat Lock e Corpse Container) e *Minecraft Dedicated Server*, renderizado em ASCII com **SadConsole (MonoGame DesktopGL)** em **C# / .NET 10**, com **IA generativa local** rodando exclusivamente ao lado do servidor (`Ollama` / `llama.cpp`).

Consulte [`AGENTS.md`](./AGENTS.md) e [`memory-bank/`](./memory-bank/) para a arquitetura completa, game design, regras de IA e histórico das Fases 0–5.

---

## Principais Sistemas Implementados (Fases 0–5 Concluídas)
- **Servidor Dedicado Autoritativo (`20 Hz`):** WebSockets + SQLite em modo WAL com transações ACID (`players`, `bestiary_templates`, `ai_item_pool`, `player_skill_trees`, `npc_memories`, `economy_ledger`, `corpses`, `world_state`, `raid_progress`).
- **Núcleo RPG FF7 (Lv 1–100):** 6 stats primários (`STR/VIT/MAG/SPR/DEX/LCK`), 15 pontos aleatórios iniciais, 8 classes base PT-BR em `data/classes/classes.json`, **Classe Dupla** (Nascença aleatória + Especializada escolhida), 9 slots de equipamento (1H/2H/Escudo/Dual-Wield + 2 anéis + Amuleto), **Effect DSL v1** e status FF7.
- **IA Local Assíncrona (Zero Lag):** Prompts em 6 camadas (`data/ai-prompts/00..05`), proteção `<player_utterance>` anti-prompt-injection, `PowerBudgetValidator`, `[R] Identificar Item`, Bestiário Evolutivo, Skill Trees T2–T5, diálogos de NPC e fallback determinístico automático se o Ollama estiver offline.
- **Mundo Vivo, Social & PvP Tibia:** Chat segmentado (`Global/Local/Party/Whisper`), Party, Troca Segura em 2 etapas (`Lock + Confirm` ACID), Duelos consensuais, Fronteira PvP Aberta com **Combat Lock (`30s`)**, **Amuleto de Proteção** (*Amulet of Loss*) e `Corpse Container` saqueável (`%`), NPCs reativos com memória/reputação (`-100..+100`), motor econômico determinístico e **World Director** (*Invasão de Cidade*, *Queda de Meteoro*, *NPC em Perigo*).
- **Endgame (Masmorras & Raids):** 10 faixas de **Masmorras Temáticas** instanciadas (`Lv 1-10` .. `Lv 91-100`) com salas, baús (`$`), armadilhas (`!`), escala dinâmica por Party e Boss final; 4 **Raids Endgame** (`Lv 40, 60, 80, 100`) para 4–8+ jogadores com **Threat/Aggro**, múltiplas fases, **Telegraphs `[CONJURANDO: ...]`**, mecânica de **Interrupção (`[0]`)** e loot **Mítico**.

---

## Como Executar em Desenvolvimento

### Pré-requisitos
- [.NET 10 SDK](https://dotnet.microsoft.com/) (Windows 10/11 ou Linux x64)
- *(Opcional para IA generativa real)* [Ollama](https://ollama.com/) com `ollama pull qwen2.5:14b` (baseline RTX 5060 Ti 16 GB). **Se o Ollama estiver offline, o servidor usa automaticamente o Fallback Procedural Balanceado.**
- *(Linux)* Bibliotecas DesktopGL padrão (`libSDL2`, `libopenal1` / OpenGL).

### 1. Iniciar o Servidor Dedicado
```bash
dotnet run --project src/Slopia.Server
```
Variáveis de ambiente opcionais:
- `SLOPIA_PORT` (padrão `5050`)
- `SLOPIA_DB_PATH` (padrão `worlds/default/slopia.db`)
- `SLOPIA_AI_URL` (padrão `http://127.0.0.1:11434`)
- `SLOPIA_AI_MODEL` (padrão `qwen2.5:14b`)
- `SLOPIA_AI_ENABLED` (`true` | `false`)
- `SLOPIA_AI_TIMEOUT` (padrão `30` segundos)

Endpoints:
- WebSocket: `ws://127.0.0.1:5050/ws`
- Healthcheck: `http://127.0.0.1:5050/health`

### 2. Abrir Um ou Mais Clientes ASCII (Multiplayer Co-op / Raid / PvP)
```bash
dotnet run --project src/Slopia.Client -- --name Danilo --class guardiao --autoconnect
dotnet run --project src/Slopia.Client -- --name Aliado --class cronomante --autoconnect
```

### 3. Controles no Jogo (Mouse & Teclado)
- **Mouse Completo:** Clique/segure no mapa para caminhar ou clique direto em NPCs, Monstros, Baús (`$`), Portais (`O`), Corpos (`%`) e Batalhas para interagir; clique direito interage; passe o mouse para inspecionar; todos os menus, abas de chat, lojas, inventário, troca e ações de combate são clicáveis (com scroll da roda do mouse nas listas).
- **Visual Caves of Qud:** Tileset pixel-art `16×16` ativado por padrão (`[V]` alterna entre **Qud 16px** e **ASCII Clássico**).
- **Exploração:** `WASD` / `Setas` ou clique no mapa | `[E]` / `Espaço` / clique direito interagir.
- **Menus:**
  - `[I]` **Equipamentos (9 Slots) & Mochila** (`TAB` alterna, `ENTER` ou clique equipa/usa consumível, `[R]` Identificar relíquia com IA).
  - `[C]` **Ficha & Stats FF7** (`1..6` ou botões `+1`).
  - `[K]` **Árvores de Habilidades** (`ENTER` ou clique desbloqueia nós T1–T5).
  - `[P]` **Social, Party, Duelos & PvP Aberto** (`1..6` ou botões clicáveis).
  - `[T]` **Troca Segura em 2 Etapas** (clique nos itens, `-10g`/`+10g`, `[L]` Travar, `[F]` Confirmar).
  - `[M]` **Masmorras Temáticas (Lv 1–100) & Raids Endgame (Lv 40/60/80/100)** (`TAB` alterna, `ENTER` ou clique entrar, `[X]` sair da instância).
  - `[ENTER]` **Chat Segmentado** (`TAB` ou abas clicáveis `Global`/`Local`/`Grupo`; comandos `/g`, `/l`, `/p`, `/w Nome msg`, `/masmorra`, `/raid`, `/sair`, `/evento`).
- **Combate BTA (Fila de até 3 Ações):** `[1]` Atacar | `[2]` Defender | `[3]` Fugir | **`[0]` Interromper Telegraph** | `[4]..[9]` Skills da Effect DSL | `[Backspace]` ou `[Limpar]` limpa a fila de 3 ações | `[TAB]` ou clique no inimigo troca o alvo.

---

## Empacotamento Cross-Platform (Windows & Linux)

Para gerar distribuições self-contained prontas em `publish/<rid>/slopia-server` e `publish/<rid>/slopia-client`:

**Windows (PowerShell):**
```powershell
.\scripts\publish.ps1
# ou apenas Windows:
.\scripts\publish.ps1 -Runtimes @("win-x64")
```

**Linux (Bash):**
```bash
chmod +x scripts/publish.sh
./scripts/publish.sh
# ou apenas Linux:
./scripts/publish.sh linux-x64
```

**Executando os binários publicados:**
- Windows: `.\publish\win-x64\slopia-server\Slopia.Server.exe` e `.\publish\win-x64\slopia-client\Slopia.Client.exe`
- Linux: `./publish/linux-x64/slopia-server/Slopia.Server` e `./publish/linux-x64/slopia-client/Slopia.Client`

---

## Testes Automatizados
```bash
dotnet test tests/Slopia.Tests/Slopia.Tests.csproj
```
Suíte completa `xUnit` (**33/33 testes** cobrindo BTA + fila de 3 ações, Effect DSL, Classe Dupla, 9 slots, IA local + Power Budget Gate, Social/Party/Trade ACID, PvP estilo Tibia + Combat Lock + Amuleto de Proteção, NPCs reativos + Economia determinística, World Director, Masmorras Lv 1–100, Raids multi-fase com Telegraphs/Interrupt/Loot Mítico, auditoria de balanceamento Lv 1–100 e teste de carga 20 Hz).
