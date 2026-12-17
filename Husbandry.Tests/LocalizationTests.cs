using GutenStructure.Localisation;
using Meitou.Localisation;

namespace Husbandry.Tests;

public sealed class LocalizationTests
{
    /// <summary>
    /// The texts kept in constants or built from data, which the shared translation tests cannot find in the source, are in every catalogue.
    /// </summary>
    [Fact]
    public void Constant_and_data_texts_are_translated_into_every_Kenshi_language()
    {
        string[] required =
        [
            HusbandryData.ResearchText, HusbandryData.PostText, "Training Post", "Pet Station", "Bone Pile", "Capsule Bench",
            "Fetch for here", "Guard here", "Hunt from here", "Train: {1}", "Training {1}",
            "Fetch", "Guard", "Hunt", "Scout", "Pack", "Tie up", "Show me your beasts.", "Show me your packs.",
            "Advanced Capture", "Pre-Collapse Capture", Capsules.CaptureResearch.AdvancedText, Capsules.CaptureResearch.PreCollapseText,
            Capsules.BenchData.Text, .. Capsules.CapsuleData.Kinds.SelectMany(k => new[] { k.Name, k.Text }),
        ];

        foreach (string code in ModText.Languages)
        {
            var catalogue = ModText.Catalogue(code);
            Assert.All(required, source => Assert.True(catalogue.ContainsKey(source), $"{code}: {source}"));
            Assert.Contains("Milo", Loc.Format(ModText.Lookup(code, "Caught {1}!"), "Milo"));
        }
    }
}
