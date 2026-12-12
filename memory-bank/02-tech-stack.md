# 02 — Stack Tecnológica

> **Status:** Implementado e Validado (Fases 1–3 concluídas em `.NET 10`)  
> **Última atualização:** 2026-12-12

## 1. Requisitos de Plataforma e Idioma
- **Sistemas Operacionais Alvo:** Windows (10/11) e Linux (x86_64).
- **Idioma Único:** **Português (PT-BR)** em toda interface, lore, prompts, itens, skills, monstros e diálogos.
- **Distribuição:** Binários self-contained para `Slopia.Server` e `Slopia.Client` (Windows e Linux).
- **SDK Instalado no Ambiente de Desenvolvimento:** `.NET SDK 10.0.405` (`C:\Program Files\dotnet\sdk`).

---

## 2. Stack Principal Definida — C# / .NET + SadConsole

| Camada | Tecnologia Definida | Versão Validada / Justificativa |
| :--- | :--- | :--- |
| **Linguagem & Runtime** | **C# / .NET 10** (`net10.0` em todos os 5 projetos) | `.NET SDK 10.0.405` / Runtime `10.0.16` — 0 erros e 0 avisos no build completo. |
| **Cliente ASCII (Desktop)** | **SadConsole** (`SadConsole.Host.MonoGame` + `MonoGame.Framework.DesktopGL`) | `SadConsole 10.10.1` — janela gráfica ASCII 60 FPS Windows/Linux com fonte CP437 consistente e UI interativa. |
| **Rede (Cliente ↔ Servidor)** | **ASP.NET Core WebSockets** + `ClientWebSocket` + `System.Text.Json` | Protocolo polimórfico assíncrono em `/ws` + healthcheck `/health`. |
| **Banco de Dados** | **SQLite (modo WAL)** via `Microsoft.Data.Sqlite` | `Microsoft.Data.Sqlite 11.0.1` — portabilidade estilo Minecraft (`worlds/default/slopia.db`) com transações ACID e auto-migração. |
| **Testes Automatizados** | **xUnit** (`Slopia.Tests`) | `Microsoft.NET.Test.Sdk 18.13.0`, `xunit 2.9.3`, `xunit.runner.visualstudio 4.0.2` (**16/16 testes passando**). |

### Estrutura da Solution (`Slopia.sln`)
```text
slopia/
├── AGENTS.md
├── memory-bank/              # Fonte única de verdade documental
├── data/                     # Conteúdo data-driven (classes, balanceamento, prompts PT-BR)
│   ├── classes/
│   ├── balance/
│   └── ai-prompts/
├── src/
│   ├── Slopia.Core/          # Contratos, protocolo, enums, fórmulas FF7, Effect DSL
│   ├── Slopia.Server/        # Servidor autoritativo (20 Hz), BTA, procedural, economia, persistência
│   ├── Slopia.Client/        # Cliente desktop ASCII em SadConsole (Windows + Linux)
│   └── Slopia.AI/            # Integração Ollama/llama.cpp, ContextBuilder, fila assíncrona, Power Budget Gate
└── tests/
    └── Slopia.Tests/         # Testes unitários e de integração determinísticos
```

---

## 3. Stack de IA Local (Hardware-Alvo: RTX 5060 Ti 16 GB VRAM)

Com **16 GB de VRAM** dedicados no servidor/dev host, conseguimos rodar modelos de **12B a 14B quantizados (`Q4_K_M` / `Q5_K_M`)** totalmente na GPU com excelente qualidade em **Português (PT-BR)**, alta velocidade de tokens e janela de contexto folgada (`8k–16k`).

| Componente | Tecnologia Recomendada | Configuração / Observação |
| :--- | :--- | :--- |
| **Runtime LLM Local** | **Ollama** (padrão de desenvolvimento e uso fácil) ou **llama.cpp server** (opcional para gramáticas GBNF avançadas) | Acesso exclusivo do `Slopia.Server` via HTTP local (`http://127.0.0.1:11434/v1/chat/completions` — API OpenAI-compatível com `response_format` JSON Schema). |
| **Modelo Primário (16 GB VRAM)** | **`Qwen2.5-14B-Instruct` (`Q4_K_M`)** *(~9–10 GB VRAM + KV cache)* | Excelente aderência a JSON Schema estruturado, criatividade consistente em PT-BR e folga de VRAM para manter contexto de 8k–16k. |
| **Alternativa Narrativa (12B)** | **`Mistral-Nemo-12B-Instruct` (`Q4_K_M`)** ou **`Gemma-2-9B-It`** | Ótima fluidez de diálogo em PT-BR caso queira comparar estilo narrativo para NPCs. |
| **Modelo Secundário / Rápido** | **`Qwen2.5-7B-Instruct` (`Q4_K_M`)** | Opção de menor latência para hosts com 8 GB VRAM ou reabastecimento rápido de pools em background. |
| **Cliente HTTP em C#** | `HttpClient` tipado em `Slopia.AI` (com `Polly` ou retry manual + timeout + circuit breaker) | Sem dependências pesadas de frameworks de IA; controle total sobre schemas, timeouts e fallbacks determinísticos. |

---

## 4. Diretrizes de Cross-Platform (Windows + Linux)
- Nunca usar APIs exclusivas do Windows (ex: `System.Drawing`, caminhos com `\` hardcoded, P/Invoke Win32). Usar sempre `Path.Combine` e abstrações padrão do .NET.
- Empacotamento futuro via `dotnet publish -r win-x64 --self-contained` e `dotnet publish -r linux-x64 --self-contained`.
- Testar renderização SadConsole e fontes ASCII em ambos os sistemas antes do fechamento das fases principais.
