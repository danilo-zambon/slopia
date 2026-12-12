# 01 — Arquitetura do Sistema

> **Status:** Aprovado em nível conceitual (Fase 0)  
> **Última atualização:** 2026-12-11

## 1. Visão Geral (Topologia Cliente-Servidor + IA Local)

```mermaid
flowchart LR
    subgraph Clients["Clientes Desktop (Windows / Linux)"]
        C1["Cliente ASCII 1"]
        C2["Cliente ASCII 2"]
        CN["Cliente ASCII N"]
    end

    subgraph Server["Servidor Autoritativo (slopia-server | 20 Hz)"]
        NET["Gateway de Rede (Sessao, Auth, Protocolo)"]
        AOI["Gerenciador de Zonas / AOI"]
        SIM["World Simulation Loop"]
        ATB["Motor de Combate BTA"]
        PROC["Gerador Procedural (Overworld & Masmorras)"]
        ECON["Motor Economico & World Director"]
        DSL["Executor de Effect DSL & Power Budget Gate"]
        AIQ["Fila Assincrona de Jobs de IA"]
        DB[("SQLite WAL (ou PostgreSQL futuro)")]
    end

    subgraph LocalAI["IA Local (Mesmo Host / LAN Privada)"]
        CTX["Prompt Registry & Context Builder"]
        LLM["Ollama / llama.cpp Server"]
    end

    C1 <--> NET
    C2 <--> NET
    CN <--> NET
    NET <--> AOI
    AOI <--> SIM
    SIM <--> ATB
    SIM <--> PROC
    SIM <--> ECON
    SIM <--> DB
    SIM --> AIQ
    AIQ <--> CTX
    CTX <--> LLM
    LLM --> DSL
    DSL --> DB
    DSL --> SIM
```

## 2. Separação de Responsabilidades

### 2.1 `slopia-core` (Biblioteca Compartilhada)
Contém código determinístico e contratos compartilhados entre servidor e cliente:
- Mensagens do protocolo cliente ↔ servidor (versionadas).
- Definições de tipos base: stats, slots de equipamento, raridades, enums de elementos/status, IDs.
- Estruturas de renderização lógica (tile types, símbolos ASCII e cores sugeridas).
- Fórmulas de exibição de UI (sem autoridade de jogo).

### 2.2 `slopia-server` (Servidor Autoritativo)
Única fonte de verdade do mundo. O cliente **nunca** calcula dano, drops, preços, XP ou resultados de IA.
- **Game Loop Fixo (20 ticks/s = 50ms por tick):**
  1. Drena fila de comandos recebidos dos clientes (validados por estado/permissão).
  2. Atualiza movimentação, colisões e interações no mapa.
  3. Avança barras de BTA (`0..1000`), casts, buffs/debuffs e ações nas batalhas ativas.
  4. Processa triggers do World Director (eventos de mapa) e atualizações econômicas periódicas.
  5. Integra resultados prontos vindos dos workers assíncronos de IA (sem nunca aguardar HTTP/LLM dentro do tick!).
  6. Gera e envia snapshots incrementais (deltas) respeitando a **Área de Interesse (AOI)** de cada cliente.
- **Instanciamento de Mapas:**
  - *Overworld:* Persistente e dividido em chunks/zonas.
  - *Masmorras e Raids:* Instâncias isoladas com ciclo de vida próprio (criadas ao entrar, limpas após timeout de inatividade).

### 2.3 `slopia-client` (Cliente Desktop ASCII)
- Conexão a qualquer `slopia-server` via `host:porta` + autenticação simples (token/usuário do servidor).
- Renderização desacoplada da rede (loop de UI em 30–60 FPS interpolando/desenhando o último snapshot recebido).
- Gerenciamento de telas: Login/Servidor, Criação de Personagem, Mapa/Exploração, Combate BTA, Inventário/Equipamentos (9 slots), Skill Trees (2 árvores), Comércio/Troca, Diálogo NPC e Chat.

### 2.4 `slopia-ai` (Módulo Servidor → IA Local)
- Roda exclusivamente dentro do processo do servidor (ou microserviço local na mesma máquina), nunca exposto aos clientes.
- Gerencia fila com prioridades:
  - **Prioridade Alta:** Diálogo de NPC em andamento, Identificação de Item pelo jogador, Criação de Tier 1 de Skill Tree.
  - **Prioridade Média:** Geração de Tema/Boss de nova masmorra ou evento de mapa.
  - **Prioridade Baixa (Background):** Reabastecimento de pools de itens raros+, pré-geração de próximo Tier de Skill Tree, variação de monstros para o Bestiário.

## 3. Protocolo de Rede
- **Transporte:** WebSockets ou TCP com framing length-prefixed (fácil de atravessar firewalls e depurar; criptografia TLS opcional para servidores públicos).
- **Serialização:** JSON na Fase 1 (depuração rápida) com possibilidade de MessagePack/Bincode se necessário em escala.
- **Padrão de Mensagens:**
  - `Client -> Server` (Intenções): `MoveIntent`, `InteractIntent`, `JoinBattleIntent`, `BattleActionIntent`, `EquipItemIntent`, `AllocateStatIntent`, `UnlockSkillNodeIntent`, `TradeOfferIntent`, `NpcChatIntent`, `ChatSendIntent`.
  - `Server -> Client` (Snapshots & Eventos): `WorldZoneSnapshot`, `EntityDelta`, `BattleStateUpdate`, `CombatLogEvent`, `InventoryUpdate`, `SkillTreeUpdate`, `NpcDialogueChunk`, `TradeStateUpdate`, `WorldEventBanner`.

## 4. Persistência de Dados
- **Banco Primário (Inicial):** **SQLite em modo WAL** salvo na pasta do mundo do servidor (ex: `worlds/default/slopia.db`), garantindo portabilidade estilo Minecraft (basta copiar a pasta do mundo para backup).
- **Tabelas Principais (Alto Nível):**
  - `accounts`, `characters` (stats, níveis, classes, posição, ouro, reputação)
  - `character_skills` (árvores geradas em JSON validado + nós desbloqueados)
  - `items` e `character_equipment` (atributos rolados + efeito DSL validado + status identificado/não-identificado)
  - `bestiary_templates` (monstros procedurais + skills de IA cacheadas)
  - `world_state` (seed, eventos ativos, histórico de eventos)
  - `npcs`, `npc_memories`, `economy_ledger` (estoques, modificadores regionais, reputação por jogador)
  - `ai_content_pool` (itens/encontros pré-gerados prontos para uso instantâneo)
- **Transações Críticas:** Trocas entre jogadores, compra/venda em NPC e distribuição de loot de Boss/Raid devem rodar em **transações atômicas** para prevenir duplicação ou perda de itens.
