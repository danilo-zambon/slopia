# 06 — O Que Fazer e O Que NÃO Fazer (Regras de Ouro)

> **Função:** Checklist vivo de engenharia e game design para evitar armadilhas clássicas em RPGs multiplayer com IA local. Consulte antes de cada grande feature.  
> **Última atualização:** 2026-12-12

---

## O Que FAZER (Boas Práticas Obrigatórias)

### Arquitetura & Multiplayer
- **FAÇA o servidor ser 100% autoritativo:** Toda validação de movimento, dano, BTA, drop, troca, XP, nível e preço acontece exclusivamente no `slopia-server`.
- **FAÇA o jogo funcionar sem internet e sem nuvem externa:** O conjunto `slopia-server` + `Ollama/llama.cpp` + `SQLite` deve rodar localmente na máquina do host ou em LAN/VPS privada.
- **FAÇA transações atômicas para economia, inventário e morte em Zona PvP:** Trocas entre jogadores, compras em NPC, entregas de loot e geração de `Corpse Container` (drop parcial estilo Tibia) devem usar transações SQLite + Combat Lock para zerar risco de duplicação ou fuga por desconexão forçada.
- **FAÇA replicação por Área de Interesse (AOI):** Envie apenas dados da zona/instância onde o jogador está.
- **FAÇA testes unitários para toda matemática de RPG e validação de IA:** Fórmulas FF7, BTA, Power Budget e preços devem ter testes determinísticos rápidos.

### IA Local & Guardrails
- **FAÇA toda geração de IA passar pela Effect DSL + Power Budget Gate:** A IA tem liberdade criativa sobre nomes, temas e combinações de primitivos, mas os números respeitam limites matemáticos do servidor.
- **FAÇA todas as chamadas ao LLM de forma assíncrona:** Use workers em background, pools pré-gerados, Bestiário em cache, streaming de diálogo e a mecânica de *Identificar Item*.
- **FAÇA fallback determinístico para todo job de IA:** Se o LLM falhar, der timeout ou estiver offline, o servidor continua jogável usando templates procedurais.
- **FAÇA prompts versionados fora do código-fonte (`data/ai-prompts/`):** Facilita iterar, versionar e ajustar instruções sem recompilar o binário.

### Game Design & UX ASCII
- **FAÇA o combate BTA ergonômico no teclado:** Atalhos numéricos/letras, troca rápida de alvo (`Tab`) e fila de ação pré-selecionável (essencial para BTA ativo em multiplayer).
- **FAÇA o Vertical Slice primeiro:** Garanta que o loop básico (conectar → andar → lutar em BTA cooperativo) esteja divertido e estável antes de expandir para 100 níveis e Raids.

---

## O Que NÃO Fazer (Antipadrões Proibidos)

### Arquitetura & Rede
- **NÃO bloqueie o tick loop do servidor esperando resposta de IA ou I/O lento:** 1 chamada de LLM síncrona congela o BTA de todos os jogadores conectados.
- **NÃO exponha a API do LLM local para o cliente:** O cliente nunca fala com o Ollama/llama.cpp.
- **NÃO confie em valores enviados pelo cliente:** O cliente envia `"quero usar skill X no alvo Y"`, nunca `"causei 500 de dano"` ou `"recebi item Lendário"`.
- **NÃO use APIs exclusivas de Windows no código C# (.NET):** Evite `System.Drawing`, caminhos com `\` hardcoded ou P/Invoke Win32 para garantir build e execução perfeitos em Windows e Linux com `SadConsole`.
- **NÃO use `curses` legado como base cross-platform:** O cliente oficial utiliza **SadConsole (MonoGame)** em janela gráfica ASCII dedicada.

### IA Local & Segurança
- **NÃO deixe a IA gerar código executável livre (Python/Lua/JS arbitrário) para skills ou itens:** Risco grave de segurança, bugs imprevisíveis e desequilíbrio. Use sempre a Effect DSL.
- **NÃO delegue preços de economia, ouro ou inventário diretamente ao texto livre do LLM:** Vulnerável a *prompt injection* via chat de jogador com NPCs.
- **NÃO gere Skill Trees de 100 nós em uma única chamada de LLM:** Modelos locais de 7B–14B perdem coerência em JSONs gigantes e demoram demais; gere por Tiers (11–12 nós por chamada) em background.
- **NÃO gere item de IA de forma síncrona a cada monstro morto:** Quebra o ritmo do combate; use geração procedural para Comum/Incomum, pools pré-gerados para Raro/Épico e *Identificar Item* para Lendário/Mítico.

### Escopo & Desenvolvimento
- **NÃO construa sistemas isolados sem integrá-los ao loop jogável:** Evite passar semanas escrevendo geradores sem ter cliente e servidor rodando juntos.
- **NÃO pause o BTA globalmente em batalhas multiplayer:** Use BTA ativo com proteção anti-AFK e pré-seleção de ação.
