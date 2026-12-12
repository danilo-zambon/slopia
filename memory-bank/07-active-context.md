# 07 — Contexto Ativo (Estado Atual do Projeto)

> **Fase Atual:** Fase 2 Concluída → Pronto para Iniciar **Fase 3 (Camada de IA Local: Ollama/Qwen2.5-14B, Prompts, Power Budget Gate, Skill Trees, Itens e Bestiário)**  
> **Última atualização:** 2026-12-12

## 1. O Que Foi Concluído Recentemente
- **Fase 0 (`6993d1a`):** Memory Bank (`00`–`07`), `AGENTS.md`, `.gitignore` e fechamento das 5 decisões estruturais.
- **Fase 1 (`2470bd9`):** Vertical Slice jogável (Servidor 20 Hz + WebSockets + SQLite WAL + Cliente SadConsole + BTA cooperativo).
- **Fase 2 (Núcleo RPG Completo):**
  - **Catálogo Data-Driven (`data/classes/classes.json`):** 8 classes base em PT-BR (*Guerreiro, Ladino, Mago Arcano, Clérigo, Guardião, Caçador, Necromante, Cronomante*) com lore, afinidades, restrições temáticas (para contexto da IA na Fase 3) e árvores iniciais na Effect DSL v1.
  - **Classe Dupla & Progressão Lv 1–100:** Criação sorteando 15 pontos aleatórios + Classe de Nascença aleatória + Classe Especializada escolhida (com suporte a *Sangue Puro* ou *Híbrida*); cada nível concede `+1` ponto de Stat (`[C]`) e `+1` ponto de Skill (`[K]`).
  - **9 Slots de Equipamento & Raridades:** `MainHand`, `OffHand` (regras 1H/2H/Escudo/Dual-Wield `+2 DEX`), `Helmet`, `Armor`, `Pants`, `Boots`, `Ring1`, `Ring2`, `Amulet`; drops procedurais com raridades (`Comum`..`Mítico`) e efeitos DSL em itens Raros+.
  - **Effect DSL v1 + Status FF7 no `BtaEngine`:** Execução determinística de `Damage`, `Heal`, `RestoreMp`, `ApplyStatus`, `Dispel`, `Lifesteal`, `AtbShift`, `Shield`, `StatMod`, `ThreatMod` e `PassiveTrigger` (`OnHit`, `OnCrit`, `OnDamaged`, `OnKill`, `OnTurnStart`) + todos os status clássicos FF7 (`Haste`, `Slow`, `Stop`, `Poison`, `Burn`, `Regen`, `Barrier`, `MBarrier`, `Silence`, `Blind`, `Stun`).
  - **Overworld Procedural Multi-Bioma (`96×54`):** Vila Segura, Planícies, Floresta, Pântano, Deserto, Fronteira PvP e 3 Portais de Masmorra, com monstros escalados por bioma usando skills DSL.
  - **Cliente SadConsole:** Seletor de Classe Especializada no login, câmera centrada no jogador, painéis `[I]` Equipamentos/Inventário, `[C]` Ficha/Stats, `[K]` Árvores de Skills e atalhos `[4]..[9]` para conjurar skills DSL no combate BTA.
  - **Qualidade:** **11/11 testes xUnit aprovados** em `0,58s` (**0 avisos, 0 erros**).

## 2. Decisões Estruturais Fechadas

| # | Decisão | Escolha Definitiva |
| :--- | :--- | :--- |
| 1 | **Stack / Linguagem** | **C# / .NET 10** (`Slopia.sln`) |
| 2 | **Renderização ASCII** | **SadConsole 10.10.1 + MonoGame.Framework.DesktopGL** (60 FPS Windows/Linux) |
| 3 | **Hardware-alvo da IA Local** | **RTX 5060 Ti 16 GB VRAM** (`Ollama` + `Qwen2.5-14B-Instruct` `Q4_K_M`) |
| 4 | **Regras de PvP** | **Duelos consensuais** + **Zonas de PvP aberto** com drop parcial de itens + Combat Lock (estilo Tibia) |
| 5 | **Idioma** | **Apenas Português (PT-BR)** |

## 3. Próximos Passos Imediatos (Fase 3 — Camada de IA Local)
1. Implementar o cliente HTTP local em `Slopia.AI` compatível com OpenAI (`/v1/chat/completions` + JSON Schema) para `Ollama` / `llama.cpp` (com fallback limpo se Ollama estiver offline).
2. Criar o sistema de prompts em camadas em `data/ai-prompts/` (`system-core`, `skill-tree`, `item-effect`, `monster-skill`, `npc-dialogue`) + `PromptContextBuilder`.
3. Implementar o **`PowerBudgetValidator`** (validação estrutural, cálculo de `PowerScore`, clamping automático e fallback procedural) com suíte completa de testes unitários.
4. Implementar a **fila assíncrona priorizada** no `Slopia.Server`:
   - Geração de Skill Trees por Tier (`T1`..`T5`) considerando Classe de Nascença + Classe Especializada;
   - Pool assíncrono pré-gerado de itens Raros/Épicos + mecânica **"Identificar Item"** para itens Lendários/Míticos;
   - Bestiário persistente em SQLite com monstros procedurais e skills de IA cacheadas.
