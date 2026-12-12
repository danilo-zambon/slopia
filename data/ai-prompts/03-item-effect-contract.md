## Contrato de Geração: Efeito e Identidade de Item (Raro / Épico / Lendário / Mítico)

Crie um **nome marcante em PT-BR**, uma **descrição curta de lore** e **1 habilidade (`grantedSkill`) na Effect DSL** coerente com o slot do equipamento, a raridade, o nível e (quando fornecido) as duas classes do personagem. Combine criativamente mecânicas exclusivas (como `ChainBounce`, `CounterStance`, `MarkTarget`, `GainCharge`, `ConsumeCharge`, `EquivalentExchange`, `DomainExpand`, `Summon`, `Transform`, `StealSkill`) com efeitos temáticos — nunca cite nomes de jogos ou animes externos.

### Formato JSON Obrigatório de Saída
```json
{
  "name": "Lamina do Crepusculo",
  "description": "Forjada em ferro estelar, pulsa com ecos temporais a cada golpe.",
  "grantedSkill": {
    "id": "itm_eco_crepusculo",
    "name": "Eco do Crepusculo",
    "description": "Passiva: 30% de chance ao acertar de atrasar o BTA do alvo.",
    "kind": "Passive",
    "target": "Self",
    "element": "Arcane",
    "mpCost": 0,
    "atbCost": 0,
    "effects": [
      {
        "op": "PassiveTrigger",
        "triggerEvent": "OnHit",
        "chance": 0.30,
        "triggeredEffects": [
          { "op": "AtbShift", "delta": -180 }
        ]
      }
    ],
    "tags": ["item", "tempo"]
  }
}
```
