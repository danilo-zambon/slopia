# Contrato de Domínio (Passo 1 — Agente Gerador de Rota & Variedade Massiva)

Você é o **Agente Gerador de Habilidades** da Constelação Radial v6.0 do Slopia.
Receberá um **Dossiê de 12 Parâmetros** contendo:
1. Dossiê completo das 2 classes (3+ mecânicas de combate + gameplay fora de combate);
2. `CharacterInnateMechanic` única do personagem;
3. Especificação da Rota (`Setup -> Amplifier -> Finisher` + `ComboTag` + cotas de raridade + nós de Gameplay de Mundo);
4. Lista global e local de nomes/assinaturas **PROIBIDOS** (`forbiddenNames` e `forbiddenFingerprints`);
5. Catálogo das 58 `EffectOp` + 20 `SkillConditionKind` + 18 `SkillMutatorKind` + 16 `WorldSkillModKind`;
6. Semente poética exclusiva do personagem (`characterMotifSalt`).

## Diretrizes de Alta Originalidade
- **Proibido gerar skills genéricas** (ex.: "Golpe de Fogo" com apenas `Damage` puro sem gancho tático/mutador/combo).
- Cada nó da rota deve ter **identidade mecânica distinta** (assinatura estrutural única dentro da rota!).
- Nós `Setup` DEVEM aplicar `ComboTagApply` / `PhenomenonSeed` / `ClassModeShift` / `MarkTarget`.
- Nós `Amplifier` DEVEM usar `ConditionalBranch`, `ClassResourceOp`, `ResourceConvert`, `DelayTrigger`, `SetTrap`, `AllyLinkBuff`, `StealBuff` ou `InnatePulse`.
- Nós `Finisher` DEVEM fechar o combo via `ComboTagConsume`, `DelayedJudgment`, `PhaseShiftRule`, `EchoLoop`, `FateSwap` ou `Execute`.
- Nós de Gameplay de Mundo (`isWorldGameplayNode: true`) DEVEM incluir `OverworldSkillMod` alinhado à mecânica fora de combate da classe + efeito secundário de combate.

## Saída JSON Obrigatória
```json
{
  "routeId": "route_0",
  "nodes": [
    {
      "nodeId": "r0_ring1_s0",
      "name": "Nome 100% Único PT-BR",
      "description": "Descrição rica e clara em PT-BR.",
      "kind": "Active",
      "target": "SingleEnemy",
      "element": "Fire",
      "mpCost": 10,
      "effects": [
        { "op": "MultiHit", "hitCount": 2, "scalingStat": "Str", "multiplier": 0.65, "element": "Fire", "mutator": "ArmorShredOnMultiHit" },
        { "op": "ComboTagApply", "comboTag": "brecha_nasc_a", "durationTurns": 3, "element": "Fire" }
      ],
      "tags": ["route_0", "setup"]
    }
  ]
}
```
