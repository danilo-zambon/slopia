using Slopia.Core.Classes;
using Slopia.Core.Effects;
using Slopia.Core.Models;
using Xunit;

namespace Slopia.Tests;

public sealed class SkillTranslationAndUiTests
{
    [Fact]
    public void SkillMechanicsDescriber_AllV6EnumsTranslateToPortugueseWithoutRawEnglishNames()
    {
        foreach (var cond in Enum.GetValues<SkillConditionKind>())
        {
            if (cond == SkillConditionKind.None) continue;
            var pt = SkillMechanicsDescriber.FormatCondition(cond);
            Assert.False(string.IsNullOrWhiteSpace(pt));
            Assert.DoesNotContain(cond.ToString(), pt, StringComparison.Ordinal);
        }

        foreach (var mut in Enum.GetValues<SkillMutatorKind>())
        {
            if (mut == SkillMutatorKind.None) continue;
            var pt = SkillMechanicsDescriber.FormatMutator(mut);
            Assert.False(string.IsNullOrWhiteSpace(pt));
            Assert.DoesNotContain(mut.ToString(), pt, StringComparison.Ordinal);
        }

        foreach (var wm in Enum.GetValues<WorldSkillModKind>())
        {
            if (wm == WorldSkillModKind.None) continue;
            var pt = SkillMechanicsDescriber.FormatWorldMod(wm, 0.12);
            Assert.False(string.IsNullOrWhiteSpace(pt));
            Assert.DoesNotContain(wm.ToString(), pt, StringComparison.Ordinal);
        }

        foreach (var ks in Enum.GetValues<KeystoneRuleKind>())
        {
            if (ks == KeystoneRuleKind.None) continue;
            var pt = SkillMechanicsDescriber.FormatKeystoneRule(ks);
            Assert.False(string.IsNullOrWhiteSpace(pt));
            Assert.DoesNotContain(ks.ToString(), pt, StringComparison.Ordinal);
        }

        foreach (var act in Enum.GetValues<ClassResourceActionKind>())
        {
            var pt = SkillMechanicsDescriber.FormatClassResourceAction(act, 2);
            Assert.False(string.IsNullOrWhiteSpace(pt));
            Assert.DoesNotContain(act.ToString(), pt, StringComparison.Ordinal);
        }

        foreach (var conv in Enum.GetValues<ResourceConvertKind>())
        {
            var pt = SkillMechanicsDescriber.FormatResourceConvert(conv);
            Assert.False(string.IsNullOrWhiteSpace(pt));
            Assert.DoesNotContain(conv.ToString(), pt, StringComparison.Ordinal);
        }

        foreach (var op in Enum.GetValues<EffectOp>())
        {
            var pt = SkillMechanicsDescriber.FormatEffectOpNamePtBr(op);
            Assert.False(string.IsNullOrWhiteSpace(pt));
            Assert.DoesNotContain(op.ToString(), pt, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void UnifiedRadialTree_NoSkillDescriptionOrTooltipContainsRawEnglishEnumIdentifiers()
    {
        var catalog = ClassCatalog.LoadDefault();
        var birth = catalog.All[0];
        var spec = catalog.All[5];
        var innate = CharacterInnateSynthesizer.SynthesizeDeterministic(birth, spec, "audit-ptbr-seed");
        var nodes = UnifiedRadialTreeBuilder.BuildUnified145NodeTree(birth, spec, innate, "audit-ptbr-seed");

        string[] forbiddenTokens =
        [
            "InnateStacksAtLeast",
            "SelfInnateStacksAtLeast",
            "TargetHasComboTag",
            "TargetBelow50Hp",
            "BonusCritOnMarked",
            "MoveSpeedBonus",
            "LootGoldBonus",
            "InnateTriggersAtHalfThreshold",
            "ClassModeShift",
            "ConditionalBranch",
            "ResourceConvert",
            "OverworldSkillMod",
            "KeystoneRuleMod"
        ];

        Assert.NotEmpty(nodes);
        foreach (var node in nodes)
        {
            var tooltip = SkillMechanicsDescriber.BuildFullSkillTooltip(
                node.Skill,
                birth.ResourceName,
                node.Rarity,
                rank: 1,
                maxRank: node.MaxRank,
                requiredLevel: node.RequiredLevel);

            foreach (var bad in forbiddenTokens)
            {
                Assert.DoesNotContain(bad, node.Skill.Description, StringComparison.Ordinal);
                Assert.DoesNotContain(bad, tooltip, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void SanitizeLegacyEnglishTerms_CleansSavedEnglishTokensInOldDescriptions()
    {
        var legacy = "Passiva (Ao acertar | SelfInnateStacksAtLeast): dispara AtbShift com mutador [BonusCritOnMarked] e MoveSpeedBonus.";
        var clean = SkillMechanicsDescriber.SanitizeLegacyEnglishTerms(legacy);
        Assert.DoesNotContain("SelfInnateStacksAtLeast", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("BonusCritOnMarked", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("MoveSpeedBonus", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("AtbShift", clean, StringComparison.Ordinal);
    }
}
