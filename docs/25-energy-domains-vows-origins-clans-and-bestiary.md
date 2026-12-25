# 25 — Energia, Cura Reversa, Crítico Especial, Domínio, Votos, Origens, Clãs, Maldições, Boss Adaptativo e Bestiário

> **Última atualização:** 2026-12-25

Todos os sistemas abaixo usam o motor tempo real `20 Hz` (Plano 2), medem durações em **segundos** em dados versionados e entram no `HeadlessCombatSimulator`.

## 1. Energia, Cura Reversa e Crítico Especial (`data/balance/energy_combat_systems.json`)
- **Energia:** recurso único com **Reserva**, **Saída** e **Controle**, usado de forma distinta por cada uma das 26 vocações (`EnergyBehaviorKind`), com **Aprimoramento Corporal** (dreno contínuo por segundo) e **Exaustão de Energia** (`6.0s`).
- **Cura Reversa:** custo alto de energia, Controle mínimo, recarga em segundos (`10.0s`), afinidade em **Clérigo** (`clerigo`), **Paladino** (`paladino`) e **Xamã** (`xama`, equivalente naturalista). **Jamais revive** alvos mortos (`AllowRevive: false` validado em schema).
- **Golpe Crítico Especial ("Faísca Negra", termo provisório em `i18n`):** chance base de `1%` a `3%` escalada pelo Controle, com teto (`25%`), crescendo em sequência dentro da janela de `8.0s`, concedendo o estado **Zona** por `12.0s`.

## 2. Expansão de Domínio & Votos Vinculantes (`data/balance/domain_and_vows.json`)
- **Expansão de Domínio (termo provisório em `i18n`):** exige **Evolução III**, dura em segundos, aplica acerto garantido, aciona **Queima Temporária da Individualidade** (`12.0s`) ao encerrar, suporta **Contramedidas** (`SimpleDomain`, `HollowBasket`, `FallingBlossom`) e **Confronto de Domínios** (*Domain Clash*).
- **Votos Vinculantes:** 10 votos nas 5 categorias (**Ação**, **Condição**, **Tempo**, **Informação** e **Custo**) com orçamento (`10`), slots (`3`) e **penalidade severa por quebra** em segundos.

## 3. Origens, 10 Clãs Originais, Graus, Missões e Véus (`data/world/origins_and_clans.json`, `grades_and_missions.json`)
- **Origens (sorteio determinístico):** **Comum `80%`**, **Clã `14%`**, **Receptáculo `4%`** e **Restrição Celeste `2%`** (energia nula/mínima, atributos físicos elevados e filtro exclusivo para individualidades físicas).
- **10 Clãs Originais:** traço hereditário, técnica comum, rivalidades entre clãs e missões próprias.
- **Graus (`Grade4` a `SpecialGrade`) & Quadro de Missões por Zona:** promoção via missões + exames em **Véus**.
- **Véus (`VeilInstanceManager`):** áreas isoladas válidas **exclusivamente** para **Raids** e **Exames de Promoção**.

## 4. Maldições, Bosses Adaptativos, Bestiário/Registro Público e Interface (`data/world/curses_and_bestiary.json`)
- **Maldições:** classificadas por grau, com opção de **Exorcismo** ou **Absorção** (sujeita a limite por grau e **perda definitiva** ao ser destruída/consumida) e drop de **Fragmentos de Boss**.
- **Bosses Adaptativos:** acumulam resistência crescente (`+12%` por repetição da mesma skill/elemento dentro de `20s`) até teto configurável (`65%`).
- **Bestiário & Registro Público:** fraquezas, lore em `i18n`, pequenos bônus de dano por estudo, e perfil público exibindo Grau, Clã, Origem e apenas técnicas já reveladas.
- **Interface (`TibiaClientHudState`):** Aura de Energia (ausente na Restrição Celeste), ícones de estado e Tela de Despertar.
