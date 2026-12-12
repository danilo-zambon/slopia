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

### 2. Abrir Um ou Mais Clientes ASCII/Qud (Escala 4K + Mouse + Loop Hero)
```bash
dotnet run --project src/Slopia.Client -- --name Danilo --class guardiao --autoconnect
# Opcional para 4K: --scale 3 (padrão é --scale 2 = 1600x1408 px; pressione [F11] para Tela Cheia)
dotnet run --project src/Slopia.Client -- --name Aliado --class cronomante --scale 2 --autoconnect
```

### 3. Controles no Jogo (Mouse & Teclado)
- **Escala 4K & Tela Cheia:** Abre em escala `2×` (`1600×1408` px) redimensionável (`Fit`); pressione **`[F11]`** (ou botão `[F11] Tela`) para Tela Cheia nítida em 4K, ou passe `--scale 1|2|3`.
- **Mouse Completo:** Clique/segure no mapa para caminhar ou clique direto em NPCs, Monstros, Baús (`$`), Portais (`O`), Corpos (`%`) e Batalhas para interagir; clique direito interage; passe o mouse para inspecionar; no combate, clique nos inimigos no **Palco Loop Hero** para mirar; todos os menus, abas de chat e listas suportam clique e scroll.
- **Visual Caves of Qud & Animações:** Tileset pixel-art `16×16` vivo com ondas de água, partículas por bioma e combate animado estilo *Loop Hero* (`[V]` alterna **Qud 16px** / **ASCII**).
- **20 Classes Únicas & Classe Aleatória:** *Treinador de Bestas*, *Paladino*, *Monge*, *Feiticeiro*, *Bardo*, *Arqueiro*, *Assassino*, *Xamã*, *Ilusionista*, *Ninja*, *Bárbaro*, *Pirata*, *Guerreiro*, *Ladino*, *Mago*, *Clérigo*, *Guardião*, *Caçador*, *Necromante* e *Cronomante* — cada uma com mecânicas únicas e opção de **sorteio aleatório** na criação de personagem.
- **Teia de Habilidades 10×10 (200 Nós) + Raridades + Equipar Máx. 10 Ativas:** 200 nós únicos (`10×10` horizontal + vertical por classe × 2 árvores) irradiando do centro `(4,4)` em todas as direções (estilo *Path of Exile*), sistema de **Raridade** (`Comum` incluindo técnicas modestas → `Mítica` → **`ANOMALIA` ultra-rara**), **nomes rolando (marquee)** nos cartões, **equipamento de até 10 habilidades ativas** salvo no SQLite e grade `2×5` clicável na arena BTA com animações próprias para cada tipo de habilidade!
- **Combate BTA (Fila de 3 Ações + Auto-Battle):** `[1]` Atacar | `[2]` Defender | `[3]` Fugir | **`[0]` Interromper Telegraph** | `[4]..[9]` Skills da Effect DSL | **`[A]` Auto-Battle (desligado por padrão)** | `[Backspace]` ou `[Limpar]` limpa os 3 slots da fila | `[TAB]` ou clique no inimigo troca o alvo.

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

### CI/CD e GitHub Releases (Semantic Versioning)

O repositório conta com workflows automatizados em `.github/workflows/`:

- **CI (`ci.yml`):** Executa restore, build `Release` e testes `xUnit` em `ubuntu-latest` e `windows-latest` a cada `push` ou `pull_request` em `main`.
- **Release (`release.yml`):** Valida a versão em **SemVer 2.0.0**, executa build e testes em Linux e Windows, publica pacotes self-contained de **`Slopia.Server`** e **`Slopia.Client`** para `win-x64` (`.zip`) e `linux-x64` (`.tar.gz`), gera `SHA256SUMS.txt` e cria a **GitHub Release** com notas automáticas (`.github/release.yml`).

**Como publicar uma nova Release:**
1. **Via tag Git (SemVer):**
   ```bash
   git tag v2.1.0
   git push origin v2.1.0
   # Suporta também pre-releases, ex: v2.2.0-rc.1 (marcadas automaticamente como Pre-release)
   ```
2. **Manualmente pela aba Actions (`Release — Build, Test & Publish` → `Run workflow`):**
   - Escolha `bump` (`patch`, `minor`, `major` para calcular a próxima tag automaticamente a partir da última release, ou `custom` para informar a versão manualmente), com opções de `prerelease` e `draft`.

---

## Testes Automatizados
```bash
dotnet test tests/Slopia.Tests/Slopia.Tests.csproj
```
Suíte completa `xUnit` (**42/42 testes** cobrindo 20 classes únicas + opção aleatória, Teia 10×10 de 200 nós + raridades + Anomalias ultra-raras + sistema de equipar máx. 10 habilidades ativas no SQLite + Invocação/Transformação/Roubo de Técnica/VFX por habilidade + traduções PT-BR, BTA + fila de 3 ações + Auto-Battle, Effect DSL, Classe Dupla, 9 slots, IA local + Power Budget Gate, Social/Party/Trade ACID, PvP + Trava de Combate + Amuleto de Proteção, NPCs reativos + Economia determinística, World Director, Masmorras Lv 1–100, Raides multi-fase com Telegraphs/Interrupção/Tesouro Mítico, auditoria de balanceamento Lv 1–100 e teste de carga 20 Hz).
