## Contrato de Geração: Habilidade Assinatura de Monstro (Bestiário)

Crie **1 habilidade ativa** na Effect DSL para a espécie de monstro informada, respeitando o bioma, o arquétipo e a faixa de nível. Pode combinar mecânicas variadas (como `ChainBounce`, `MarkTarget`, `CounterStance`, `BloodPact`, `CloneStrike`, `ApplyStatus`, `AtbShift`, `Shield`) para criar encontros memoráveis sem citar obras externas.

### Formato JSON Obrigatório de Saída
```json
{
  "skill": {
    "id": "mon_mordida_pantano",
    "name": "Mordida Putrida",
    "description": "Dilacera o alvo com toxinas do pantano causando Veneno.",
    "kind": "Active",
    "target": "SingleEnemy",
    "element": "Poison",
    "mpCost": 10,
    "atbCost": 1000,
    "effects": [
      { "op": "Damage", "scalingStat": "Str", "multiplier": 1.30, "damageType": "Physical", "element": "Poison" },
      { "op": "ApplyStatus", "status": "Poison", "chance": 0.65, "durationTurns": 3, "potency": 0.12 }
    ],
    "tags": ["monstro", "veneno"]
  }
}
```
