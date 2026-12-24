# Curadoria Offline com IA Local (`ApprovalStudio` + `Ollama`)

## Isolamento Total
- **`Slopia.Server` e `Slopia.Client` possuem zero dependência de IA.**
- `OllamaHttpJsonClient` e `TwoPassStudioCurator` existem unicamente em `tools/ApprovalStudio` e comunicam-se com `http://127.0.0.1:11434/v1/chat/completions` solicitando `response_format: { "type": "json_object" }`.
- Os dossiês das 18 obras ficam exclusivamente em `tools/ApprovalStudio/private-references/` (protegido pelo `.gitignore`).

## Ciclo de 2 Passos + 4 Portões Determinísticos
1. **Passo 1 (Gerador):** Recebe o dossiê privado (personagem principal ou secundário, regras da obra, condições e grau alvo) e gera um `StudioSkillDraftEnvelope` puramente em dados JSON + chaves `i18n`.
2. **Passo 2 (Crítico & Reparo):** O Studio submete o rascunho aos **4 portões determinísticos** (`ContentSchemaValidator`, `IpLeakScanner`, `PowerIndexCalculator` e `HeadlessCombatSimulator`). Qualquer violação (ex.: nome proibido da obra, `PowerIndex` fora da faixa do grau ou *stun-lock* > 85%) é devolvida ao modelo em temperatura baixa (`0.25`) até obter 100% de aprovação ou descartar o rascunho.
