# 21 — Mundo Procedural, Emoções Regionais, Dungeons Abertas e Raids Instanciadas

## 1. Mundo Procedural Determinístico (`ProceduralWorldGenerator`)
- **Semente persistida:** `LoadOrCreatePersistedSeed` mantém o mesmo mundo determinístico entre reinícios (`data/world/world_gen.json`).
- **Estrutura estilo Tibia:** múltiplas cidades com Templo (Protection Zone), Depósito e 4 NPCs (`data/world/npcs.json`), estradas ligando cidades/hunts/dungeons/portais, biomas por setor e zonas de hunt com dificuldade crescente.
- **Alcançabilidade comprovada:** `WorldReachabilityValidator` executa BFS 3D em todos os andares (`Z = -3..+2`) atravessando escadas (`StairsUp`/`StairsDown`) e garante que 100% dos templos, depósitos, NPCs, hunts, entradas de dungeons, salas de boss e portais de raid são alcançáveis.

## 2. Emoções Dominantes por Região (`data/world/emotions.json`)
Cada região do mundo possui uma das 5 emoções dominantes que definem monstros e afixos (`HP`, `Ataque`, `Velocidade`, `Bônus de Loot` e tonalidade ambiente):
- **Medo (`Fear`)** · **Ressentimento (`Resentment`)** · **Arrependimento (`Regret`)** · **Desespero (`Despair`)** · **Desejo (`Desire`)**.

## 3. Dungeons no Mundo Aberto (`data/world/dungeons.json`)
- Integradas diretamente ao `WorldGrid3D` compartilhado (**sem instância**).
- Entradas físicas na superfície, 3 andares subterrâneos (`Z = -1..-3`), portas destrancadas por chave física (`OpenWorldDungeonController.TryUnlockDoor`), puzzles de placas de pressão (`StepPuzzles`) e bosses abertos.

## 4. Raids Instanciadas por Portal (`data/world/raids.json`)
- Acessadas por portais físicos no mundo aberto via `InstancedRaidManager`.
- Validam nível mínimo, tamanho da Party (`MinPartySize..MaxPartySize`), chave opcional e **trava de tempo (*lockout*) persistida em SQLite (`raid_lockouts`)**.
- Cada instância executa seu próprio `AuthoritativeWorldLoop` 20 Hz com progressão de fases por percentual de vida do boss e entrega de recompensas com registro de lockout.
