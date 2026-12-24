# Onda 2 — Formas, Roleta/Sorteio, Contratos, Regras de Área e Controle (`P07`, `P10`, `P11`, `P12`)

## 1. Substituição Reversível de Barra, Forma, Tamanho e Corpo (`P07`)
- **`LoadoutOverrideStack`:** Pilha reversível no servidor que unifica transformações em estágios, redimensionamento de *footprint* (`1×1..3×3`), conjuntos temporários de skills travados até cumprir número mínimo de usos, liberação de limitadores, transformação forçada de alvo e troca mútua de corpo/aparência/barra.
- **Políticas de Contexto:** Em PvP, transformações forçadas e trocas de corpo respeitam o teto de `2500 ms` com imunidade anti-repetição (`10000 ms`); contra Bosses convertem-se em penalidade defensiva sem quebrar fases.

## 2. Sorteio Autoritativo, Contratos, Disputas e Leis de Área (`P10`)
- **Sorteio Ponderado e Modificadores de Sorte:** Executado exclusivamente em `DeterministicRng` com suporte a previsão do próximo resultado, exclusão de repetição, viés emergencial em vida crítica, *Jackpot* regenerativo e reescrita de desfecho fatal aliado na Party.
- **Checklist sobre o Alvo, Disputa de Reserva e Regra Simétrica na Área:** Suporte a pré-condições cumulativas (`melee_touch`, `mark_applied`), disputa simétrica de reserva máxima (onde até o conjurador perde se tiver menos reserva real) e leis de área que valem igualmente para o próprio conjurador.

## 3. Override de Controlador, Cadeia de Formas e Progressão com Teto (`P11` & `P12`)
- **`P11`:** Inversão direcional de movimento e mira (`N↔S`, `L↔O` e diagonais), controle temporário de marionete, modo *Berserk* com perda de controle ignorando CC, modo automático tático com esquiva de telegrafias e cadeia sequencial de formas com janela de ritmo.
- **`P12`:** Contadores de crescimento por repetição/feitos estritamente limitados por `HardBonusCap`, evolução condicional de servos por nomeação com reserva permanente de energia máxima e risco de sobrecarga por dupla ignição de armas vivas.
