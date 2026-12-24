# Aceite Final: Multi-Cliente sob 150 ms, Replay Determinístico & Meta de Carga (Plano 0)

## 1. Replay Determinístico (`WorldReplayRecorder` & `DeterministicReplayRunner`)
- Captura spawns externos, desconexões externas e todos os frames binários de intenção (`PacketCodec.Encode`) exatamente no tick autoritativo em que foram desenfileirados, ignorando efeitos internos gerados pela própria simulação (`_isExecutingTick`).
- `DeterministicReplayRunner.ReplayAndVerify` reconstrói o mundo do zero a partir da semente `DeterministicRng` e do log serializado, comprovando igualdade bit-a-bit do digest `SHA-256` do estado global e da contagem de pacotes emitidos.

## 2. Combate Multi-Cliente no Mesmo Mapa com Latência Simulada de 150 ms
- Validado com 3 clientes TCP reais (`TcpGameClient.SimulatedRoundTripLatencyMs = 150`, `75 ms` ida + `75 ms` volta em filas FIFO) conectados ao mesmo `TcpRealtimeServer` e `AuthoritativeWorldLoop`.
- Comprova movimento fluido via *input buffering* (`75 ms` de *lookahead*), formação de Party via chat, modos de luta/perseguição, runas via Crosshair, poções, marcação de agressor PvP e reprodução determinística da mesma sessão de rede.

## 3. Teste de Carga — Meta do Plano 0 (`150–300 CCU`, `< 4 ms/tick` p99)
- Reuso de buffer de atores por tick (`_tickActorBuffer`, zero alocações LINQ nos laços de 20 Hz) e particionamento espacial `SpatialAoiGrid` (`16×16` por andar `Z`).
- O teste de aceite sustenta **200 jogadores CCU + 100 monstros ativos (300 entidades)** em combate a `20 Hz` com **`p99 < 4.0 ms/tick`** (dentro do orçamento de `50 ms/tick`).
