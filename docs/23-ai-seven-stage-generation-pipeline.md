# 23 — Pipeline Offline de IA em 7 Etapas, Piloto JJK, Lote de 18 Obras e Prompt Reutilizável

## 1. Isolamento e Arquitetura de Modelos (`tools/ApprovalStudio` + `ApprovalStudio.Web`)
- **Zero IA em runtime no servidor:** `Slopia.Server` e `Slopia.Client` jamais acessam LLMs nem executam código gerado por IA.
- **Cliente LLM Plugável (`ConfigurableStudioLlmClient`):** suporta `Ollama` local ou modelos de fronteira compatíveis (`Gemini 2.5 Pro/Flash`, OpenAI-compatible) com estimativa de custo por individualidade (~US$ 0,20–0,30 no modo híbrido `Pro + Flash`), configurado apenas por variáveis privadas do estúdio.
- **Prompt reutilizável na raiz do projeto:** [PROMPT-GERAR-SKILLS.txt](../PROMPT-GERAR-SKILLS.txt) permite gerar novas individualidades, variantes de 75 nós, pontes e skills seguindo integralmente as 7 etapas.

## 2. As 7 Etapas Obrigatórias (`SevenStageGenerationPipeline`)
1. **Ficha do Personagem (`CharacterDossierSheet`):** poderes, regras/custos, limites, evolução (começo/meio/fim), identidade visual, `expectedMechanicTags`, fontes e incertezas marcadas (`tools/ApprovalStudio/private-references/all_18_character_dossiers.json`, nunca publicado).
2. **Geração (`IndividualityDraftBundle`):** individualidade + 3 variantes de 75 nós (`15A/12M/40P/6K/2S`) + 6–10 pontes por marcadores + skills + VFX procedural único + `i18n`.
3. **Validação Técnica (`EvaluateStage3Technical`):** schema completo, `missing_mechanic`, `PowerIndexCalculator`, `IpLeakScanner`, `duplicate_visual`, `duplicate_mechanic` e detector global de ciclos em pontes.
4. **Revisão de Diversão — Critério Principal (`EvaluateStage4Fun`):** valida os 5 critérios (muda como jogar, cria decisão/timing/posicionamento, feedback visual distinto, combina com marcadores/pontes e bloqueia excesso de nós puramente `+%`).
5. **Revisão de Fidelidade (`EvaluateStage5Fidelity`):** confronta o rascunho com a Ficha da Etapa 1 e bloqueia incertezas críticas não resolvidas.
6. **Simulação de Combate e Combos (`EvaluateStage6Simulation`):** simula todas as novas skills em 20 Hz (`HeadlessCombatSimulator`), monta 6 árvores reais de 6 caminhos (`SixPathTreeEngine`) e testa todos os combos de pontes.
7. **Fila Privada & Reescrita Limitada (`ai_individuality_queue`):** reprovadas voltam para reescrita até `MaxRewriteAttempts` (padrão `3`); aprovadas entram como **`PendingReview`** no `ApprovalStudio.Web` (`/api/ai-queue`) — **o jogador nunca recebe conteúdo não aprovado**.

## 3. Piloto & Lote de 1 por Obra
- **Piloto (Jujutsu Kaisen — Prioridade #1):** Individualidade `ind_proporcao_corte` (*Corte da Proporção*) com 3 variantes distintas (`proporcao_cirurgica`, `proporcao_colapso`, `proporcao_sobrecarga`, 225 nós + 24 pontes) e **6 novas skills jogáveis** (`data/skills/pilot_jjk_ratio_skills.json`), validadas ponta a ponta nas 7 etapas, aprovadas na fila e executadas em combate 20 Hz no `AuthoritativeWorldLoop`.
- **Lote de 1 por obra (18 obras):** todas as 18 fichas privadas em `all_18_character_dossiers.json` e suas 18 individualidades (54 variantes) validadas nas 7 etapas e enfileiradas como `PendingReview`, totalizando **19 individualidades (57 variantes = 4.275 nós base + 456 pontes)** e **111 skills aprovadas** em `data/bundles/world_v1.pak`.
