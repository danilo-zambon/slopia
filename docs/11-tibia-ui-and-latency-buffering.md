# Interface Completa Estilo Tibia & Input Buffering sob 150 ms de Latência

## 1. Organização da Interface (`Slopia.Client`)
- **Viewport Central (`17 × 11` tiles):** terrenos/paredes 3/4, corpos físicos saqueáveis no chão, VFX procedurais e alertas de impacto atrasado, criaturas com barra de HP e moldura vermelha de *Target Lock*, balões de fala e cursor **Crosshair (`+`)** para mira em tile ou criatura.
- **Coluna Lateral Direita (de cima para baixo, padrão Tibia):**
  1. **Minimapa Multi-Andar (`Z = -3..+2`):** memória persistente de terrenos explorados e marcação de escadas (`StairsUp`/`StairsDown`) + resumo de Nível, XP, Ouro e Capacidade (`Cap` em `oz`).
  2. **Barras de Vida e Energia (`VIDA` e `FLUXO`).**
  3. **Equipamentos (Grade Paperdoll 9 Slots) + Botões de Luta (`Ofensivo`, `Equilibrado`, `Defensivo`) e Perseguição (`Parado`, `Seguir`).**
  4. **Battle List Clicável** (suporta tanto travar alvo quanto disparar runa/skill com Crosshair armado).
  5. **Inventário / Mochila (20 slots)** com sprites reais, contagem de cargas/pilhas e atalho de saque de corpo adjacente.
- **Hotbar (`F1..F8` / `1..8`) & Console de Chat/Log:** 8 atalhos mistos (skills, poções e runas) + abas `LOCAL`, `PARTY` e `SERVER LOG` com entrada de texto e comandos `/party`.

## 2. Responsividade sob 150 ms de Latência Simulada
- `TibiaClientHudState.RequestOrPumpBufferedMove` enfileira até 1 mudança direcional durante o passo e antecipa o envio em `75 ms` (meio RTT de `150 ms`) com base no `StepDurationTicks` confirmado pelo servidor.
- `TcpGameClient.SimulatedRoundTripLatencyMs` injeta atraso simétrico em canais FIFO estritos (sem reordenar frames TCP), mantendo o servidor 100% autoritativo.
