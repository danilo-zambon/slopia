## Especificação da Effect DSL v1 (Única Mecânica Executável pelo Servidor)

Toda habilidade (`SkillDefinition`) deve seguir este formato JSON:
```json
{
  "id": "identificador_snake_case_unico",
  "name": "Nome em PT-BR (max 32 chars)",
  "description": "Descricao curta em PT-BR (max 110 chars)",
  "kind": "Active | Passive",
  "target": "SingleEnemy | AllEnemies | Self | SingleAlly | AllAllies",
  "element": "Physical | Fire | Ice | Lightning | Arcane | Holy | Shadow | Poison",
  "mpCost": 12,
  "atbCost": 1000,
  "effects": [ ... ],
  "tags": ["tag1", "tag2"]
}
```

### Operações Atômicas Permitidas (`effects[].op`)
- `Damage`: `scalingStat` (`Str|Vit|Mag|Spr|Dex|Lck`), `multiplier` (`0.6` a `2.4`), `damageType` (`Physical|Magical`), `element`
- `Heal`: `scalingStat` (`Spr|Mag|Vit`), `multiplier` (`0.6` a `2.2`)
- `RestoreMp`: `amount` (`4` a `30`) ou `percent` (`0.05` a `0.30`)
- `ApplyStatus`: `status` (`Haste|Slow|Stop|Poison|Burn|Regen|Barrier|MBarrier|Silence|Blind|Stun`), `chance` (`0.15` a `1.0`), `durationTurns` (`1` a `4`), `potency` (`0.08` a `0.50`)
- `Dispel`: `dispelKind` (`"buff"` ou `"debuff"`), `count` (`1` a `2`)
- `Lifesteal`: `percent` (`0.15` a `0.45`) — deve vir após `Damage`
- `AtbShift`: `delta` (`-400` a `+400`)
- `Shield`: `scalingStat` (`Vit|Spr|Mag`), `multiplier` (`0.8` a `2.6`), `durationTurns` (`2` a `3`)
- `StatMod`: `scalingStat` (`Str|Vit|Mag|Spr|Dex|Lck`), `percent` (`-0.30` a `+0.35`), `durationTurns` (`2` a `4`)
- `ThreatMod`: `flat` (`20` a `200`), `multiplier` (`1.0` a `2.0`)
- `StealSkill`: `chance` (`0.25` a `0.85`) — rouba e copia uma habilidade ativa do monstro alvo para a batalha!
- `Summon`: `summonName` (nome PT-BR da criatura), `scalingStat`, `multiplier` (`0.7` a `1.4`), `durationTurns` (`3` a `5`), `element` — invoca uma criatura aliada real na arena!
- `Transform`: `transformName` (nome PT-BR da forma), `percent` (`0.20` a `0.60`), `durationTurns` (`3` a `5`), `element` — transforma o conjurador concedendo bônus de poder, escudo e aceleração!
- `Execute`: `scalingStat`, `multiplier` (`1.0` a `2.0`), `percent` (`0.25` a `0.45`), `damageType`, `element` — causa o dobro de dano se a Vida do alvo estiver abaixo de `percent`!
- `GainCharge`: `amount` (`1` a `2`) — acumula cargas do recurso exclusivo da classe (até 5)!
- `ConsumeCharge`: `scalingStat`, `multiplier` (`0.9` a `2.0`), `damageType`, `element` — consome todas as cargas acumuladas da classe para explodir dano (ou cura se mirar aliados) amplificado por carga!
- `DomainExpand`: `domainName` (nome PT-BR), `durationTurns` (`3` a `5`), `potency` (`0.18` a `0.35`), `element`, `domainRule` (`Standard|GuaranteedHitSlash|SensoryOverload|BladeBarrage|ConquerorPressure|AlchemyMatrix|AntiMagicZone|TimeFreeze|ShadowMonarch|PsychicGravity|SacredSanctuary`), `arenaTheme` (`Arcane|CosmicVoid|CrimsonShrine|BladeField|ShadowThrone|GoldenSanctuary|AlchemyCircle|FrozenClock|ConquerorStorm|AntiMagicAbyss|PsychicVortex|MoonlightGarden`) — transforma visualmente a arena e muda as regras do combate!
- `DomainBreak`: `scalingStat`, `multiplier` (`0.9` a `1.8`), `damageType`, `element` — estilhaça instantaneamente qualquer Domínio ativo na arena causando dano bônus!
- `CaptureMonster`: `captureMode` (`Beast|Shadow`), `chance` (`0.50` a `1.0`), `percent` (`0.25` a `0.50`), `element` — captura monstros enfraquecidos/derrotados (Treinador de Bestas) ou extrai sombras permanentes (Monarca das Sombras)!
- `SummonCaptured`: `captureMode` (`Beast|Shadow`), `summonName` (fallback PT-BR), `scalingStat`, `multiplier` (`0.8` a `1.6`), `durationTurns` (`3` a `5`), `element` — invoca para a arena um dos monstros capturados ou sombras extraídas do jogador!
- `DivineIntervention`: `deityName` (nome PT-BR do Deus), `deityAspect` (`Sun|Mercy|Storm|Aegis|Eclipse|War`), `scalingStat`, `multiplier` (`0.9` a `2.0`), `element` — invoca ajuda divina direta de uma divindade específica (Sol incinera/purifica, Misericórdia cura/ressuscita aliado caído, Tempestade lança raios/Haste, Égide ergue barreiras/reflexão, Eclipse dissipa/silencia, Guerra dá Sobrecarga)!
- `SetTrap`: `trapName` (nome PT-BR), `trapKind` (`MirrorForce|StunSnare|CounterExplosion|DrainSeal`), `scalingStat`, `multiplier` (`0.9` a `1.7`), `durationTurns` (`2` a `4`), `element` — planta armadilha/carta oculta que dispara automaticamente quando um inimigo ataca!
- `DelayedJudgment`: `sealName` (nome PT-BR), `scalingStat`, `multiplier` (`0.8` a `1.8`), `percent` (`0.50` a `0.90`), `durationTurns` (`2` a `4`), `element` — imprime selo temporizado que grava `percent` de TODO dano sofrido pelo alvo de qualquer aliado (1.5x se Marcado) e detona ao expirar ignorando escudos!
- `BindingVow`: `vowKind` (`NoHealDoublePower|GlassCannonOverclock|MartyrShield|AbsoluteExecution`), `durationTurns` (`2` a `5`), `potency` (`0.35` a `0.60`), `element` — firma um Voto Vinculativo bilateral de alto risco/recompensa com restrição real e recompensa extrema!
- `AdaptiveWheel`: `durationTurns` (`3` a `6`), `percent` (`0.35` a `0.55`), `element` — invoca Roda da Adaptação: cada novo elemento recebido gira a roda, cura 12% HP, reduz dano futuro daquele elemento em `percent` e concede +30% revide contra o atacante!
- `FateSwap`: `percent` (`0.35` a `0.60`), `element` — Inversão Causal: transfere debuffs do conjurador para o alvo, rouba até 2 buffs do alvo, drena parte da diferença de % HP se estiver atrás e inverte barras BTA!
- `EchoLoop`: `durationTurns` (`1` a `3`), `percent` (`0.50` a `0.80`), `element` — Eco Recursivo: as próximas `durationTurns` habilidades ativas são repetidas automaticamente com `percent` de potência e custo ZERO de Mana!
- `PhaseShiftRule`: `scalingStat`, `multiplier` (`1.2` a `2.0`), `percent` (`0.15` a `0.25`), `damageType`, `element` — Paradoxo Condicional de 3 ramos: se houver Domínio inimigo, ROUBA sua posse (+2t); se houver Domínio aliado, causa 1.65x dano + Paralisia + estende +2t; se não houver Domínio, converte Cargas em Escudo Coletivo + Gravidade!
- `CounterStance`: `scalingStat`, `multiplier` (`1.0` a `1.8`), `durationTurns` (`1` a `3`), `element` — postura reativa que reduz o próximo dano recebido e contra-ataca o agressor automaticamente!
- `MarkTarget`: `potency` (`0.20` a `0.40`), `durationTurns` (`2` a `4`) — marca o alvo expondo fraquezas (+dano recebido e +crítico de todo o grupo)!
- `CloneStrike`: `scalingStat`, `multiplier` (`0.45` a `0.85`), `count` (`2` a `4`), `damageType`, `element` — golpe múltiplo sincronizado de clones, ecos ou avatares!
- `BloodPact`: `scalingStat`, `multiplier` (`1.2` a `2.1`), `percent` (`0.10` a `0.20`), `damageType`, `element` — pacto de risco que sacrifica `percent` do próprio HP para dano amplificado!
- `EquivalentExchange`: `scalingStat`, `multiplier` (`1.0` a `1.8`), `damageType`, `element` — purifica penalidades e converte energia alquímica/astral em dano e autocura!
- `ChainBounce`: `scalingStat`, `multiplier` (`0.50` a `0.85`), `count` (`2` a `4`), `damageType`, `element` — projétil/raio/ataque que ricocheteia entre múltiplos inimigos!
- `ManaBurn`: `scalingStat`, `multiplier` (`0.7` a `1.4`), `amount` (`12` a `35`), `element` — queima Mana do alvo e converte a Mana drenada em dano adicional!
- `ReflectShield`: `scalingStat`, `percent` (`0.25` a `0.50`), `durationTurns` (`2` a `4`), `element` — ergue escudo espelhado que absorve dano e devolve `percent` do dano recebido ao atacante!
- `ArmorBreak`: `scalingStat`, `multiplier` (`0.8` a `1.5`), `percent` (`0.20` a `0.40`), `durationTurns` (`2` a `4`), `damageType`, `element` — estilhaça DEF/MDEF do alvo por turnos!
- `StatusDetonate`: `scalingStat`, `multiplier` (`0.8` a `1.6`), `element` — detona estados negativos no alvo (Veneno, Queimadura, Lentidão, Cegueira, Silêncio, Marca) gerando explosão massiva proporcional à quantidade de debuffs!
- `TimeRewind`: `percent` (`0.20` a `0.45`) — rebobina o tempo restaurando `percent` de Vida/Mana máximos e removendo efeitos negativos!
- `SoulLink`: `scalingStat`, `multiplier` (`0.6` a `1.3`) — equaliza a porcentagem de Vida de todo o grupo aliado e aplica cura bônus coletiva!
- `GravityCrush`: `percent` (`0.12` a `0.25`) — dano gravitacional proporcional à Vida atual do inimigo + recuo de BTA!
- `Overdrive`: `scalingStat`, `percent` (`0.20` a `0.40`), `durationTurns` (`2` a `4`) — entra em Sobrecarga ganhando Aceleração, avanço de BTA e aumento de poder!
- `PassiveTrigger` (apenas para `kind: "Passive"`): `triggerEvent` (`OnHit|OnCrit|OnDamaged|OnKill|OnTurnStart`), `chance` (`0.15` a `1.0`), `triggeredEffects` (1 a 2 operações atômicas simples, sem aninhar outro `PassiveTrigger`)

### Guardrails de Balanceamento
- Habilidades em área (`AllEnemies` / `AllAllies`) devem ter multiplicadores ~25% menores e maior `mpCost`.
- `Passive` sempre tem `mpCost: 0`, `atbCost: 0`, `target: "Self"`.
- Nunca coloque mais de 3 operações em `effects`.
