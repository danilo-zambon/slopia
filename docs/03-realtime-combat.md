# Combate Tempo Real no Grid (`20 Hz` Estilo Tibia)

## Fluxo Autoritativo
1. **Protection Zone (PZ):** Áreas de `TownStone` (Templo Inicial) bloqueiam habilidades ofensivas, auto-attacks e entrada de aggro de monstros, oferecendo regeneração acelerada.
2. **Movimento & Escadas Multi-Andar:** Passos discretos em 8 direções (`MoveStepIntentPacket`), com ocupação física de *tile* (*body-block*), diagonal custando `2×` o tempo ortogonal e transição automática entre andares `Z` ao pisar em `StairsDown` / `StairsUp`.
3. **Target Lock & Auto-Attack:** `SetTargetIntentPacket` trava o alvo no servidor; a cada `AutoAttackIntervalTicks`, se o alvo estiver vivo, no mesmo andar `Z`, fora de PZ, dentro do alcance em `sqm` e com *Line of Sight* (Bresenham), o servidor calcula o dano e emite `CombatHitEventPacket`.
4. **Skills Espaciais & Exaustão:** `UseSkillIntentPacket` valida recursos, sacrifício de HP, `ExhaustGroup` e `CooldownMs`, projeta `TileMaskGeometry` ou `LinearProjectile`, aplica efeitos e transmite `TileEffectVfxPacket` / `ProjectileSpawnPacket` com `SkillVisualSpec` 100% procedural.
5. **IA de Monstros & Respawn:** Monstros escaneiam a `SpatialAoiGrid` a `20 Hz`, perseguem ou fazem *kiting* conforme `PreferredRangeSqm`, conjuram skills do seu template JSON, concedem XP ao morrer e renascem após `RespawnTicks`.
