# Pipeline de Aprovação e Publicação Sem Novo Deploy

## Comandos do `ApprovalStudio`
1. **Auditar dados e calcular Índice de Poder:**
   `dotnet run --project tools/ApprovalStudio -- validate data`
2. **Compilar pacote assinado por hash SHA-256 (`.pak`):**
   `dotnet run --project tools/ApprovalStudio -- pack data artifacts/bundle_v0001.pak`

## Portões Obrigatórios
- **`ContentSchemaValidator`:** Integridade estrutural, referências cruzadas de IDs, âncoras de `TileMask` e cobertura 100% de chaves no glossário `i18n`.
- **`IpLeakScanner`:** Rejeita qualquer referência a nomes de obras, personagens, técnicas das 18 fontes ou feitiços do Tibia.
- **`PowerIndexCalculator`:** Mantém a diferença intencional de poder entre skills/personagens (sem nivelar), exigindo que skills de graus superiores cumpram a faixa de `PowerIndex` e o número mínimo de restrições/custos/Votos Vinculativos configurados em `grade_bands.json`.
- **Hot-Swap no Servidor:** `HotReloadContentStore.StageBundleBytes` prepara o snapshot imutável em background e `TryCommitStagedAtTickBoundary` ativa o novo conteúdo entre dois ticks emitindo `ContentVersionChangedPacket`.
