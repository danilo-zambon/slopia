# 26 — Simulador em Massa, Normalização PvP, Segurança/Anti-Bot, Telemetria, Kill-Switch & Backup/Restauração

> **Última atualização:** 2026-12-25

## 1. Simulador em Massa (`Slopia.Simulation.MassBalanceSimulator`)
- Varre todo o `ImmutableWorldContent` em lote nas 5 dimensões: **Skill**, **Combo** (árvores reais de 6 caminhos + `SimulateBridgeCombos`), **Árvore** (variantes aprovadas de 75 nós), **Item** (exclusividade, raridade/sorteio e `SpecialGrade` de Boss) e **Grau** (progressão monotônica das faixas e tetos de CC).
- **Zero nivelamento:** retorna exclusivamente `Outliers` (o que foge das faixas definidas em dados ou quebra o jogo).

## 2. Regras Separadas de PvP com Normalização Ajustável (`data/balance/pvp_rules.json`)
- Parâmetros declarativos (`pvpNormalizationEnabled`, `pvpDamageMultiplier`, `pvpHealMultiplier`, `pvpShieldMultiplier`, `pvpCritDamageCapMultiplier`, `pvpGradeGapCompressionRatio`, `pvpItemSynergyMultiplier`) validados pelo `ContentSchemaValidator`.
- Aplicados no `AuthoritativeWorldLoop` **exclusivamente** em combate Jogador × Jogador, preservando **100% do PvE intacto**.

## 3. Segurança, Anti-Bot, Anti-Duplicação, Fuzzing e Carga (`ServerSecurityTelemetryAndKillSwitch.cs`)
- **`ServerSecurityAndAntiBotGuard`:** rate-limiting em janela deslizante de 1s, bloqueio por excesso de pacotes inválidos e detecção estatística de cadência robótica (desvio-padrão `< 1.5 ms` em rajadas rápidas) sem falsos positivos em jogadores humanos.
- **`ItemOwnershipLedger`:** unicidade global de `InstanceId` em memória somada às transações ACID e chaves primárias do SQLite, bloqueando duplicações em loot, morte, troca e depósito.
- **Fuzzing & Carga:** validado sob `200 CCU + 100 monstros + 60 intenções aleatórias/malformadas por tick`, com `0` exceções, `0` duplicatas e `p99` abaixo do orçamento do tick de `50 ms`.

## 4. Telemetria de Uso/Abandono & Kill-Switch de Skill sem Deploy
- **`RuntimeTelemetryCollector`:** registra uso por skill/item e taxas de abandono (desconexão pós-morte, missões, exames e raids) com exportação de `TelemetrySnapshot`.
- **`LiveSkillKillSwitch` + `data/balance/disabled_skills.json`:** desliga ou religa qualquer `SkillId` em tempo real sem deploy nem reinício do servidor, notificando o jogador via `i18n` (`system.skill_disabled_live`).

## 5. Backup Online e Restauração Testada (`SqliteBackupAndRestoreService.cs`)
- Backup online consistente em modo WAL via `SqliteConnection.BackupDatabase`, manifesto `.sha256` e validação `PRAGMA integrity_check`.
- Restauração atômica que valida checksum + integridade antes de substituir o banco ativo, testada de ponta a ponta em `HardeningSecurityTelemetryAndBackupTests`.
