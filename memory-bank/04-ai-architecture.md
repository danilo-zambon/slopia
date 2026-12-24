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

## 3. Portão de 4 Etapas para Publicação de Content Bundle (`.pak`)
1. **`ContentSchemaValidator`:** Estrutura JSON, tipos, limites físicos, integridade referencial de IDs e cobertura 100% de chaves `i18n`.
2. **`IpLeakScanner`:** Zero termos externos protegidos nos dados ou textos localizados.
3. **`PowerIndexCalculator`:** Índice de Poder dentro da faixa do Grau declarado em `grade_bands.json` (sem achatar a skill).
4. **Simulador Tempo Real (Fase 2+):** Execução determinística a 20 Hz garantindo zero exceções e ausência de *infinite stun-lock*.
