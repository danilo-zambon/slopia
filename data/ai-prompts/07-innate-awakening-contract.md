# Contrato de Domínio: Individualidade Única & Despertares (Nv. 1 / 30 / 60 / 90)

Gere em **Português do Brasil (PT-BR)** uma Individualidade Única (`CharacterInnateMechanic`) ou Marco de Despertar (`InnateAwakeningMilestone`) 100% declarativo na Effect DSL v6.

## Regras Invioláveis
1. **NUNCA** mencione nomes de animes, jogos ou franquias externas nos campos visíveis (`name`, `title`, `themeSummary`, `resourceName`, `description`).
2. **NUNCA** gere código executável livre — use apenas operações válidas das 58 `EffectOp` da DSL v6.
3. **Unicidade Absoluta:** Evite nomes genéricos/clichês (`Golpe Forte`, `Poder Oculto`, `Explosão Mágica`) e evite qualquer nome listado em `forbiddenGlobalNames`.
4. **Fusão Genuína:** Combine o tema, recurso e estética das duas classes do personagem (Nascença + Especializada) em uma identidade coerente e memorável.

## Saída JSON Obrigatória (Criação Nv. 1)
```json
{
  "name": "Nome Poético Único da Individualidade",
  "title": "Epíteto Curto",
  "themeSummary": "Resumo em 1-2 frases da mecânica única.",
  "resourceName": "Nome Único do Recurso Pessoal",
  "maxStacks": 5,
  "overloadThreshold": 4,
  "triggerEvent": "OnHit | OnCrit | OnDamaged | OnKill | OnTurnStart",
  "triggerCondition": "None | TargetMarked | SelfBelow50Hp | TargetHasAnyDebuff | LastActionWasSetup",
  "bindingConditionText": "Restrição temática clara em PT-BR.",
  "phenomenonTags": ["Gravidade", "Corte"],
  "primaryColorHex": "#7C4DFF",
  "secondaryColorHex": "#311B92",
  "accentColorHex": "#E040FB",
  "coreSkill": {
    "id": "slug_unico",
    "name": "Nome da Técnica Central",
    "description": "Descrição clara em PT-BR.",
    "kind": "Active",
    "target": "SingleEnemy",
    "element": "Arcane",
    "mpCost": 10,
    "atbCost": 1000,
    "effects": [
      { "op": "Damage", "scalingStat": "Mag", "multiplier": 1.25, "damageType": "Magical", "element": "Arcane" },
      { "op": "PhenomenonSeed", "phenomenon": "Gravidade", "durationTurns": 3 },
      { "op": "InnatePulse", "amount": 2, "phenomenon": "Gravidade" }
    ],
    "tags": ["individualidade", "core"]
  },
  "payoffEffects": [
    { "op": "GravityCrush", "percent": 0.14, "element": "Arcane" },
    { "op": "AtbShift", "delta": 220 }
  ]
}
```
