# Effect DSL Espacial, Domínios & Simulador Headless (`20 Hz`)

## 1. Operações Espaciais Declarativas (`RealtimeEffectOpKind`)
- **`DirectDamage` / `PeriodicDamage` / `DirectHeal` / `ShieldBarrier` / `ResourceDelta`:** Dano instantâneo ou periódico em ticks reais (`TickIntervalMs`), escudos absorvedores e cura bloqueável por Voto Vinculativo (`ForbidsSelfHeal`).
- **`ParryWindow`:** Abre janela real em ticks (`DurationMs`). Golpes recebidos na janela sofrem `-65%` de dano, habilitam janela de *riposte* condicional (`RequiresParrySuccess`) e disparam contra-ataque automático.
- **`ApplyMark` & `ConsumeMark`:** Combos de preparação → detonação (`1.75×` potência + restauro de recurso ao consumir a marca).
- **`MovementControl` & `Displacement`:** Enraizamento/atordoamento com *Diminishing Returns* anti-stunlock, além de puxão (`DisplacementSqm < 0`), empurrão (`> 0`) e avanço (*dash*) validados tile-a-tile contra paredes e *Protection Zone*.
- **`SpawnTemporaryWall` / `SpawnGroundTrap` / `SummonEntity`:** Paredes estilo *Magic Wall* que bloqueiam movimento e *LoS* restaurando o terreno ao expirar; armadilhas ocultas no piso; e invocações com corpo físico (`body-block`) e IA própria.
- **`ExpandSpatialDomain` & Disputa de Domínio (`SpatialDomainRules`):** Cria perímetro físico no mapa `(X, Y, Z, Raio)` bloqueando travessia a pé e aplicando *sure-hit* que ignora obstáculos internos. Domínios rivais sobrepostos entram em **Domain Clash**: se a diferença de refinamento for `< 35%`, os *sure-hits* se anulam mutuamente; se `>= 35%`, o domínio superior estilhaça o inferior.

## 2. Portão 4 do Approval Studio (`HeadlessCombatSimulator`)
Toda skill candidata roda 300 ticks (`15s` a 20 Hz) em menos de `1 ms` de CPU antes da aprovação, exigindo `0` exceções, impacto mensurável e `TargetControlLockRatio <= 85%`.
