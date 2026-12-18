using Slopia.Core.Economy;
using Slopia.Core.Models;
using Slopia.Core.Protocol;
using Slopia.Server.AI;
using Slopia.Server.Persistence;

namespace Slopia.Server.World;

public sealed partial class WorldSimulation
{
    private readonly Dictionary<string, WorldNpc> _npcs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EconomyStockRecord> _economyLedger = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _playerPendingGuardAssists = new(StringComparer.Ordinal); // playerId -> remaining battles with guard assist

    private void InitializeNpcsAndEconomyLocked()
    {
        var townNpcs = WorldNpcCatalog.CreateTownNpcs(Map.TownSpawn, Map.CentralCitySpawn, Map.EasternCitySpawn);
        var npcRng = new Random(Map.Seed ^ 0x4E5043);
        foreach (var npc in townNpcs)
        {
            // Para NPCs selvagens fora das cidades, garante que nasçam em tile caminhável próximo!
            if (npc.IsWildernessNpc && !Map.IsWalkable(npc.X, npc.Y, npc.Z))
            {
                var safe = Map.FindRandomWalkableNear(npc.X, npc.Y, npc.Z, 8, npcRng);
                if (safe.HasValue)
                {
                    npc.X = safe.Value.X;
                    npc.Y = safe.Value.Y;
                    npc.HomeX = safe.Value.X;
                    npc.HomeY = safe.Value.Y;
                }
            }

            npc.NextWanderTick = 60 + npcRng.Next(30, 90);
            _npcs[npc.Id] = npc;
        }

        var existingStocks = _database.LoadEconomyStocks();
        foreach (var st in existingStocks)
        {
            _economyLedger[EconomyKey(st.NpcId, st.ItemTemplateId)] = st;
        }

        // Garante estoque inicial determinístico para todos os itens de catálogo
        foreach (var npc in _npcs.Values)
        {
            foreach (var item in npc.ShopCatalog)
            {
                var key = EconomyKey(npc.Id, item.TemplateId);
                if (!_economyLedger.ContainsKey(key))
                {
                    var rec = new EconomyStockRecord
                    {
                        NpcId = npc.Id,
                        ItemTemplateId = item.TemplateId,
                        Stock = item.DefaultTargetStock,
                        TargetStock = item.DefaultTargetStock
                    };
                    _economyLedger[key] = rec;
                    _database.UpsertEconomyStock(rec);
                }
            }
        }
    }

    private static string EconomyKey(string npcId, string templateId) => $"{npcId}:{templateId}";

    /// <summary>
    /// Movimentação natural de NPCs (dentro das cidades e pelos arredores/estradas fora delas):
    /// NPCs passeiam organicamente dentro do seu WanderRadius sem bloquear portas, escadas ou combates!
    /// </summary>
    private void StepNpcWanderingLocked()
    {
        (int Dx, int Dy)[] dirs = [(1, 0), (-1, 0), (0, 1), (0, -1)];

        foreach (var npc in _npcs.Values)
        {
            if (npc.InBattleId is not null || npc.WanderRadius <= 0 || CurrentTick < npc.NextWanderTick)
                continue;

            npc.NextWanderTick = CurrentTick + _rng.Next(35, 95); // 1.75s .. 4.75s entre passos!

            // Pequena chance de apenas fazer uma pausa natural observando o movimento
            if (_rng.NextDouble() < 0.25)
                continue;

            var startIdx = _rng.Next(dirs.Length);
            for (var i = 0; i < dirs.Length; i++)
            {
                var (dx, dy) = dirs[(startIdx + i) % dirs.Length];
                var nx = npc.X + dx;
                var ny = npc.Y + dy;

                if (Math.Abs(nx - npc.HomeX) + Math.Abs(ny - npc.HomeY) > npc.WanderRadius)
                    continue;

                var tile = Map.GetTile(nx, ny, npc.Z);
                if (!TileGlyphs.IsWalkable(tile) || tile is TileType.StairsUp or TileType.StairsDown or TileType.Door or TileType.TrapTile)
                    continue;

                // NPCs da cidade permanecem em zona segura da cidade
                if (!npc.IsWildernessNpc && Map.GetBiome(nx, ny, npc.Z) != BiomeType.Town)
                    continue;

                // Evita pisar sobre outro NPC, jogador ou monstro
                var occupied =
                    _npcs.Values.Any(o => o.Id != npc.Id && o.Z == npc.Z && o.X == nx && o.Y == ny) ||
                    _players.Values.Any(p => p.InstanceId is null && p.Record.Z == npc.Z && p.Record.X == nx && p.Record.Y == ny) ||
                    _monsters.Values.Any(m => m.InstanceId is null && m.Hp > 0 && m.Z == npc.Z && WorldMonsterFootprint.ContainsTile(m.X, m.Y, m.TileFootprint, nx, ny));

                if (occupied)
                    continue;

                npc.X = nx;
                npc.Y = ny;
                break;
            }
        }
    }

    private void OpenNpcDialogLocked(ConnectedPlayer player, WorldNpc npc, List<OutboundMessage> outbox, string? customReply = null, string lastAction = "none", bool generatedByLlm = false)
    {
        npc.NextWanderTick = CurrentTick + 140; // Pausa o passeio enquanto conversa com o jogador!
        var memory = _database.LoadOrCreateNpcMemory(npc.Id, player.Record.Id);
        var dialog = BuildNpcDialogStateLocked(player, npc, memory, customReply, lastAction, generatedByLlm);
        outbox.Add(new OutboundMessage(player.Record.Id, new NpcDialogMessage(dialog)));
    }

    private void HandleNpcChatLocked(ConnectedPlayer player, NpcChatIntent intent, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você não pode conversar com NPCs durante um combate.")));
            return;
        }

        if (!_npcs.TryGetValue(intent.NpcId, out var npc))
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("NPC não encontrado.")));
            return;
        }

        var dist = new GridPos(player.Record.X, player.Record.Y).ManhattanDistance(new GridPos(npc.X, npc.Y));
        if (dist > 4)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Aproxime-se de {npc.Name} para conversar.")));
            return;
        }

        var rawUtterance = intent.Message.Trim();
        if (string.IsNullOrEmpty(rawUtterance))
        {
            OpenNpcDialogLocked(player, npc, outbox);
            return;
        }

        // Exibe a fala do jogador em cima do personagem (estilo Tibia!)
        BroadcastSpeechBubbleLocked(player.Record.Id, player.Record.Name, rawUtterance, player.Record.X, player.Record.Y, player.Record.Z, ChatChannel.Local, isNpc: false, outbox);

        var memory = _database.LoadOrCreateNpcMemory(npc.Id, player.Record.Id);
        var pricesSummary = BuildCalculatedPricesSummaryLocked(player, npc, memory);
        var worldContext = BuildWorldContextSummaryLocked(memory);

        // Regra inviolável: NUNCA bloquear o tick loop de 20 Hz! Enfileira job assíncrono High Priority!
        if (_aiDispatcher is not null)
        {
            var job = new NpcDialogueJob(
                player.Record.Id,
                npc.Id,
                npc.Name,
                npc.RoleLabel,
                npc.Personality,
                memory.Reputation,
                worldContext,
                pricesSummary,
                npc.AllowedActions,
                rawUtterance);

            if (_aiDispatcher.TryEnqueue(job, $"npc:{npc.Id}:{player.Record.Id}"))
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("npc", $"[{npc.Name}] ouvindo você...")));
            }
            return;
        }

        // Fallback síncrono puramente determinístico caso o servidor esteja rodando sem dispatcher (ex: testes sem IA)
        var fallbackAction = DetermineFallbackNpcAction(npc, memory, rawUtterance);
        var fallbackReply = BuildDeterministicNpcReply(npc, memory, fallbackAction);
        ApplyNpcDialogueOutcomeLocked(player, npc, fallbackReply, fallbackAction, reputationDelta: 1, memorySummary: "Conversou com o NPC.", generatedByLlm: false, outbox);
    }

    private void ApplyNpcDialogueOutcomeLocked(
        ConnectedPlayer player,
        WorldNpc npc,
        string reply,
        string action,
        int reputationDelta,
        string memorySummary,
        bool generatedByLlm,
        List<OutboundMessage> outbox)
    {
        var memory = _database.LoadOrCreateNpcMemory(npc.Id, player.Record.Id);

        // Guardrail duplo no servidor: valida whitelist + clamp de reputação (-5..+5 por interação)
        var safeAction = npc.AllowedActions.Contains(action, StringComparer.OrdinalIgnoreCase)
            ? action.ToLowerInvariant()
            : "none";
        var safeDelta = Math.Clamp(reputationDelta, -5, 5);

        memory.Reputation = Math.Clamp(memory.Reputation + safeDelta, -100, 100);
        if (!string.IsNullOrWhiteSpace(memorySummary))
        {
            memory.MemorySummary = memorySummary.Length > 180 ? memorySummary[..180] : memorySummary;
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var actionNote = string.Empty;

        switch (safeAction)
        {
            case "small_discount":
                if (!EconomyEngine.IsServiceRefused(memory.Reputation))
                {
                    memory.HaggleDiscountUntilUtc = nowUtc.AddMinutes(5);
                    actionNote = " [Desconto de pechincha -10% ativo por 5 min!]";
                }
                break;

            case "offer_quest":
                if (memory.ActiveQuest is null || memory.ActiveQuest.IsCompleted)
                {
                    memory.ActiveQuest = WorldNpcCatalog.CreateDynamicQuest(npc, ActiveEventType, player.Record.Level) with { IsAccepted = true };
                    actionNote = $" [Missão aceita: {memory.ActiveQuest.Title}]";
                }
                break;

            case "join_party_assist":
                if (memory.Reputation >= 0)
                {
                    _playerPendingGuardAssists[player.Record.Id] = 1;
                    actionNote = $" [{npc.Name} acompanhará você na sua próxima batalha!]";
                }
                break;

            case "refuse_service":
                if (memory.Reputation > EconomyEngine.RefuseServiceReputationThreshold)
                {
                    memory.Reputation = Math.Min(memory.Reputation, -20);
                }
                actionNote = " [Atendimento recusado!]";
                break;

            case "turn_hostile":
                if (memory.Reputation <= -40)
                {
                    StartHostileNpcBattleLocked(player, npc, outbox);
                    actionNote = $" [{npc.Name} chamou a guarda e entrou em combate!]";
                }
                break;
        }

        _database.SaveNpcMemory(memory);

        var tag = generatedByLlm ? "IA" : "NPC";
        outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("npc", $"[{tag} - {npc.Name}]: \"{reply}\"{actionNote}")));
        BroadcastSpeechBubbleLocked(npc.Id, npc.Name, reply, npc.X, npc.Y, npc.Z, ChatChannel.Local, isNpc: true, outbox);

        var dialog = BuildNpcDialogStateLocked(player, npc, memory, reply, safeAction, generatedByLlm);
        outbox.Add(new OutboundMessage(player.Record.Id, new NpcDialogMessage(dialog)));
    }

    private void StartHostileNpcBattleLocked(ConnectedPlayer player, WorldNpc npc, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null) return;

        var battleId = $"bat_{++_battleSeq}";
        var battle = new BattleState
        {
            BattleId = battleId,
            OriginX = npc.X,
            OriginY = npc.Y,
            IsPvp = false,
            PvpMode = PvpMode.None
        };

        battle.Combatants.Add(CreatePlayerCombatant(player, initialAtb: 250));
        player.InBattleId = battleId;

        var guardLvl = Math.Max(player.Record.Level + 1, 3);
        var stats = new PrimaryStats(12 + guardLvl, 12 + guardLvl, 6, 8, 10, 6);
        var derived = StatsCalculator.CalculateDerived(guardLvl, stats, weaponAtk: 8 + guardLvl, armorDef: 6 + guardLvl);
        battle.Combatants.Add(new CombatantState
        {
            Id = $"guard_{npc.Id}_{_battleSeq}",
            Name = $"Guarda de {npc.Name}",
            Glyph = 'G',
            IsPlayer = false,
            Side = CombatantSide.Enemies,
            Level = guardLvl,
            Stats = stats,
            Derived = derived,
            Hp = derived.MaxHp,
            MaxHp = derived.MaxHp,
            Mp = derived.MaxMp,
            MaxMp = derived.MaxMp,
            Atb = 350
        });

        battle.AddLog($"{npc.Name} ordenou que a Guarda de Slopia detivesse {player.Record.Name}!");
        _battles[battleId] = battle;
        outbox.Add(new OutboundMessage(player.Record.Id, new BattleStateMessage(battle.ToSnapshot())));
    }

    private void HandleShopTransactionLocked(ConnectedPlayer player, ShopTransactionIntent intent, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Não é possível negociar durante combate.")));
            return;
        }

        if (!_npcs.TryGetValue(intent.NpcId, out var npc))
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("NPC não encontrado.")));
            return;
        }

        var dist = new GridPos(player.Record.X, player.Record.Y).ManhattanDistance(new GridPos(npc.X, npc.Y));
        if (dist > 4)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Aproxime-se de {npc.Name} para negociar.")));
            return;
        }

        var memory = _database.LoadOrCreateNpcMemory(npc.Id, player.Record.Id);
        var action = intent.Action.Trim().ToLowerInvariant();
        var nowUtc = DateTimeOffset.UtcNow;

        if (action == "accept_quest")
        {
            if (memory.ActiveQuest is not null && memory.ActiveQuest.IsAccepted && !memory.ActiveQuest.IsCompleted)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Você já possui uma missão ativa com este NPC.")));
                return;
            }

            var quest = WorldNpcCatalog.CreateDynamicQuest(npc, ActiveEventType, player.Record.Level) with { IsAccepted = true };
            memory.ActiveQuest = quest;
            _database.SaveNpcMemory(memory);

            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("npc", $"Missão aceita com {npc.Name}: [{quest.Title}] ({quest.Description})")));
            OpenNpcDialogLocked(player, npc, outbox, $"Conto com você para '{quest.Title}', {player.Record.Name}!", "offer_quest");
            return;
        }

        if (action == "complete_quest")
        {
            if (memory.ActiveQuest is null || !memory.ActiveQuest.IsAccepted || memory.ActiveQuest.IsCompleted ||
                memory.ActiveQuest.Progress < memory.ActiveQuest.Goal)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Os objetivos da missão ainda não foram concluídos.")));
                return;
            }

            var q = memory.ActiveQuest;
            player.Record.Gold += q.RewardGold;
            var lvls = GrantXpLocked(player, q.RewardXp);
            memory.Reputation = Math.Clamp(memory.Reputation + q.RewardReputation, -100, 100);
            memory.ActiveQuest = q with { IsCompleted = true };
            if (ActiveEventType != WorldEventType.None)
            {
                memory.DefenderBonusUntilUtc = nowUtc.AddMinutes(15);
            }

            _database.SavePlayer(player.Record);
            _database.SaveNpcMemory(memory);

            var lvlMsg = lvls > 0 ? $" SUBIU PARA LV.{player.Record.Level}!" : "";
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("npc", $"Missão [{q.Title}] concluída! +{q.RewardGold}g, +{q.RewardXp} XP, +{q.RewardReputation} Reputação.{lvlMsg}")));
            outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
            OpenNpcDialogLocked(player, npc, outbox, $"Excelente trabalho, {player.Record.Name}! Aqui está sua recompensa.", "none");
            return;
        }

        if (action == "request_assist")
        {
            if (!npc.AllowedActions.Contains("join_party_assist"))
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"{npc.Name} não acompanha aventureiros em combate.")));
                return;
            }
            if (memory.Reputation < 0)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"{npc.Name} não confia em você o suficiente para auxiliá-lo.")));
                return;
            }

            _playerPendingGuardAssists[player.Record.Id] = 1;
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("npc", $"{npc.Name} jurou lutar ao seu lado na próxima batalha PvE!")));
            OpenNpcDialogLocked(player, npc, outbox, "Minha lâmina estará ao seu lado no próximo confronto, aventureiro!", "join_party_assist");
            return;
        }

        if (EconomyEngine.IsServiceRefused(memory.Reputation))
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"{npc.Name} recusa-se a negociar com você devido à sua reputação ({memory.Reputation}).")));
            return;
        }

        if (action == "buy")
        {
            var template = npc.ShopCatalog.FirstOrDefault(t => t.TemplateId.Equals(intent.ItemId, StringComparison.OrdinalIgnoreCase));
            if (template is null)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Item não vendido por este mercador.")));
                return;
            }

            var stock = _economyLedger[EconomyKey(npc.Id, template.TemplateId)];
            if (stock.Stock <= 0)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"{template.Name} está sem estoque no momento!")));
                return;
            }

            if (player.Record.Inventory.Count >= 40)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Sua mochila está cheia (máx 40 itens).")));
                return;
            }

            var hasDefender = memory.DefenderBonusUntilUtc.HasValue && memory.DefenderBonusUntilUtc.Value > nowUtc;
            var hasHaggle = memory.HaggleDiscountUntilUtc.HasValue && memory.HaggleDiscountUntilUtc.Value > nowUtc;
            var pricing = EconomyEngine.CalculatePrice(
                template.BasePrice,
                stock.Stock,
                stock.TargetStock,
                ActiveEventType,
                template.IsCombatSupplyOrWeapon,
                memory.Reputation,
                hasDefender,
                hasHaggle);

            if (player.Record.Gold < pricing.FinalBuyPrice)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"Ouro insuficiente! Precisa de {pricing.FinalBuyPrice}g (você tem {player.Record.Gold}g).")));
                return;
            }

            var purchased = template.Instantiate();
            EnsureItemSpriteAndAuditLocked(purchased, player.Record.Id);
            player.Record.Gold -= pricing.FinalBuyPrice;
            player.Record.Inventory.Add(purchased);
            stock.Stock = Math.Max(0, stock.Stock - 1);
            stock.TotalBought++;

            // Transação atômica SQLite: ouro + inventário + ledger econômico
            _database.ExecuteAtomicShopTransaction(player.Record, stock);

            memory.Reputation = Math.Clamp(memory.Reputation + 1, -100, 100);
            _database.SaveNpcMemory(memory);

            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("trade", $"Comprou [{purchased.Name}] de {npc.Name} por {pricing.FinalBuyPrice}g (Ouro restante: {player.Record.Gold}g).")));
            outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
            OpenNpcDialogLocked(player, npc, outbox, $"Obrigado pela compra de {purchased.Name}, {player.Record.Name}!", "open_shop");
            return;
        }

        if (action == "sell")
        {
            if (npc.ShopCatalog.Count == 0)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage($"{npc.Name} não compra equipamentos. Procure Aldo ou Bram.")));
                return;
            }

            var item = player.Record.Inventory.FirstOrDefault(i => i.Id.Equals(intent.ItemId, StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Item não encontrado na mochila para venda.")));
                return;
            }

            var basePrice = EconomyEngine.EstimateItemBasePrice(item);
            var hasDefender = memory.DefenderBonusUntilUtc.HasValue && memory.DefenderBonusUntilUtc.Value > nowUtc;
            var hasHaggle = memory.HaggleDiscountUntilUtc.HasValue && memory.HaggleDiscountUntilUtc.Value > nowUtc;
            var pricing = EconomyEngine.CalculatePrice(
                basePrice,
                currentStock: 10,
                targetStock: 10,
                ActiveEventType,
                isCombatSupplyOrWeapon: true,
                memory.Reputation,
                hasDefender,
                hasHaggle);

            player.Record.Inventory.Remove(item);
            player.Record.Gold += pricing.FinalSellPrice;

            // Se corresponder a um item de catálogo deste NPC, reabastece o estoque (oferta sobe!)
            var matchingTpl = npc.ShopCatalog.FirstOrDefault(t => t.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase));
            if (matchingTpl is not null && _economyLedger.TryGetValue(EconomyKey(npc.Id, matchingTpl.TemplateId), out var st))
            {
                st.Stock++;
                st.TotalSold++;
                _database.ExecuteAtomicShopTransaction(player.Record, st);
            }
            else
            {
                _database.SavePlayer(player.Record);
            }

            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("trade", $"Vendeu [{item.Name}] para {npc.Name} por +{pricing.FinalSellPrice}g (Total: {player.Record.Gold}g).")));
            outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
            OpenNpcDialogLocked(player, npc, outbox, $"Bom negócio! Pago {pricing.FinalSellPrice}g por {item.Name}.", "open_shop");
        }
    }

    private void HandleUseItemLocked(ConnectedPlayer player, string itemId, List<OutboundMessage> outbox)
    {
        if (player.InBattleId is not null)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Em combate, use consumiveis pelo cinto rapido da Arena BTA [F1-F4].")));
            return;
        }

        var item = player.Record.Inventory.FirstOrDefault(i => i.Id.Equals(itemId, StringComparison.OrdinalIgnoreCase));
        if (item is null || !item.IsConsumable)
        {
            outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Item consumível não encontrado na mochila.")));
            return;
        }

        player.Record.Inventory.Remove(item);
        var beforeHp = player.Record.Hp;
        var beforeMp = player.Record.Mp;
        if (item.RestoreHp > 0)
            player.Record.Hp = Math.Min(player.Derived.MaxHp, player.Record.Hp + item.RestoreHp);
        if (item.RestoreMp > 0)
            player.Record.Mp = Math.Min(player.Derived.MaxMp, player.Record.Mp + item.RestoreMp);

        _database.SavePlayer(player.Record);
        outbox.Add(new OutboundMessage(
            player.Record.Id,
            new LogMessage("system", $"Usou [{item.Name}]: +{player.Record.Hp - beforeHp} HP, +{player.Record.Mp - beforeMp} MP.")));
        outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
    }

    private void AdvancePlayerNpcQuestsLocked(ConnectedPlayer player, List<WorldMonster> defeatedMonsters, List<OutboundMessage> outbox)
    {
        if (defeatedMonsters.Count == 0) return;

        foreach (var npc in _npcs.Values)
        {
            var mem = _database.LoadOrCreateNpcMemory(npc.Id, player.Record.Id);
            if (mem.ActiveQuest is null || !mem.ActiveQuest.IsAccepted || mem.ActiveQuest.IsCompleted)
                continue;

            var q = mem.ActiveQuest;
            var increment = 0;
            foreach (var m in defeatedMonsters)
            {
                if (q.QuestId.StartsWith("q_inv_", StringComparison.Ordinal) && m.EventType == WorldEventType.TownInvasion)
                    increment++;
                else if (q.QuestId.StartsWith("q_met_", StringComparison.Ordinal) && m.EventType == WorldEventType.MeteorFall)
                    increment++;
                else if (q.QuestId.StartsWith("q_res_", StringComparison.Ordinal) && m.EventType == WorldEventType.NpcInDistress)
                    increment++;
                else if (!q.QuestId.StartsWith("q_inv_", StringComparison.Ordinal) &&
                         !q.QuestId.StartsWith("q_met_", StringComparison.Ordinal) &&
                         !q.QuestId.StartsWith("q_res_", StringComparison.Ordinal))
                    increment++;
            }

            if (increment > 0)
            {
                var nextProg = Math.Min(q.Goal, q.Progress + increment);
                mem.ActiveQuest = q with { Progress = nextProg };
                _database.SaveNpcMemory(mem);
                var doneNote = nextProg >= q.Goal ? " (PRONTA! Fale com " + npc.Name + " para receber recompensa!)" : "";
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("npc", $"[Missão] {q.Title}: {nextProg}/{q.Goal}{doneNote}")));
            }
        }
    }

    private NpcDialogStateDto BuildNpcDialogStateLocked(
        ConnectedPlayer player,
        WorldNpc npc,
        NpcMemoryRecord memory,
        string? customReply,
        string lastAction,
        bool generatedByLlm)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var hasDefender = memory.DefenderBonusUntilUtc.HasValue && memory.DefenderBonusUntilUtc.Value > nowUtc;
        var hasHaggle = memory.HaggleDiscountUntilUtc.HasValue && memory.HaggleDiscountUntilUtc.Value > nowUtc;
        var refused = EconomyEngine.IsServiceRefused(memory.Reputation);

        var offers = new List<ShopOfferDto>();
        string modifierSummary = "Preços padrão da Vila de Slopia";

        foreach (var tpl in npc.ShopCatalog)
        {
            var stock = _economyLedger[EconomyKey(npc.Id, tpl.TemplateId)];
            var breakdown = EconomyEngine.CalculatePrice(
                tpl.BasePrice,
                stock.Stock,
                stock.TargetStock,
                ActiveEventType,
                tpl.IsCombatSupplyOrWeapon,
                memory.Reputation,
                hasDefender,
                hasHaggle);

            modifierSummary = breakdown.Summary;
            offers.Add(new ShopOfferDto(
                tpl.TemplateId,
                tpl.Name,
                tpl.Description,
                tpl.Slot,
                tpl.Rarity,
                tpl.RequiredLevel,
                tpl.BasePrice,
                breakdown.FinalBuyPrice,
                stock.Stock,
                stock.TargetStock,
                tpl.IsConsumable,
                tpl.ProtectsEquipmentOnPvpDeath));
        }

        var quest = memory.ActiveQuest;
        if ((quest is null || quest.IsCompleted) && npc.AllowedActions.Contains("offer_quest"))
        {
            quest = WorldNpcCatalog.CreateDynamicQuest(npc, ActiveEventType, player.Record.Level);
        }

        var replyText = customReply ?? BuildDeterministicNpcReply(npc, memory, "none");

        return new NpcDialogStateDto(
            npc.Id,
            npc.Name,
            npc.RoleLabel,
            memory.Reputation,
            EconomyEngine.GetReputationLabelPtBr(memory.Reputation),
            replyText,
            lastAction,
            generatedByLlm,
            refused,
            hasHaggle,
            modifierSummary,
            new List<string>(npc.AllowedActions),
            offers,
            quest);
    }

    private string BuildCalculatedPricesSummaryLocked(ConnectedPlayer player, WorldNpc npc, NpcMemoryRecord memory)
    {
        if (npc.ShopCatalog.Count == 0)
            return "Este NPC não possui loja.";

        var nowUtc = DateTimeOffset.UtcNow;
        var hasDefender = memory.DefenderBonusUntilUtc.HasValue && memory.DefenderBonusUntilUtc.Value > nowUtc;
        var hasHaggle = memory.HaggleDiscountUntilUtc.HasValue && memory.HaggleDiscountUntilUtc.Value > nowUtc;

        var parts = new List<string>();
        foreach (var tpl in npc.ShopCatalog)
        {
            var stock = _economyLedger[EconomyKey(npc.Id, tpl.TemplateId)];
            var pr = EconomyEngine.CalculatePrice(tpl.BasePrice, stock.Stock, stock.TargetStock, ActiveEventType, tpl.IsCombatSupplyOrWeapon, memory.Reputation, hasDefender, hasHaggle);
            parts.Add($"{tpl.Name}: {pr.FinalBuyPrice}g (estoque {stock.Stock}/{stock.TargetStock})");
        }
        return string.Join("; ", parts);
    }

    private string BuildWorldContextSummaryLocked(NpcMemoryRecord memory)
    {
        var evText = _activeWorldEvent is not null
            ? $"Evento ativo: {_activeWorldEvent.Title} ({_activeWorldEvent.Description})."
            : "A Vila de Slopia está tranquila no momento.";
        var memText = string.IsNullOrWhiteSpace(memory.MemorySummary)
            ? "Primeiro encontro recente."
            : $"Memória prévia: {memory.MemorySummary}";
        return $"{evText} {memText}";
    }

    private static string DetermineFallbackNpcAction(WorldNpc npc, NpcMemoryRecord memory, string utterance)
    {
        var lower = utterance.ToLowerInvariant();
        if (EconomyEngine.IsServiceRefused(memory.Reputation) && npc.AllowedActions.Contains("refuse_service"))
            return "refuse_service";
        if ((lower.Contains("desconto") || lower.Contains("barato") || lower.Contains("pechincha")) &&
            memory.Reputation >= 0 && npc.AllowedActions.Contains("small_discount"))
            return "small_discount";
        if ((lower.Contains("missao") || lower.Contains("missão") || lower.Contains("ajudar") || lower.Contains("tarefa")) &&
            npc.AllowedActions.Contains("offer_quest"))
            return "offer_quest";
        if ((lower.Contains("ajuda") || lower.Contains("batalha") || lower.Contains("acompanhe")) &&
            npc.AllowedActions.Contains("join_party_assist"))
            return "join_party_assist";
        if ((lower.Contains("comprar") || lower.Contains("loja") || lower.Contains("vender")) &&
            npc.AllowedActions.Contains("open_shop"))
            return "open_shop";
        return "none";
    }

    private string BuildDeterministicNpcReply(WorldNpc npc, NpcMemoryRecord memory, string action)
    {
        if (EconomyEngine.IsServiceRefused(memory.Reputation))
            return "Não faço negócios com quem prejudica a Vila de Slopia. Reconquiste nossa confiança primeiro.";

        if (_activeWorldEvent?.Type == WorldEventType.TownInvasion)
            return $"A vila está sob invasão! Os suprimentos ficaram mais caros, mas quem defender Slopia terá desconto!";
        if (_activeWorldEvent?.Type == WorldEventType.MeteorFall)
            return "Um meteoro caiu nas terras selvagens! Criaturas estelares guardam relíquias raras na cratera.";
        if (_activeWorldEvent?.Type == WorldEventType.NpcInDistress)
            return "Ouvi dizer que uma caravana foi emboscada fora dos portões! Salve o viajante para ganhar prestígio.";

        return action switch
        {
            "small_discount" => "Você parece honrado. Concedo 10% de desconto temporário nos meus preços calculados.",
            "offer_quest" => "Tenho uma tarefa urgente nas fronteiras de Slopia. Aceite a missão se estiver pronto!",
            "join_party_assist" => "Estarei ao seu lado na sua próxima batalha contra as criaturas de Slopia!",
            _ => $"Saudações, viajante! Sou {npc.Name} ({npc.RoleLabel}). Como posso auxiliar hoje?"
        };
    }

    private void RestockEconomyGraduallyLocked()
    {
        foreach (var stock in _economyLedger.Values)
        {
            if (stock.Stock < stock.TargetStock)
            {
                stock.Stock++;
                _database.UpsertEconomyStock(stock);
            }
        }
    }

    /// <summary>
    /// Permite ajustar reputação de um jogador com um NPC (usado por eventos do World Director e testes).
    /// </summary>
    public void AdjustPlayerReputationWithTown(string playerId, int delta, bool grantDefenderBonus = false)
    {
        lock (_simLock)
        {
            AdjustPlayerReputationWithTownLocked(playerId, delta, grantDefenderBonus);
        }
    }

    private void AdjustPlayerReputationWithTownLocked(string playerId, int delta, bool grantDefenderBonus)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        foreach (var npc in _npcs.Values)
        {
            var mem = _database.LoadOrCreateNpcMemory(npc.Id, playerId);
            mem.Reputation = Math.Clamp(mem.Reputation + delta, -100, 100);
            if (grantDefenderBonus)
            {
                mem.DefenderBonusUntilUtc = nowUtc.AddMinutes(15);
            }
            _database.SaveNpcMemory(mem);
        }
    }
}
