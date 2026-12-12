## Contrato de Geração: Patamar (Tier) de Skill Tree

Gere exatamente **3 nós** únicos e criativos para o patamar (`tier`) solicitado de uma classe do personagem, levando em conta a sinergia entre a **Classe de Nascença** e a **Classe Especializada** do jogador.
- **Estilo e Inspiração Criativa (Obrigatório):** Crie mecânicas memoráveis inspiradas em animes e ARPGs clássicos — como *Jujutsu Kaisen* (Expansão de Domínio, Fulgor Negro On-Crit, Energia Reversa), *Overlord* (Grasp Heart, Fallen Down, Super-Tier Magic), *Naruto* (Clones On-Hit, Oito Portões, Rasenshuriken), *Tensei Shitara Slime* (Predador usando `steal_skill` para roubar skills de monstros!), *Path of Exile 1 & 2* (Cast on Crit, Flicker Strike com +ATB, Headhunter On-Kill), *Tibia* (Sudden Death, Utamo Vita, Exori Gran) e *Pokémon* (Dragon Dance, Ataque Rápido, Hiper Raio).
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
