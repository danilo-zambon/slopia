using Slopia.Core.Items;
using Slopia.Core.Models;
using Slopia.Core.Protocol;

namespace Slopia.Server.World;

public sealed partial class WorldSimulation
{
    public static (int Tier, double DamageBonusPercent, double LootBonusPercent) ComputeBestiaryMastery(int kills)
    {
        if (kills >= 100) return (2, 10.0, 10.0);
        if (kills >= 25) return (1, 5.0, 5.0);
        return (0, 0.0, 0.0);
    }

    private List<BountyContractDto> BuildRotatingBountyContractsLocked(ConnectedPlayer player)
    {
        // Rotaciona contratos de caçada ligados ao WorldHuntRegistry (superfície Z=0 + subsolos Z=-1..-3)
        var rotationBucket = (int)(CurrentTick / 12_000);
        var lvl = Math.Clamp(player.Record.Level, 1, 100);
        var existing = _database.LoadPlayerBounties(player.Record.Id);
        var acceptedIds = new HashSet<string>(existing.Select(e => e.QuestId), StringComparer.OrdinalIgnoreCase);

        (BiomeType Biome, int FloorZ, int OffsetX, int OffsetY)[] slots = lvl switch
        {
            <= 15 => [(BiomeType.Plains, 0, 20, 18), (BiomeType.Forest, 0, 48, 22), (BiomeType.Plains, -1, 32, 32), (BiomeType.CherryBlossom, 0, -45, 25)],
            <= 40 => [(BiomeType.Swamp, 0, 80, 40), (BiomeType.Desert, 0, -90, 55), (BiomeType.Forest, -1, 64, 64), (BiomeType.CrystalCavern, -2, 96, 48)],
            <= 70 => [(BiomeType.Tundra, 0, 140, -80), (BiomeType.CursedGraveyard, 0, -130, -70), (BiomeType.Volcano, -2, 160, 110), (BiomeType.ArcaneRuins, -3, 192, -96)],
            _ => [(BiomeType.Volcano, 0, 210, 150), (BiomeType.CorruptedAbyss, 0, -210, -150), (BiomeType.Ashlands, -2, 240, -120), (BiomeType.CorruptedAbyss, -3, -240, 180)]
        };

        var result = new List<BountyContractDto>(4);
        for (var i = 0; i < slots.Length; i++)
        {
            var (biome, z, ox, oy) = slots[i];
            var hx = Map.TownSpawn.X + ox + (rotationBucket * 17);
            var hy = Map.TownSpawn.Y + oy + (rotationBucket * 13);
            var hunt = WorldHuntRegistry.ResolveHuntAt(hx, hy, z, biome, Map.Seed);
            var targetSpecies = hunt.SpeciesNames.Count > 0
                ? hunt.SpeciesNames[(rotationBucket + i) % hunt.SpeciesNames.Count]
                : "Goblin Errante";
            var cid = $"bty_{rotationBucket}_{i}_{z}_{targetSpecies.ToLowerInvariant().Replace(' ', '_')}";
            var goal = 4 + (i * 2);
            var recLv = Math.Clamp(lvl + (i * 2), 1, 100);
            var gold = 75 + recLv * 8 + Math.Abs(z) * 35;
            var xp = 110 + recLv * 18 + Math.Abs(z) * 50;
            var mats = 1 + (Math.Abs(z) >= 2 ? 1 : 0);

            result.Add(new BountyContractDto(
                cid,
                hunt.Name,
                targetSpecies,
                biome,
                z,
                goal,
                recLv,
                gold,
                xp,
                mats,
                acceptedIds.Contains(cid)));
        }

        return result;
    }

    private void HandleRequestJournalAndBountiesLocked(ConnectedPlayer player, RequestJournalAndBountiesIntent intent, List<OutboundMessage> outbox)
    {
        var action = (intent.Action ?? "open").Trim().ToLowerInvariant();
        string? note = null;
        var available = BuildRotatingBountyContractsLocked(player);

        if (action == "accept_bounty" && !string.IsNullOrWhiteSpace(intent.ContractId))
        {
            var contract = available.FirstOrDefault(c => c.ContractId.Equals(intent.ContractId, StringComparison.OrdinalIgnoreCase));
            if (contract is null)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Contrato de cacada nao encontrado.")));
                return;
            }
            if (!contract.IsAccepted)
            {
                var title = $"Cacada: {contract.TargetSpecies} ({contract.HuntName})";
                _database.UpsertPlayerBounty(
                    player.Record.Id,
                    contract.ContractId,
                    title,
                    contract.HuntName,
                    contract.TargetSpecies,
                    contract.Biome,
                    contract.FloorZ,
                    progress: 0,
                    goal: contract.Goal,
                    rewardGold: contract.RewardGold,
                    rewardXp: contract.RewardXp,
                    rewardMats: contract.RewardMaterials,
                    claimed: false);
                note = $"Contrato aceito: {title} ({TileGlyphs.FormatFloorLabel(contract.FloorZ)})!";
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Cacada] {note}")));
            }
        }
        else if (action == "claim_bounty" && !string.IsNullOrWhiteSpace(intent.ContractId))
        {
            var bounties = _database.LoadPlayerBounties(player.Record.Id);
            var b = bounties.FirstOrDefault(x => x.QuestId.Equals(intent.ContractId, StringComparison.OrdinalIgnoreCase));
            if (b is null || !b.IsCompleted || b.IsClaimed)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new ErrorMessage("Este contrato ainda nao esta concluido ou ja foi resgatado.")));
                return;
            }

            player.Record.Gold += b.RewardGold;
            GrantXpLocked(player, b.RewardXp);
            player.Record.Inventory.Add(ProceduralItemGenerator.CreateForgeMaterial(Map.GetBiome(player.Record.X, player.Record.Y, player.Record.Z), player.Record.Level, _rng));
            _database.UpsertPlayerBounty(player.Record.Id, b.QuestId, b.Title, b.LocationLabel, b.TargetSpecies, BiomeType.Plains, b.FloorZ, b.Progress, b.Goal, b.RewardGold, b.RewardXp, 1, claimed: true);

            // Bônus de reputação com os NPCs da cidade!
            foreach (var npc in _npcs.Values.Take(2))
            {
                var mem = _database.LoadOrCreateNpcMemory(npc.Id, player.Record.Id);
                mem.Reputation = Math.Clamp(mem.Reputation + 5, -100, 100);
                _database.SaveNpcMemory(mem);
            }

            _database.SavePlayer(player.Record);
            note = $"Recompensa resgatada: +{b.RewardGold}g, +{b.RewardXp} XP, +1 Material de Forja e +Reputacao!";
            outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Cacada] {note}")));
            outbox.Add(new OutboundMessage(player.Record.Id, BuildCharacterSheetLocked(player)));
        }

        outbox.Add(new OutboundMessage(player.Record.Id, BuildJournalAndBountiesMessageLocked(player, note)));
    }

    private JournalAndBountiesMessage BuildJournalAndBountiesMessageLocked(ConnectedPlayer player, string? note = null)
    {
        var active = new List<QuestJournalEntryDto>();
        var completed = new List<QuestJournalEntryDto>();

        // 1. Missões de NPCs
        foreach (var npc in _npcs.Values)
        {
            var mem = _database.LoadOrCreateNpcMemory(npc.Id, player.Record.Id);
            if (mem.ActiveQuest is not { IsAccepted: true } q) continue;
            var entry = new QuestJournalEntryDto(
                q.QuestId,
                q.Title,
                npc.Name,
                "Inimigos da Regiao",
                Map.GetRegionNameAt(npc.X, npc.Y, npc.Z),
                npc.Z,
                q.Progress,
                q.Goal,
                q.RewardGold,
                q.RewardXp,
                q.Progress >= q.Goal || q.IsCompleted,
                q.IsCompleted,
                IsBountyContract: false);
            if (entry.IsClaimed) completed.Add(entry);
            else active.Add(entry);
        }

        // 2. Contratos do Quadro de Caçadas das Hunts
        foreach (var b in _database.LoadPlayerBounties(player.Record.Id))
        {
            if (b.IsClaimed) completed.Add(b);
            else active.Add(b);
        }

        var available = BuildRotatingBountyContractsLocked(player);
        return new JournalAndBountiesMessage(active, completed, available, note);
    }

    private void HandleRequestBestiaryLocked(ConnectedPlayer player, List<OutboundMessage> outbox)
    {
        var kills = _database.LoadPlayerBestiaryKills(player.Record.Id);
        var templateSkills = _database.LoadBestiaryKnownSkillNamesByMonster();
        var entries = new List<BestiaryEntryDto>(kills.Count);

        foreach (var (species, biome, huntName, killCount, glyph, colorHex) in kills)
        {
            var (tier, dmgBonus, lootBonus) = ComputeBestiaryMastery(killCount);
            var skills = templateSkills.TryGetValue(species, out var sk) && sk.Count > 0
                ? sk
                : ["Investida Selvagem", "Golpe Elemental"];
            var dropSummary = "Equipamentos Procedurais (Comum..Lendario), Ouro e Materiais de Forja";
            entries.Add(new BestiaryEntryDto(
                species,
                biome,
                string.IsNullOrWhiteSpace(huntName) ? "Mundo Aberto" : huntName,
                killCount,
                tier,
                dmgBonus,
                lootBonus,
                skills,
                dropSummary,
                glyph,
                colorHex));
        }

        outbox.Add(new OutboundMessage(player.Record.Id, new BestiaryStateMessage(entries)));
    }

    /// <summary>
    /// Atualiza o Bestiário do jogador e os Contratos do Quadro de Caçadas ao derrotar monstros,
    /// retornando o percentual de bônus de loot/ouro concedido pela Maestria de Caçador!
    /// </summary>
    private double AdvanceBountiesAndBestiaryLocked(ConnectedPlayer player, List<WorldMonster> defeatedMonsters, List<OutboundMessage> outbox)
    {
        if (defeatedMonsters.Count == 0)
            return 0.0;

        var maxLootBonus = 0.0;
        var activeBounties = _database.LoadPlayerBounties(player.Record.Id)
            .Where(b => !b.IsClaimed)
            .ToList();

        foreach (var m in defeatedMonsters)
        {
            var biome = Map.GetBiome(m.X, m.Y, m.Z);
            var hunt = Map.GetHuntZoneAt(m.X, m.Y, m.Z)?.Name ?? "Mundo Aberto";
            var newKills = _database.IncrementBestiaryKill(player.Record.Id, m.Name, biome, hunt, m.Glyph, m.ColorHex);
            var (tier, dmgPct, lootPct) = ComputeBestiaryMastery(newKills);
            if (lootPct > maxLootBonus)
                maxLootBonus = lootPct;
            if (newKills == 25 || newKills == 100)
            {
                outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Bestiario] Maestria Grau {tier} contra [{m.Name}] desbloqueada! (+{dmgPct:F0}% Dano / +{lootPct:F0}% Ouro/Loot)")));
            }

            foreach (var b in activeBounties)
            {
                if (b.Progress >= b.Goal) continue;
                if (m.Name.Contains(b.TargetSpecies, StringComparison.OrdinalIgnoreCase) ||
                    b.TargetSpecies.Contains(m.Name, StringComparison.OrdinalIgnoreCase))
                {
                    var nextProg = Math.Min(b.Goal, b.Progress + 1);
                    _database.UpsertPlayerBounty(player.Record.Id, b.QuestId, b.Title, b.LocationLabel, b.TargetSpecies, biome, b.FloorZ, nextProg, b.Goal, b.RewardGold, b.RewardXp, 1, claimed: false);
                    var doneTag = nextProg >= b.Goal ? " (CONCLUIDA! Abra [J] para resgatar!)" : "";
                    outbox.Add(new OutboundMessage(player.Record.Id, new LogMessage("system", $"[Cacada] {b.Title}: {nextProg}/{b.Goal}{doneTag}")));
                }
            }
        }

        return maxLootBonus;
    }
}
