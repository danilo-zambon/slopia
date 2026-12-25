# 04 — Software Privado de Aprovação, IA Offline & Guardrails

> **Última atualização:** 2026-12-23

## 1. Isolamento Total entre IA e Servidor de Jogo
- **`Slopia.Server` NÃO possui cliente de IA.**
- Toda geração assistida por LLM local (`Ollama` / `llama.cpp`) ocorre exclusivamente em `tools/ApprovalStudio` e `tools/ApprovalStudio.Web` (offline/privado).
- A IA **jamais produz código executável**; ela emite exclusivamente documentos JSON validados contra os schemas de `Slopia.Content`.
- O **`ApprovalStudio.Web`** adiciona login privado (PBKDF2 + cookie `HttpOnly` + CSRF), renderizador VFX idêntico ao cliente (`Slopia.Simulation.Vfx.ProceduralSkillVfxSynthesizer`), aprovação 1-a-1 vs lote para passivas, reformulação versionada com diff antes/depois, editor manual/VFX, arena 20 Hz (`AuthoritativeWorldLoop`) e publicação/reversão atômica `.pak` com gate de integridade por árvore.

## 2. Proteção de Propriedade Intelectual e Glossário (`i18n`)
- As referências às **18 obras** (personagens, técnicas originais e notas de fidelidade) residem unicamente em `tools/ApprovalStudio/private-references/` (ignorado pelo `.gitignore`).
- Todo texto visível no jogo reside em `data/i18n/<locale>.json` usando termos originais do glossário do universo (`{{term.*}}`).
- O **`IpLeakScanner`** bloqueia qualquer pacote candidato que contenha nomes de obras, personagens, técnicas registradas das 18 fontes ou palavras mágicas do Tibia (`exori`, `exevo`, `utamo`, `adori`, etc.).

## 3. Pipeline Offline de 7 Etapas e Portões de Publicação (`.pak`)
1. **Ficha do Personagem (`CharacterDossierSheet`):** poderes, regras, limites, evolução, visual, fontes e incertezas marcadas (estritamente privada em `tools/ApprovalStudio/private-references/`).
2. **Geração (`IndividualityDraftBundle`):** individualidade, 3 variantes × 75 nós, 6–10 pontes por marcadores, skills e VFX procedural.
3. **Validação Técnica:** `ContentSchemaValidator`, `missing_mechanic`, `PowerIndexCalculator`, `IpLeakScanner`, `duplicate_visual`, `duplicate_mechanic` e detector de ciclos em pontes.
4. **Revisão de Diversão (Critério Principal):** mudança real de jogabilidade, decisão/timing/posicionamento, visual satisfatório, sinergia por marcadores/pontes e rejeição de excesso de nós puramente `+%`.
5. **Revisão de Fidelidade:** aderência à Ficha da Etapa 1 e bloqueio de incertezas críticas não resolvidas.
6. **Simulação de Combate e Combos:** `HeadlessCombatSimulator` 20 Hz + montagem real de árvores de 6 caminhos (`SixPathTreeEngine`) + `SimulateBridgeCombos`.
7. **Fila Privada (`ai_individuality_queue` / `PendingReview`) & Reescrita Limitada (`MaxRewriteAttempts = 3`):** o jogador nunca recebe skill ou variante não aprovada; prompt reutilizável mantido em `PROMPT-GERAR-SKILLS.txt` na raiz do repositório.
