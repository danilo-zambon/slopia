# Mundo Multi-Andar (`Z = -3..+2`), Bosses Táticos, Economia, Contas `1:N` & PvP Estilo Tibia

## 1. Mapa Multi-Andar Verificado por BFS 3D
- 6 níveis verticais (`Z = -3..+2`) conectando superfície (`Z=0`), torres (`Z=+1/+2`) e masmorras profundas (`Z=-1..-3`).
- `EconomyPvpAndWorldRules.AreAllTargetsReachable3D` garante acessibilidade por terra/escadas de todas as `HuntZoneDefinition`s declaradas em `data/world/hunts.json`.

## 2. IA Tática de Bosses: Telegraph Espacial Esquivável & Leash
- Bosses com `telegraphLeadMs > 0` projetam aviso visual nos `sqm`s exatos antes da detonação (`PendingBossTelegraph`). Jogadores que caminham para fora dos tiles marcados esquivam 100% do golpe na posição.
- Arrastar criaturas além de `leashRadiusSqm` de seu `HomeSpawn` reseta o aggro e retorna a criatura ao posto.

## 3. Economia Determinística, Troca Segura ACID, Depot, Grupo & Guildas
- `QuoteNpcItemPrices` garante invariante anti-arbitragem (`SellPrice < BuyPrice`) sob qualquer estoque ou reputação.
- `RelationalAccountStore` (Schema v2 incremental sem `DROP TABLE`) normaliza `character_items` (`inventory | equipped | depot`), `guilds`, `guild_members` e `world_corpses`, executando Troca Bilateral em 2 Etapas e Depot em transações atômicas ACID.

## 4. PvP Aberto Estilo Tibia
- Agressão entre jogadores ativa **Combat Lock de `30s` (`600 ticks`)** impedindo fuga por logout.
- Ao morrer em PvP Aberto: se possuir `Relicário do Pacto Intacto` (`protectsDropsOnDeath: true` no slot `Amulet`), o amuleto é consumido salvando 100% do ouro e itens; caso contrário, gera um **`WorldCorpseContainer`** físico no tile da morte com janela de prioridade de saque para o vencedor.
