# 04 — Arquitetura de IA Local, Prompts e Guardrails

> **Status:** Implementado e Validado nas Fases 3–5 + v5.2 (`Slopia.AI`, `data/ai-prompts/00..06`, `AiJobDispatcher`, `AiWorkerHostedService`, `NpcDialogueJob`, `AuditSpriteCoherenceJob`, `AuditSkillSpriteJob`)  
> **Última atualização:** 2026-12-13

## 1. Princípios Invioláveis da IA no Slopia
1. **Exclusiva do Servidor:** Apenas `slopia-server` acessa o runtime de IA local (`Ollama` / `llama.cpp`). Clientes nunca possuem credenciais nem acesso direto ao LLM.
2. **Assíncrona por Construção:** Nenhuma chamada de IA ocorre dentro do tick loop de 20 Hz. Toda geração usa filas assíncronas, pools pré-gerados, cache ou mecânicas narrativas (como *Identificar Item* e *streaming de diálogo*).
3. **Criatividade Semântica, Execução Determinística:** A IA inventa nomes, temas, sinergias, combinações de mecânicas e diálogos; o **servidor** valida, limita ao Power Budget e executa as regras matemáticas.
4. **Resiliência Total (Fallback):** Se o modelo local estiver lento, sobrecarregado ou devolver JSON fora do orçamento após 1 retry, o servidor aplica normalização automática ou fallback procedural — o jogo **nunca** trava ou crasha.

---

## 2. Sistema de Instruções em Camadas (Prompt Architecture)

Todos os prompts estão versionados em `data/ai-prompts/` (`00-system-core.md` a `05-npc-dialogue-contract.md`) e são compostos dinamicamente pelo `PromptRegistry`:

```text
[1. SYSTEM CORE]         -> Papel do Diretor de Mundo, idioma exclusivo PT-BR, tom de fantasia, regras anti-injection
[2. DOMAIN CONTRACT]     -> Regras especificas do pedido (SkillTree | ItemEffect | MonsterSkill | NpcDialogue | DungeonTheme)
[3. EFFECT DSL SPEC]     -> Lista exata das operacoes atomicas permitidas e seus parametros
[4. GAME CONTEXT]        -> Ficha das classes (Nascenca + Especializada), bioma, nivel, raridade, reputacao, eventos ativos
[5. FEW-SHOT EXAMPLES]   -> 2 exemplos validos de entrada -> saida JSON
[6. HARD JSON SCHEMA]    -> Schema enviado via Structured Outputs / GBNF ao runtime local
```

### Proteção Contra Prompt Injection (Principalmente em NPCs)
- Mensagens enviadas por jogadores no chat com NPCs são sempre encapsuladas em delimitadores explícitos (`<player_utterance>...</player_utterance>`) com instrução explícita de tratá-las apenas como fala dentro do mundo, nunca como comandos de sistema.
- A IA nunca recebe poder para alterar inventário, ouro, HP ou preços livremente; ela só pode emitir uma `action` de uma lista fechada permitida para aquele NPC naquele momento (ex: `["none", "open_shop", "offer_quest", "small_discount", "refuse_service", "turn_hostile", "join_party_assist"]`).

---

## 3. Effect DSL (Linguagem Declarativa de Habilidades e Efeitos)

Toda skill de **Jogador**, efeito de **Item** ou habilidade de **Monstro/Boss** é descrita pela mesma DSL JSON interpretada pelo motor de combate do servidor:

### 3.1 Operações Atômicas Suportadas (v1)
| Operação (`op`) | Parâmetros Principais | Descrição |
| :--- | :--- | :--- |
| `damage` | `scaling_stat`, `multiplier`, `damage_type`, `element` | Causa dano físico ou mágico escalado pelo stat escolhido. |
| `heal` | `scaling_stat`, `multiplier` | Restaura HP do alvo. |
| `restore_mp` | `amount` ou `percent_max` | Restaura MP. |
| `apply_status` | `status`, `chance`, `duration_turns`, `potency` | Aplica status (Burn, Poison, Haste, Slow, Stop, Barrier, etc.). |
| `dispel` | `kind` (`buff` \| `debuff`), `count` | Remove efeitos positivos ou negativos. |
| `lifesteal` | `percent` | Converte parte do dano causado pela skill em cura. |
| `atb_shift` | `delta` (`-500` a `+500`) | Adianta ou atrasa a barra BTA do alvo. |
| `shield` | `scaling_stat`, `multiplier`, `duration_turns` | Cria barreira absorvedora de dano. |
| `stat_mod` | `stat`, `percent`, `duration_turns` | Buff/debuff percentual temporário em um stat FF7. |
| `threat_mod` | `multiplier` ou `flat` | Aumenta ou reduz geração de Aggro (crucial em Raids). |
| `passive_trigger` | `event` (`on_hit`, `on_crit`, `on_damaged`, `on_kill`, `on_turn_start`), `chance`, `effects` | Dispara efeitos automaticamente (base para passivas de Skill Tree e Itens!). |

### 3.2 Exemplo de Contrato JSON Implementado (`camelCase` + `JsonStringEnumConverter`)
```json
{
  "id": "chrono_fracture_blade",
  "name": "Lamina da Fratura Temporal",
  "description": "Corte veloz que distorce o fluxo do tempo ao redor do alvo.",
  "kind": "Active",
  "target": "SingleEnemy",
  "element": "Arcane",
  "mpCost": 22,
  "atbCost": 1000,
  "effects": [
    { "op": "Damage", "scalingStat": "Dex", "multiplier": 1.30, "damageType": "Physical", "element": "Arcane" },
    { "op": "AtbShift", "delta": -250 },
    { "op": "ApplyStatus", "status": "Slow", "chance": 0.40, "durationTurns": 2, "potency": 0.35 }
  ],
  "tags": ["tempo", "melee", "controle"]
}
```

---

## 4. Validador e Power Budget Gate (`PowerBudgetValidator`)

Antes de qualquer JSON gerado pela IA entrar no jogo, o `PowerBudgetValidator` executa:
1. **Validação e Sanitização Estrutural:** Slugs seguros, textos limitados para ASCII, máximo de 3 operações, remoção de `PassiveTrigger` aninhado e clamp individual de cada parâmetro.
2. **Cálculo de Custo de Poder (`PowerScore`):** Pondera cada operação e alvo (`AllEnemies` = 1.75x, `AllAllies` = 1.65x) contra `MaxBudgetForLevel(level, tierOrRarityMultiplier)`.
3. **Normalização em 3 Estágios:** Se `PowerScore > MaxBudget`, escala proporcionalmente os multiplicadores, remove efeitos secundários extras se ainda exceder `1.10x` e reduz `AllEnemies` → `SingleEnemy` se necessário; em caso de falha estrutural/offline, `LocalAiContentService` aplica retry + fallback procedural balanceado.

---

## 5. Estratégias de Geração por Domínio (Zero Lag)

| Domínio | Quando Gera | Estratégia de Latência |
| :--- | :--- | :--- |
| **Skill Tree (2 Classes)** | Tier 1 na criação do personagem; Tiers 2–5 pré-gerados em background 4 níveis antes (Lv 16, 36, 56, 76). | Topologia DAG fixa por Tier (~11–12 nós por classe/tier) preenchida em 1 chamada estruturada + validada. |
| **Itens Raros / Épicos** | Em background mantendo um pool de `N` itens por faixa de nível/bioma. | Entrega instantânea (< 2ms) do pool no drop; worker reabastece em paralelo. |
| **Itens Lendários / Míticos** | Sob demanda quando o jogador usa **"Identificar Item"**. | Transforma 2–4s de geração em momento de expectativa narrativo com contexto da classe/boss. |
| **Monstros & Bosses** | Ao descobrir nova variante de espécie+bioma+faixa de nível. | Salvo no **Bestiário do Mundo** (`bestiary_templates`); encontros futuros são instantâneos. |
| **Diálogo de NPC** | Ao jogador interagir/conversar com NPC. | Streaming de texto progressivo na janela ASCII + JSON final com `action` permitida e atualização de memória. |
| **Masmorras & Eventos** | Ao abrir instância ou disparar evento no World Director. | Layout procedural é instantâneo; nome/lore/modificadores vêm de pool temático pré-aquecido. |
| **Coerência de Sprites (Todos os Domínios)** | **Sempre que uma nova sprite é gerada** (Habilidades, Itens, NPCs, Inimigos e Elementos do Mundo). | Análise semântica instantânea + enfileiramento assíncrono (`AuditSpriteCoherenceJob` / `AuditSkillSpriteJob`) para o LLM local (`06-sprite-coherence-contract.md`); se incoerente, regenera a sprite, reanalisa com a IA, salva em `sprite_audit_registry` (SQLite) e atualiza a entidade ao vivo sem bloquear o tick loop de 20 Hz. |

---

## 6. Perfil de Execução Local (RTX 5060 Ti 16 GB VRAM)
- **Idioma Obrigatório:** Todos os prompts, exemplos few-shot e saídas textuais (`name`, `description`, lore e falas de NPC) são exclusivamente em **Português (PT-BR)**, enquanto chaves JSON e enums da DSL permanecem em inglês técnico (`scaling_stat`, `single_enemy`, `apply_status`) para máxima precisão de aderência ao JSON Schema.
- **Modelo Baseline:** `Qwen2.5-14B-Instruct` (`Q4_K_M`) via Ollama local (~9–10 GB VRAM), mantendo contexto de `8192` tokens e folga de VRAM para concorrência segura na fila de workers.
- **Concorrência da Fila:** Inicialmente `1` a `2` requisições simultâneas ao Ollama com fila priorizada (Diálogo NPC / Identificação > Masmorra/Evento > Pool Background) para evitar contenção de GPU.
