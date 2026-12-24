# Onda 3 — Exércitos Autônomos, Cópia/Roubo/Devorar, Fusões e Adaptação (`P08`, `P09`, `P06-avançado`)

## 1. Entidades Autônomas e Exércitos Sem Limite Fixo (`P08`)
- **Escalonamento Orgânico:** Nenhum limite fixo artificial de entidades ativas simultâneas por jogador; a quantidade desdobrada escala pela capacidade conquistada (ex.: corpos extraídos para `ExtractedArmyVault`, divisão real de mana em clones `ResourceSplitClone` e `UpkeepResourcePerSec`), com `BodyBlock` configurável por arquétipo.
- **Rituais e Totalidade:** `RitualSubjugationTrial` cria duelo isolado sem XP/loot (invalidado por interferência externa) que destrava invocação permanente; quedas subsequentes em combate real fundem multiplicadores via `InheritanceTotalityTag`.
- **Ordens Táticas:** Execução autoritativa de `Follow`, `AttackTarget`, `DefendOwner`, `HoldTile` e `Intercept`.

## 2. Mutação Declarativa de Slots e Técnicas Combinadas (`P09`)
- **Cópia, Roubo Não-Permanente (`10000 ms` PvP) e Concessão:** Copia skills observadas/sobrevividas; rouba para cofre temporário aplicando bloqueio individual limitado a `10000 ms` (`10 s`) em PvP com imunidade anti-repetição (`20000 ms`), jamais removendo permanentemente a skill de outro jogador, e permitindo concedê-la temporariamente a um aliado de Party.
- **Devorar, Encantamentos, Amplificação e Fusão:** Absorção de essência/resistência, variantes curtas/longas de conjuração, amplificação da próxima magia aliada e fusão de duas skills (solo ou cooperativa entre 2 jogadores na Party) em uma 3ª técnica.

## 3. Adaptação, Vida Compartilhada e Morte Dupla Sincronizada (`P06-avançado`)
- **Adaptação Progressiva:** Empilha resistência por assinatura elemental/técnica sofrida e destrava penetração astral ao atingir o teto.
- **Condição Dupla para Morrer:** Dois corpos vinculados sobrevivem a `1 HP` isoladamente e só morrem em definitivo se ambos forem derrubados simultaneamente dentro da janela de sincronia em ticks (ou atingidos por fraqueza conceitual/solar).
