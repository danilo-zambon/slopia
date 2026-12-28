# 27 — Guia de Level Design, Autotiling e Estilo Visual do Mundo 2D Oblíquo

> **Objetivo:** Consolidar os princípios técnicos e artísticos de mundos 2D oblíquos clássicos (~45° topo-esquerda) — estudados a partir de literatura pública de level design e ferramentas de mapeamento como RME (`grounds.xml` / `borders.xml`), **sem baixar, decalcar ou copiar mapas/sprites externos** — harmonizados com a pasta `PixelArt/`, `data/sprites/otsp/` e a `MasterPalette216` do Slopia.

---

## 1. Projeção Oblíqua (~45° Topo-Esquerda), Luz e Sombra
1. **Geometria da Grade:** Cada SQM base tem `32×32 px` (exibido em zoom inteiro `1× = 32 px` ou `2× = 64 px` com `SamplerState.PointClamp`). Objetos `2×1`, `1×2` e `2×2` (árvores altas, paredes 2.5D, escadas de subir, postes, telhados) projetam-se **para cima (`-Y`) e para a esquerda (`-X`)**, ancorados sempre pelo canto inferior-direito do tile lógico.
2. **Direção Única de Luz (Noroeste / Topo-Esquerda):**
   - Faces superiores e bordas norte/oeste recebem tons claros.
   - Faces frontais (sul) e laterais direitas (leste) recebem meio-tom e sombra própria.
   - Sombras projetadas caem curtas (`2–5 px`) para **sudeste (baixo-direita)**.
3. **Contorno vs. Piso Contínuo:**
   - **Pisos (`Ground`) e Bordas (`GroundBorder`):** **nunca** usam contorno preto fechado `1px`, para não criar efeito de grade ("xadrez"). A separação entre materiais ocorre por contraste tonal suave + textura irregular de grãos/folhas/pedregulhos.
   - **Objetos Verticais, Estruturas e Criaturas:** contorno escuro `1px` (`#101010` / tom mais escuro do material na `MasterPalette216`) sem anti-serrilhado contra pixels transparentes (`alpha = 0` ou `255`).

---

## 2. Sistema de Prioridade (`z-order`) e Autotiling 12-Peças → 47 Máscaras
Para evitar cortes retos entre terrenos, todo piso possui prioridade estrita `zOrder`:

| Ordem | Terreno Base | `zOrder` | Comportamento de Borda |
|---:|---|---:|---|
| 1 | Água Profunda / Mar (`Water`) | `100` | Recebe margens de areia, terra, lodo ou rocha costeira |
| 2 | Água Turva de Pântano (`SwampWater`) | `200` | Recebe margens de lodo/raízes e juncos |
| 3 | Lava Incandescente (`Lava`) | `300` | Recebe crosta basáltica escura (`VolcanicRock`) |
| 4 | Lodo de Pântano (`SwampMud`) | `1000` | Transita sobre água; cede para grama/terra |
| 5 | Areia / Litoral / Deserto (`Sand`) | `1500` | Transita sobre água; cede para terra/grama |
| 6 | Terra Batida / Caverna (`Dirt` / `CaveFloor`) | `2000` | Base de trilhas, clareiras e entradas subterrâneas |
| 7 | Solo Morto / Cinzas (`DeadEarth` / `AshGround`) | `2500` | Transita sobre terra/areia com rachaduras irregulares |
| 8 | Grama de Campos (`Grass`) | `3000` | Cobre areia, terra e lodo com franja orgânica |
| 9 | Grama Densa de Floresta / Selva (`DarkGrass` / `JungleGrass`) | `3400` | Cobre grama comum em manchas orgânicas |
| 10 | Estrada Pavimentada (`Road` / `CobbleRoad`) | `4000` | Meio-fio irregular de pedras sobre terra/grama |
| 11 | Rocha de Montanha / Basalto (`MountainRock` / `VolcanicRock`) | `4500` | Escarpa/sopé rochoso sobre qualquer solo |
| 12 | Neve / Gelo Alpino (`Snow` / `Ice`) | `5000` | Franja branca acumulada sobre rocha, terra e grama fria |
| 13 | Lajota Urbana / Ponte (`TownStone` / `WoodFloor` / `DungeonFloor`) | `5500` | Acabamento arquitetônico limpo |

### Álgebra das 12 Peças Direcionais (Cobrindo 100% das 256 Vizinhanças / 47 Máscaras Blob)
Para cada terreno invasor $T$ com `zOrder(T) > zOrder(P)` adjacente ao tile $P$, avaliamos os 8 vizinhos `(N, NE, E, SE, S, SW, W, NW)`:
- **4 Lados Retos Irregulares:** `N`, `E`, `S`, `W` (`5–10 px` de penetração com silhueta ondulada assimétrica — nunca reta!).
- **4 Curvas Internas Côncavas (`DNW`, `DNE`, `DSE`, `DSW`):** aplicadas quando os dois cardinais adjacentes possuem $T$ (ex.: $N \land W \Rightarrow \text{DNW}$), arredondando enseadas e cantos internos.
- **4 Pontas Externas Convexas (`CNW`, `CNE`, `CSE`, `CSW`):** aplicadas exclusivamente quando **apenas a diagonal** possui $T$ e ambos os cardinais adjacentes não possuem ($\neg N \land \neg W \land NW \Rightarrow \text{CNW}$).
- **Passagens de 1 Tile de Largura:** resolvidas naturalmente pela composição de peças opostas no mesmo tile (ex.: istmo horizontal `N + S`; corredor vertical `W + E`; ponta de península `DNW + DNE` ou `N + W + E`), garantindo **zero encontros secos** em todos os andares.

---

## 3. Escala, Ritmo Espacial e Decoração Causal ("Feito à Mão")
1. **Larguras de Referência:**
   - Estradas principais entre cidades: `3 SQMs` com leve sinuosidade A\* e acostamento ocasional de terra/pedras; trilhas secundárias para hunts/ruínas: `2 SQMs`.
   - Rios: `3 a 7 SQMs` (estreitando em vaus/pontes de `3–4 SQMs` e alargando em lagos/deltas).
   - Loops de Hunt: corredores/clareiras encadeadas de `3 a 7 SQMs` (permitindo kiting, esquiva de telegrafias e passagem sem travar em gargalos involuntários de 1 SQM, reservando estreitamentos de `1–2 SQMs` apenas para **bolsos táticos de descanso/defesa**).
2. **Lei de Agrupamento e Respiro Vazio:**
   - **Proibido ruído uniforme ("confete"):** árvores, arbustos, pedras e ossos nascem em **pequenos clusters causais de 2 a 5 elementos** encostados a paredes, margens ou copas, mantendo **`55%–70%` dos tiles caminháveis completamente limpos**.
   - **Causalidade Estrita:** juncos/ Vitória-régia/seixos a `<= 2 SQMs` da água; talus/pedregulhos a `<= 2 SQMs` do pé de montanhas; ossadas/sangue seco/totens a `<= 3 SQMs` de covis ou fronteiras perigosas; móveis exclusivamente dentro de construções fechadas.
   - **Anti-Repetição Local:** variações de piso e vegetação usam hash espacial *blue-noise* que proíbe a mesma variante visual em vizinhos ortogonais diretos.

---

## 4. Cadência de Animações e Iluminação Atmosférica
1. **Sincronia Líquida Global:** Água, bordas animadas de margem, cachoeiras e lava compartilham o mesmo relógio global (`4–5 FPS`), evitando que ondas quebrem fora de fase entre tiles vizinhos.
2. **Desfase Orgânico de Fogo e Brisa:** Fogueiras, tochas, braseiros, postes acesos e vegetação com brisa somam offset determinístico por coordenada `(X * 31 + Y * 17) % Phases` (`6–8 FPS`), criando cintilação viva.
3. **Luz Quente em Cavernas e à Noite:** Fontes de chama emitem halo radial suave (`raio 4–6 SQMs`, tom âmbar quente) sobre a penumbra azulada noturna (`0.35`) e escuridão subterrânea (`Z < 0`, base `0.14`), processando exclusivamente a janela visível `15×11`.
