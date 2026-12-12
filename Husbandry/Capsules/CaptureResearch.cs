using Meitou.Data;
using Meitou.Data.Fcs;

namespace Husbandry.Capsules;

/// <summary>
/// The capture researches (docs/husbandry.md "Beast Capsules"): Advanced Capture enables the Blue Beast Capsule's craft, Pre-Collapse Capture the
/// Gold Beast Capsule's. Each is a level higher than the one before it (Animal Husbandry is level 1), takes as long as the game's tech level of the
/// same number and costs four Books and one rarer book.
/// </summary>
public static class CaptureResearch
{
    /// <summary>
    /// One research: its record id and name, its level and game hours, the research it follows, the capsule it enables, the names of the rarer
    /// book it costs (tried in order) and its text.
    /// </summary>
    sealed record Step(string Id, string Name, int Level, int Hours, string After, string Enables, string[] Rare, string Text);

    /// <summary>
    /// The game's Book, by the names it may go by.
    /// </summary>
    static readonly string[] Book = ["Book", "Books"];

    /// <summary>
    /// How many Books each costs.
    /// </summary>
    const int Books = 4;

    /// <summary>
    /// Advanced Capture.
    /// </summary>
    public const string AdvancedText = "Better seals and a charged coil that keeps a beast stunned while the capsule closes. Lets the Capsule Bench"
        + " make Blue Beast Capsules, which fail half as often as Beast Capsules.";

    /// <summary>
    /// Pre-Collapse Capture.
    /// </summary>
    public const string PreCollapseText = "Old world circuitry worked into the seal of a steel capsule. Lets the Capsule Bench make Gold Beast"
        + " Capsules, which almost never fail.";

    /// <summary>
    /// The two researches, in order.
    /// </summary>
    static readonly Step[] Steps =
    [
        new(HusbandryData.AdvancedCapture, "Advanced Capture", 2, 4, HusbandryData.Research, HusbandryData.BlueCapsule,
            ["Ancient Science Book", "Science Book", "Science Books"], AdvancedText),
        new(HusbandryData.PreCollapseCapture, "Pre-Collapse Capture", 3, 10, HusbandryData.AdvancedCapture, HusbandryData.GoldCapsule,
            ["Engineering Research"], PreCollapseText),
    ];

    /// <summary>
    /// The researches. Throws when the game has no Book or rarer book.
    /// </summary>
    public static IEnumerable<FcsRecord> Build(GameDatabase game) => [.. Steps.Select(s => Record(game, s))];

    /// <summary>
    /// One research record, laid out as Animal Husbandry's.
    /// </summary>
    static FcsRecord Record(GameDatabase game, Step step)
    {
        var record = HusbandryData.ResearchRecord();
        record.StringId = step.Id;
        record.Name = HusbandryText.Get(step.Name);
        record.Ints["level"] = step.Level;
        record.Ints["time"] = step.Hours;
        record.Strings["description"] = HusbandryText.Get(step.Text);
        record.References["enable buildings"] = [];
        record.References["enable item"] = [new FcsReference(step.Enables, 0, 0, 0)];
        record.References["requirements"] = [new FcsReference(step.After, 0, 0, 0)];
        record.References["cost"] = [new FcsReference(Item(game, Book), Books, 0, 0), new FcsReference(Item(game, step.Rare), 1, 0, 0)];
        return record;
    }

    /// <summary>
    /// The game's ITEM of the first of <paramref name="names"/> it has (the lowest id when several share a name).
    /// </summary>
    static string Item(GameDatabase game, string[] names) =>
        names
            .Select(name => game.OfType(FcsRecordType.Item)
                .Where(r => r.Name == name)
                .OrderBy(r => r.StringId, StringComparer.Ordinal)
                .FirstOrDefault())
            .FirstOrDefault(r => r is not null)?.StringId
            ?? throw new InvalidOperationException($"The game data has no ITEM {string.Join(" or ", names)} for the capture researches.");
}
