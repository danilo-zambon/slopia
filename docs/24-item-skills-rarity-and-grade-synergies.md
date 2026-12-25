# 24 — Skills Exclusivas de Item, Sorteio por Raridade e Sinergias por Grau

> **Última atualização:** 2026-12-24

## 1. Tabela de Raridade e Sorteio Determinístico em Instâncias (`data/balance/item_skill_rules.json`)
A quantidade de skills exclusivas de item de cada instância de equipamento é sorteada deterministicamente no servidor (`DeterministicRng` via `EconomyPvpAndWorldRules.RollItemInstanceSkills`):

| Raridade (`ItemRarity`) | Quantidade Sorteada | Nível de Poder | Regra no Pool do Template |
| --- | --- | --- | --- |
| **Comum** (`Common`) | `0` | Nenhum | `itemSkillPoolIds` vazio |
| **Incomum** (`Uncommon`) | `0` | Nenhum | `itemSkillPoolIds` vazio |
| **Raro** (`Rare`) | `0` a `1` | Moderado | `>= 1` skill exclusiva no pool |
| **Épico** (`Epic`) | `1` a `2` | Alto | `>= 2` skills exclusivas no pool |
| **Lendário** (`Legendary`) | `1` a `3` | Muito Alto | `>= 3` skills exclusivas no pool |

- **Sem limite de skills de item ativas simultâneas:** todas as skills sorteadas nos itens atualmente equipados ficam disponíveis simultaneamente (`unlimitedSimultaneousActiveItemSkills: true`).
- **Apenas com o item equipado:** o servidor autoritativo (`AuthoritativeWorldLoop.HandleUseSkillIntent`) valida que toda skill `SkillScope.Item` pertença a um item efetivamente equipado; ao desequipar/perder o item, a skill é revogada imediatamente.

## 2. Exclusividade Absoluta Árvore ↔ Item (Validação + Banco SQLite)
- `SpatialSkillDefinition.Scope` distingue estritamente `SkillScope.Tree` e `SkillScope.Item`.
- **Validador (`ContentSchemaValidator`):** rejeita (`item_tree_exclusivity`) qualquer skill de item em `ConstellationNodes`, `TreeVariants` ou pontes, e rejeita qualquer skill de árvore em `ItemTemplateDefinition.ItemSkillPoolIds` ou `GrantedSkillId`.
- **Banco de Dados (`RelationalAccountStore` v4 & `StudioStateStore`):** tabelas `skill_scope_registry`, `character_item_skills` e `item_skill_links` com `CHECK` e triggers `BEFORE INSERT/UPDATE` garantindo no motor SQLite que uma skill de árvore jamais seja vinculada a um item e vice-versa.

## 3. Grau de Item (`Grade4` a `SpecialGrade`) e Relíquias de Boss
- Todos os itens possuem `PowerGrade` de `Grade4` até `SpecialGrade` para sinergias declarativas em `data/balance/item_skill_rules.json` (bônus de ataque, defesa, potência de skill e redução de recarga).
- Itens de **`SpecialGrade`** exigem `bossExclusive: true`, raridade **Épico** ou **Lendário**, e vínculo obrigatório com loot de Boss (`data/monsters/bosses.json`) ou Raid (`data/world/raids.json`).

## 4. Catálogo das 18 Obras & Software Privado de Aprovação
- **`data/skills/item_exclusive_skills.json`** + **`data/items/artifact_equipment_items.json`**: **39 skills exclusivas de item** (37 de equipamentos + 2 de runas) e **20 novos equipamentos** (5 Lendários sendo 4 `SpecialGrade` de Boss, 7 Épicos e 8 Raros), cobrindo todas as **18 obras** com prioridade nas Top 5 (`JJK`, `HxH`, `Bleach`, `Black Clover`, `JJK Modulo`), `0` vazamentos de IP e referências privadas restritas a `tools/ApprovalStudio/private-references/item_skills_references.json`.
- **`ApprovalStudio.Web`:** exibe **Raridade do Item**, **Grau do Item**, badge de **Boss**, filtro por raridade de item, revisão **1-a-1 obrigatória** (`ApprovalCategory.ItemSkill`) e bloqueio de publicação caso qualquer skill de item esteja pendente ou rejeitada.
