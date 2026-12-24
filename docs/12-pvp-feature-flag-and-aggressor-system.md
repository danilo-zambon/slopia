# PvP com Marcação de Agressor (Atrás de Feature Flag)

## 1. Feature Flag Declarativa (`data/balance/pvp_rules.json` & `SLOPIA_ENABLE_PVP`)
- O sistema de PvP é governado por `PvpRulesDefinition.Enabled` (com suporte a override em runtime via `AuthoritativeWorldLoop.PvpFeatureFlagOverride` / variável `SLOPIA_ENABLE_PVP` e *hot-reload* via `.pak`).
- Quando desabilitado (`Enabled = false`), todas as ações hostis entre jogadores (auto-attack, skills diretas/em área, runas, armadilhas e pulsos de domínio) são anuladas no servidor sem afetar o PvE nem as Ressonâncias Cooperativas.

## 2. Marcação de Agressor, Legítima Defesa & PZ Lock
- **Agressor (`PvpAggressorMark.Aggressor` — `[!]`):** atacar um jogador não-marcado aplica marca de agressor (`aggressorMarkDurationMs`), ativa *Combat Lock*, bloqueia logout seguro e impede a entrada a pé em *Protection Zones* (*PZ Lock*).
- **Legítima Defesa (*Self-Defense*):** a vítima registra direito de defesa contra o agressor e pode revidar (ou abater um agressor marcado) sem receber marca de agressor, mantendo acesso livre ao Templo PZ.
- **Assassino Recorrente (`PvpAggressorMark.SerialAggressor` — `[!!]`):** ao atingir `serialAggressorKillThreshold` abates injustificados, o jogador escala para `SerialAggressor`; caso morra sob essa marca, sofre perda integral (`100%`) de ouro, mochila e equipamentos, ignorando o Amuleto de Proteção.
