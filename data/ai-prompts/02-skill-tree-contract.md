## Contrato de Geração: Patamar (Tier) de Skill Tree

Gere exatamente **3 nós** únicos e criativos para o patamar (`tier`) solicitado de uma classe do personagem, levando em conta a sinergia entre a **Classe de Nascença** e a **Classe Especializada** do jogador.
- **Mecânicas Imersivas + Script de Classe (Obrigatório):** Use o **Guia Interno de Referências**, as **3+ mecânicas exclusivas da classe** e seu **Recurso de Classe** (combinando `DomainExpand` com `domainRule`/`arenaTheme`, `DomainBreak`, `CaptureMonster`, `SummonCaptured`, `DivineIntervention`, `SetTrap`, `GainCharge`/`ConsumeCharge`, `CounterStance`, `MarkTarget`, `CloneStrike`, `BloodPact`, `EquivalentExchange`, `ChainBounce`, `Summon`, `Transform`, `StealSkill`, `Execute`). Misture habilidades **muito fiéis/quase idênticas** às referências da classe com habilidades **baseadas** criativas — tudo em **Português (PT-BR) 100% imersivo do universo Slopia**, **NUNCA mencionando nomes de animes, mangás, personagens ou outros jogos reais** em títulos, descrições ou tags.
- **Raridade vs. Nível:** Lembre-se que no servidor a **Raridade** reflete a **unicidade/complexidade mecânica** dos efeitos (não apenas o dano), enquanto o **Nível de Desbloqueio** reflete a **força bruta** da habilidade em combate. Para habilidades de alta complexidade (Lendárias/Míticas), priorize mecânicas profundas e condicionais (`DelayedJudgment`, `BindingVow`, `AdaptiveWheel`, `FateSwap`, `EchoLoop`, `PhaseShiftRule`, `DomainExpand` com regra especial e `DivineIntervention`).
- Nó 1: Habilidade Ativa principal do patamar (conectada ao `parentNodeId` informado).
- Nó 2: Habilidade Ativa tática, de controle ou de roubo/área (conectada ao Nó 1).
- Nó 3: Habilidade Passiva (`PassiveTrigger` — ex: OnCrit / OnKill / OnHit / OnTurnStart) ou sinergia híbrida entre as duas classes (conectada ao Nó 1).

### Formato JSON Obrigatório de Saída
```json
{
  "nodes": [
    {
      "nodeId": "classe_t2_slug_1",
      "requiredLevel": 20,
      "parentNodeId": "id_do_no_pai",
      "skill": {
        "id": "classe_t2_skill_1",
        "name": "Lamina da Cinza",
        "description": "Corte flamejante que causa dano fisico e aplica Queimadura.",
        "kind": "Active",
        "target": "SingleEnemy",
        "element": "Fire",
        "mpCost": 18,
        "atbCost": 1000,
        "effects": [
          { "op": "Damage", "scalingStat": "Str", "multiplier": 1.65, "damageType": "Physical", "element": "Fire" },
          { "op": "ApplyStatus", "status": "Burn", "chance": 0.50, "durationTurns": 3, "potency": 0.14 }
        ],
        "tags": ["fogo", "melee"]
      }
    }
  ]
}
```
