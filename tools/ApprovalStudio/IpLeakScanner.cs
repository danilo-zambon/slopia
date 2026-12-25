using System.Text.RegularExpressions;
using Slopia.Content;

namespace ApprovalStudio;

public sealed record IpLeakFinding(string Location, string MatchedTerm);

/// <summary>
/// Scanner negativo automatizado exclusivo do Software Privado de Aprovação:
/// Impede que nomes de obras, personagens, clãs, técnicas originais das 18 fontes
/// ou palavras mágicas do Tibia vazem para os Content Bundles ou para o glossário i18n do jogo.
/// </summary>
public static class IpLeakScanner
{
    private static readonly string[] ProhibitedTerms =
    [
        // Títulos e termos diretos das 18 obras
        "jujutsu kaisen", "jujutsu", "hunter x hunter", "bleach", "one piece", "frieren",
        "demon slayer", "kimetsu no yaiba", "naruto", "jojo", "black clover", "chainsaw man",
        "my hero academia", "boku no hero", "mashle", "berserk", "akashic records",
        "tower of god", "tensei shitara", "solo leveling",
        // Personagens e técnicas protegidas (amostra representativa de bloqueio estrito)
        "gojo", "sukuna", "nanami", "mahoraga", "boogie woogie", "vazio ilimitado", "unlimited void",
        "santuario malevolente", "malevolent shrine", "hollow purple", "black flash",
        "gon freecss", "killua", "kurapika", "hisoka", "jajanken", "bungee gum", "nen",
        "ichigo", "byakuya", "kenpachi", "aizen", "bankai", "shikai", "zanpakuto", "getsuga tenshou", "kyoka suigetsu",
        "luffy", "zoro", "shanks", "gomu gomu", "gear fifth", "haki",
        "zoltraak", "fern", "stark",
        "tanjiro", "nezuko", "rengoku", "hinokami kagura",
        "sasuke", "kakashi", "rasengan", "sharingan", "chidori", "kage bunshin", "susanoo",
        "jotaro", "dio brando", "star platinum", "za warudo",
        "asta", "yuno", "yami",
        "denji", "pochita", "makima",
        "midoriya", "bakugo", "todoroki", "all might", "one for all", "all for one",
        "mash burnedead",
        "guts", "griffith", "brand of sacrifice",
        "glenn radars", "sistina",
        "twenty-fifth bam", "khun", "shinsu",
        "rimuru", "veldora", "beelzebuth",
        "sung jin-woo", "jinwoo", "igris", "beru",
        // Palavras mágicas e nomes próprios do Tibia
        "tibia", "cipsoft", "exori", "exevo", "exura", "utamo", "utani", "adori", "utevo", "thais", "carlin", "venore"
    ];

    private static readonly Regex CombinedRegex = BuildWordBoundaryRegex();

    public static IReadOnlyList<IpLeakFinding> ScanPayload(PackedBundlePayload payload)
    {
        var findings = new List<IpLeakFinding>();

        foreach (var (key, text) in payload.Glossary)
        {
            ScanText($"i18n:{key} (key)", key, findings);
            ScanText($"i18n:{key} (value)", text, findings);
        }

        foreach (var src in payload.PowerSources)
            ScanText($"power_source:{src.Id}", src.Id, findings);

        foreach (var sk in payload.Skills)
            ScanText($"skill:{sk.Id}", sk.Id, findings);

        foreach (var mon in payload.Monsters)
            ScanText($"monster:{mon.Id}", mon.Id, findings);

        if (payload.InnateFragments is not null)
        {
            foreach (var frag in payload.InnateFragments)
                ScanText($"innate_fragment:{frag.Id}", frag.Id, findings);
        }

        if (payload.ConstellationNodes is not null)
        {
            foreach (var node in payload.ConstellationNodes)
                ScanText($"constellation_node:{node.NodeId}", node.NodeId, findings);
        }

        if (payload.PhenomenonResonances is not null)
        {
            foreach (var rule in payload.PhenomenonResonances)
                ScanText($"phenomenon_resonance:{rule.Id}", rule.Id, findings);
        }

        if (payload.Items is not null)
        {
            foreach (var item in payload.Items)
                ScanText($"item:{item.Id}", item.Id, findings);
        }

        if (payload.HuntZones is not null)
        {
            foreach (var hz in payload.HuntZones)
                ScanText($"hunt_zone:{hz.Id}", hz.Id, findings);
        }

        if (payload.Vocations is not null)
        {
            foreach (var voc in payload.Vocations)
                ScanText($"vocation:{voc.Id}", voc.Id, findings);
        }

        if (payload.Individualities is not null)
        {
            foreach (var ind in payload.Individualities)
                ScanText($"individuality:{ind.Id}", ind.Id, findings);
        }

        if (payload.TreeVariants is not null)
        {
            foreach (var tv in payload.TreeVariants)
            {
                ScanText($"tree_variant:{tv.VariantId}", tv.VariantId, findings);
                foreach (var node in tv.Nodes)
                    ScanText($"variant_node:{node.NodeId}", node.NodeId, findings);
                foreach (var br in tv.Bridges)
                    ScanText($"bridge_node:{br.BridgeId}", br.BridgeId, findings);
            }
        }

        return findings;
    }

    public static IReadOnlyList<IpLeakFinding> ScanFreeText(string location, string text)
    {
        var findings = new List<IpLeakFinding>();
        ScanText(location, text, findings);
        return findings;
    }

    private static void ScanText(string location, string text, List<IpLeakFinding> findings)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        foreach (Match m in CombinedRegex.Matches(text))
        {
            findings.Add(new IpLeakFinding(location, m.Value));
        }
    }

    private static Regex BuildWordBoundaryRegex()
    {
        var escaped = ProhibitedTerms
            .OrderByDescending(t => t.Length)
            .Select(t => Regex.Escape(t).Replace(@"\ ", @"[\s_-]+"));
        var pattern = $@"(?<![a-zA-Z0-9])({string.Join("|", escaped)})(?![a-zA-Z0-9])";
        return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);
    }
}
