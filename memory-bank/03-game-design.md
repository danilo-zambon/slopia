# 03 — Game Design (Sistemas RPG, Combate, Mundo e Multiplayer)

> **Status:** Núcleo RPG (Seções 1–4 e Overworld/Bestiário) Implementado nas Fases 1–3; NPCs/Economia/Eventos/PvP/Social na Fase 4; Masmorras/Raids na Fase 5  
> **Última atualização:** 2026-12-12

---

## 1. Atributos e Progressão (Inspirado em Final Fantasy VII Original) *(Implementado — Fase 2)*

### 1.1 Atributos Primários (6 Stats FF7)
| Stat | Nome | Influência Principal |
| :--- | :--- | :--- |
| `STR` | Força (Strength) | Ataque físico (`ATK`) e escalonamento de skills físicas. |
| `VIT` | Vitalidade (Vitality) | Defesa física (`DEF`) e crescimento de `HP Max`. |
| `MAG` | Magia (Magic) | Ataque mágico (`MATK`), potência de cura/feitiços e `MP Max`. |
| `SPR` | Espírito (Spirit) | Defesa mágica (`MDEF`) e resistência a status negativos. |
| `DEX` | Destreza (Dexterity) | Velocidade da barra BTA (`ATB Speed`), acerto (`HIT%`) e esquiva (`EVA%`). |
| `LCK` | Sorte (Luck) | Chance de crítico (`CRIT%`), sorte de loot e desvios/eventos críticos. |

### 1.2 Atributos Derivados (Fórmulas Base — Ajustáveis em `data/balance.json`)
- `HP Max = 60 + (Level * 12) + (VIT * 8) + BonusEquip + BonusSkills`
- `MP Max = 20 + (Level * 4) + (MAG * 4) + (SPR * 2) + BonusEquip + BonusSkills`
- `ATK = STR + Arma_ATK`
- `DEF = VIT + Armadura_DEF`
- `MATK = MAG + Arma_MATK`
- `MDEF = SPR + Armadura_MDEF`
- `CRIT% = clamp(3% + (LCK * 0.25%), 3%, 65%)`
- `EVA% = clamp(2% + (DEX * 0.20%) + (LCK * 0.08%), 2%, 55%)`
- `ATB Fill Rate = base_rate * (1 + DEX * 0.015) * status_multiplier`

### 1.3 Criação de Personagem e Níveis (1 a 100)
- **Criação:** Todos os 6 stats começam em um piso base seguro (`5` cada) + **15 pontos distribuídos aleatoriamente** pelo servidor (evita personagens inviáveis mantendo a imprevisibilidade).
- **Progressão (`1` → `100`):** A cada nível ganho, o jogador recebe:
  - **+1 Ponto de Atributo** (livremente alocável em qualquer um dos 6 stats).
  - **+1 Ponto de Skill Tree** (gasto em qualquer uma das suas duas árvores de habilidades).
- **Orçamento de Build no Nível 100:** `99` pontos de stat + `15` iniciais (`114` distribuídos) e `99` pontos de skill para distribuir entre **2 árvores** (~55–60 nós cada = ~110–120 nós totais), incentivando escolhas reais de build e sinergias.
- **Marcos de Nível (20, 40, 60, 80, 100):** Desbloqueio de novos Tiers de Skill Tree e nós de sinergia híbrida entre as duas classes.

---

## 2. Sistema de Classes Base e Classe Dupla *(Implementado — Fases 2–3)*

### 2.1 Regra da Classe Dupla
Todo personagem possui **2 classes**:
1. **Classe de Nascença:** Sorteada aleatoriamente na criação do personagem.
2. **Classe Especializada:** Escolhida livremente pelo jogador.

> **Diferença:** Apenas o método de obtenção. Ambas concedem sua própria **Skill Tree gerada por IA** e alimentam o contexto da IA ao gerar itens e nós de sinergia.
> **Regra para Duplicata (Melhoria):** Se o jogador escolher a mesma classe da Nascença, recebe o arquétipo **"Maestria / Sangue Puro"** (desbloqueia uma segunda árvore avançada focada em aprofundamento da mesma classe). Se forem distintas, desbloqueia **Nós de Sinergia Híbrida** nos Tiers 2–5.

### 2.2 Catálogo Inicial de Classes Base Predefinidas (Exemplos para `data/classes/`)
Cada classe possui arquivo estruturado contendo: lore, palavras-chave temáticas, armas preferidas, elementos afins, afinidade de stats e restrições de estilo (para impedir a IA de fugir do escopo):
1. **Guerreiro (Vanguarda):** Combate marcial, posturas, sangramento, escudos e armas pesadas (`STR`/`VIT`).
2. **Ladino (Sombra):** Críticos, venenos, evasão, manipulação de BTA e adagas/lâminas duplas (`DEX`/`LCK`).
3. **Mago Arcano:** Magia elemental (Fogo, Gelo, Raio), área de efeito e controle (`MAG`).
4. **Clérigo (Luz):** Cura, escudos sagrados, purificação de status e dano radiante (`SPR`/`MAG`).
5. **Guardião (Bastião):** Provocação (Aggro/Threat), mitigação de dano, proteção de aliados (`VIT`/`SPR`).
6. **Caçador (Patrulheiro):** Precisão, armadilhas, ataques à distância e marcação de alvos (`DEX`/`STR`).
7. **Necromante (Oculto):** Drenagem de vida, maldições, dano sombrio e invocações efêmeras (`MAG`/`SPR`).
8. **Cronomante (Tempo):** Buffs de `Haste`, debuffs de `Slow`/`Stop`, manipulação direta de BTA (`DEX`/`MAG`).

---

## 3. Combate BTA (Batalha em Tempo Ativo) Multiplayer *(BTA PvE/Co-op + DSL Implementado; PvP Tibia na Fase 4)*

### 3.1 Mecânica Central
- Cada combatente possui barra BTA de `0` a `1000`.
- Ao atingir `1000`, o combatente pode executar uma ação (`Atacar`, `Skill`, `Item`, `Defender`, `Fugir`).
- **Modo Multiplayer (BTA Ativo):** Como batalhas podem envolver múltiplos jogadores simultâneos (co-op, PvP, Raids), o relógio BTA **não pausa** ao abrir menus.
  - **Usabilidade ASCII:** Atalhos rápidos (`1..9`, `Tab` troca alvo, `Space` ação padrão) + **Pré-seleção de Ação (Queue)** antes de a barra atingir 100%.
  - **Proteção Anti-AFK:** Se um jogador com BTA cheio não agir em `15s` em combate em grupo, entra automaticamente em `Defender` (reduz dano e mantém o fluxo da batalha).
- **Status Clássicos FF7:** `Haste` (+50% BTA), `Slow` (-40% BTA), `Stop` (BTA congelado), `Poison`, `Burn`, `Silence`, `Blind`, `Barrier` (-35% dano físico), `MBarrier` (-35% dano mágico), `Regen`, `Berserk`, `Stun`.

### 3.2 Entrada em Batalha em Andamento e PvP (Estilo Tibia em Zonas Abertas)
- **Batalhas Visíveis no Mapa:** Combates ativos exibem marcador ASCII pulsante (`⚔`) na área. Jogadores na mesma região podem interagir para **entrar como aliados** no próximo tick do servidor (com BTA inicial de `100..300` proporcional à `DEX`).
- **Escalonamento Co-op:** Quando aliados entram em uma batalha PvE em aberto, o HP/recompensas podem escalar suavemente (sem punir excessivamente quem pediu ajuda), garantindo loot individualizado (personal loot) para evitar roubo de drops.
- **Sistema de PvP Definido (2 Modos):**
  1. **Duelos Consensuais (Áreas Seguras e Abertas):** Convite aceito por ambos os jogadores; combate BTA competitivo **sem perda de itens** ao morrer (ideal para testar builds, treinar e disputar prestígio).
  2. **Zonas de PvP Aberto no Mapa (Áreas de Risco / Fronteira):**
     - Sinalizadas visualmente no mapa ASCII (cor/borda de alerta + aviso claro ao cruzar a fronteira da zona).
     - Qualquer jogador pode atacar ou entrar em batalhas existentes dentro da zona.
     - **Morte em Zona PvP — Drop Parcial de Itens (estilo Tibia):**
       - Ao morrer em Zona PvP, o servidor cria um **Corpo/Espólio temporário (`Corpse Container`)** no tile da morte, acessível para saque por outros jogadores (com janela de proteção de loot prioritário para o vencedor por alguns segundos, se desejado).
       - **Regra de Drop Parcial (configurável em `data/balance/pvp.json`):**
         - **Inventário / Mochila:** Porcentagem configurável dos itens carregados (ex: `50%` dos stacks/itens soltos + parte do ouro não guardado no banco) dropa no corpo.
         - **Equipamentos (9 slots):** Cada slot equipado tem chance independente baixa de dropar (ex: `10%` por slot), mantendo a tensão clássica estilo Tibia sem zerar completamente o personagem em uma única morte.
         - **Itens Protegidos / Gold Sink (Melhoria):** Possibilidade de incluir um **Amuleto de Proteção** raro/caro (consumido ao morrer para proteger equipamentos, estilo *Amulet of Loss*) como mecanismo saudável de escoamento de ouro na economia viva.
     - **Combat Lock (Anti-Logout Abuse):** Entrar em combate PvP ativa uma trava de logout (ex: `30s` após a última ação). Se o cliente desconectar à força, o personagem permanece no mundo vulnerável até o timer encerrar. Toda transferência de itens para o `Corpse Container` ocorre em **transação atômica no SQLite**.

---

## 4. Equipamentos (9 Slots), Itens e Raridade *(Implementado — Fases 2–3)*

### 4.1 Slots de Equipamento
1. `Mão Principal` (Arma 1H, Arma 2H, Cajado, Arco)
2. `Mão Secundária` (Escudo, Arma 1H para Dual-Wield, Foco Mágico — bloqueado se Mão Principal usar Arma 2H)
3. `Capacete`
4. `Armadura`
5. `Calça`
6. `Bota`
7. `Anel 1`
8. `Anel 2`
9. `Amuleto`

*(Total: 9 slots de equipamento: 2 mãos + 4 peças de armadura + 3 acessórios).*

### 4.2 Sistema de Raridade e Atributos
| Raridade | Cor ASCII | Atributos Aleatórios | Efeito / Skill de IA | Geração |
| :--- | :--- | :--- | :--- | :--- |
| **Comum** | Branco | 1 stat base | Não | Procedural instantâneo |
| **Incomum** | Verde | 1–2 stats | Não | Procedural instantâneo |
| **Raro** | Azul | 2–3 stats | 1 efeito passivo simples | Pool pré-gerado por IA |
| **Épico** | Roxo | 3–4 stats | 1 skill/efeito de IA | Pool IA ou "Identificar Item" |
| **Lendário** | Dourado | 4 stats altos | 1 efeito único de IA + lore | "Identificar Item" (IA sob demanda) |
| **Mítico (Raid)** | Carmesim/Ciano | 4–5 stats topo | Efeito transformador de IA + lore | Exclusivo de Raids |

---

## 5. Mundo Procedural, Masmorras, Monstros, Eventos e Raids *(Overworld + Bestiário Implementados; NPCs/Economia/Eventos na Fase 4; Masmorras/Raids na Fase 5)*

### 5.1 Overworld e Masmorras Temáticas
- **Overworld:** Gerado via Seed com ruído 2D (biomas: Planície, Floresta, Pântano, Deserto, Montanha, Terras Vulcânicas, Tundra), cidades com NPCs, estradas e portais de masmorras distribuídos por faixa de nível.
- **Masmorras por Nível:** Faixas de 10 em 10 níveis (`1-10`, `11-20`, ..., `91-100`). Layout procedural (salas, corredores, salas de tesouro/armadilhas, sala do Boss). Suportam **1 ou mais jogadores** com ajuste dinâmico de dificuldade.
- **Monstros Procedurais:** Combinação de *Família Base* (ex: Esqueleto, Gólem, Aberração, Fera) + *Bioma/Tema* + *Afixos* (ex: Flamejante, Veloz, Encouraçado) + *Skills geradas por IA* (cacheadas no Bestiário do mundo) + tabela de drop por raridade.

### 5.2 NPCs Reativos e Economia Viva
- **Memória e Reputação:** Cada NPC registra afinidade com cada jogador (`-100` a `+100`) e lê o estado global/regional (ex: cidade invadida, boss derrotado recentemente, escassez de poções).
- **Ações Permitidas aos NPCs:** Comprar/vender itens, conceder missões dinâmicas, acompanhar/ajudar o jogador em combate, recusar atendimento, chamar guardas ou entrar em combate contra jogadores hostis.
- **Motor Econômico Determinístico:**
  - `Preço = PreçoBase * FatorOfertaDemanda * FatorEventoRegional * FatorReputacao`
  - Exemplo: Durante uma *Invasão de Cidade*, poções e armas sobem `+35%`, enquanto ajudar a defender a cidade reduz os preços locais em `-20%` para os defensores.
  - A IA **nunca** calcula ou sobrescreve o preço fora de limites estritos (`±10%` de pechincha máxima controlada pelo servidor).

### 5.3 Eventos de Mapa (World Director)
- **Invasão de Cidade:** Ondas de monstros atacam um assentamento; se os jogadores não defenderem, NPCs recuam e preços sobem até a retomada.
- **Queda de Meteoro:** Cria cratera temporária no mapa com monstros estelares e alta chance de minérios/itens raros+.
- **NPC em Perigo / Caravana Emboscada:** Evento local cooperativo que gera reputação alta e descontos permanentes na região.

### 5.4 Raids (Endgame Multijogador)
- Projetadas para **4 a 8+ jogadores simultâneos** (ex: Níveis 40, 60, 80 e 100).
- **Mecânicas Essenciais:**
  - **Threat / Aggro** por jogador (dano, cura e habilidades de provocação).
  - **Múltiplas Fases do Boss** com transições narradas em ASCII e mudança de padrão de skills.
  - **Telegraphs no BTA:** Ataques devastadores exibem barra de conjuração visível (`[CONJURANDO: CATACLISMO 60%]`) exigindo interrupção, escudo coletivo ou eliminação de invocações.
  - **Recompensas:** Itens **Lendários/Míticos** com efeitos exclusivos e progressão de prestígio.

---

## 6. Sistemas Sociais Online *(Chat Global Implementado; Party, Chat Segmentado e Troca Segura na Fase 4)*
- **Chat Segmentado:** Local (área atual), Grupo (Party), Global, Sussurro (Whisper) e Log de Combate/Eventos.
- **Sistema de Grupo (Party):** Convite, barra de HP/MP/BTA dos aliados sempre visível, entrada conjunta em masmorras e Raids.
- **Troca Segura (Trade):** Janela bilateral com bloqueio (`Lock`) + confirmação final (`Confirm`) executada em transação atômica no banco de dados.
