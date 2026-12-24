# 08 — Operação Live, Hot-Reload `.pak`, Áudio Espacial & Catálogo das 18 Obras

## 1. Cobertura Equilibrada das 18 Obras Canônicas (50 Skills Curadas / 8 Fontes de Poder)
- **Separação Estrita de Propriedade Intelectual:** Os dossiês de inspiração das **18 obras** (Top 5 prioritárias em `top5_priority_dossiers.json` + 13 obras complementares em `remaining13_dossiers.json`, cobrindo habilidades de personagens principais e secundários) residem exclusivamente em `tools/ApprovalStudio/private-references/` (ignorado no `.gitignore`).
- **Dados Públicos 100% Originais:** O jogo consome apenas chaves semânticas em `data/i18n/pt-BR.json` e 50 habilidades espaciais declarativas (`data/skills/starter_skills.json`, `tactical_dsl_skills.json`, `priority_top5_pack.json` e `canonical_13_expansion_pack.json`) distribuídas nas **8 Fontes de Poder** e nas **7 faixas assimétricas de Grau** (`Grade4` → `Anomaly`).
- **Validação em 4 Portões (`ApprovalPipeline`):**
  1. `ContentSchemaValidator` (`0` erros referenciais/estruturais);
  2. `IpLeakScanner` (`0` vazamentos de nomes de obras, personagens, técnicas ou magias do Tibia);
  3. `PowerIndexCalculator` (`50/50` skills dentro das faixas assimétricas de Grau em `grade_bands.json`, sem nivelamento artificial);
  4. `HeadlessCombatSimulator` (`50/50` skills simuladas por 300 ticks a 20 Hz sem stun-lock nem falhas geométricas).

## 2. Publicação Live de Conteúdo Sem Novo Deploy (`SLPK1` + `LiveBundleReloadWatcher`)
1. No ambiente privado de curadoria, gere o bundle assinado com SHA-256 + Brotli:
   ```powershell
   dotnet run --project tools\ApprovalStudio\ApprovalStudio.csproj -c Release -- pack data data\bundles\world_v1.pak
   ```
2. `LiveBundleReloadWatcher` (`src/Slopia.Server/LiveBundleReloadWatcher.cs`) monitora `data/bundles/*.pak` fora da thread de simulação:
   - Descomprime e verifica a assinatura mágica `SLPK1` + hash `SHA-256` em tempo constante + `ContentSchemaValidator`;
   - Bundles corrompidos ou inválidos são descartados sem tocar no estado ativo (`RejectedBundleCount`);
   - Bundles íntegros são preparados em `HotReloadContentStore.StageBundleBytes(...)`.
3. Na fronteira exata do próximo tick de `50 ms` (`20 Hz`), `AuthoritativeWorldLoop` promove o novo `ImmutableWorldContent` em `O(1)` e transmite `ContentVersionChangedPacket` sem derrubar conexões TCP, posições, inventários ou combates em curso.

## 3. Áudio Espacial 100% Procedural (`ProceduralSfxSynthesizer`)
- Assim como os VFX de habilidades (`ProceduralSkillVfxSynthesizer`), todos os efeitos sonoros táticos (`FootstepStone`, `MeleeHit`, `ParryClang`, `AstralBeam`, `FlameWave`, `DomainHum`, `LevelUpFanfare`, `BossTelegraphAlarm`) são sintetizados matematicamente em PCM 16-bit 44.1 kHz (`src/Slopia.Client/Audio/ProceduralSfxSynthesizer.cs`), com atenuação quadrática por distância Chebyshev em `sqm`, panorama estéreo (`-0.85..+0.85`) e silenciamento entre andares `Z` distintos.

## 4. Benchmark de Carga CCU a 20 Hz e Determinismo Bit-a-Bit
- Validado em `Phase6FullCanonAndCcuLoadTests`: **250 atores simultâneos** (150 jogadores + 100 monstros em múltiplos andares e células de AOI) caminhando, travando alvo e conjurando skills espaciais por 100 ticks executam muito abaixo do orçamento de `50 ms/tick` (`p99 < 35 ms`), produzindo o mesmo hash `SHA-256` de estado final bit-a-bit sob a mesma semente `DeterministicRng`.
