using Husbandry.Capsules;
using Meitou.Data;
using Meitou.Data.Fcs;

namespace Husbandry.Tests;

/// <summary>
/// The Blue and Gold Beast Capsules (docs/husbandry.md "Beast Capsules"): capsule items at their own capture chance, their recipes, their own
/// models and icons, and the researches that enable them.
/// </summary>
public sealed class CapsuleKindTests
{
    /// <summary>
    /// The game items the records are made from, and the kinds' model materials when <paramref name="withModels"/>.
    /// </summary>
    static GameDatabase Game(bool withModels, bool withSteel = true)
    {
        var file = new FcsFile();
        file.Records.Add(Record("1966-gamedata.base", "Basic Medical Workbench", FcsRecordType.Building));
        file.Records.Add(Record("2268-gamedata.base", "medical crafting basic", FcsRecordType.BuildingFunctionality));
        file.Records.Add(Record("1-gamedata.base", "Fertiliser", FcsRecordType.Item));
        file.Records.Add(Record("42159-gamedata.base", "Iron Plates", FcsRecordType.Item));
        file.Records.Add(Record("2-gamedata.base", "Electrical Components", FcsRecordType.Item));
        if (withSteel) file.Records.Add(Record("3-gamedata.base", "Steel Bars", FcsRecordType.Item));
        file.Records.Add(Record("4-gamedata.base", "Book", FcsRecordType.Item));
        file.Records.Add(Record("5-gamedata.base", "Ancient Science Book", FcsRecordType.Item));
        file.Records.Add(Record("6-gamedata.base", "Engineering Research", FcsRecordType.Item));
        if (withModels)
        {
            foreach (var kind in CapsuleData.Kinds) file.Records.Add(Record(kind.Material, kind.Name, FcsRecordType.MaterialSpecsClothing));
        }

        var game = new GameDatabase();
        game.Apply(file, "test.mod");
        return game;
    }

    /// <summary>
    /// A record of a type.
    /// </summary>
    static FcsRecord Record(string id, string name, FcsRecordType type) => new() { StringId = id, Flags = 0x10, Name = name, RecordType = type };

    /// <summary>
    /// The kind's record, with its recipe.
    /// </summary>
    static FcsRecord Made(GameDatabase game, CapsuleKind kind)
    {
        var record = CapsuleData.Variant(game, CapsuleData.Build(game), kind);
        BenchData.AddKindRecipe(game, record);
        return record;
    }

    /// <summary>
    /// The blue capsule fails 20% of the time and is made from an Iron Plate and an Electrical Component; the gold one fails 5% of the time and
    /// is made from a Steel Bar and an Electrical Component. Both are capsule items the capture rules pick up. Catches a kind at the wrong
    /// rate, with the wrong ingredients, or not a capsule at all.
    /// </summary>
    [Theory]
    [InlineData(HusbandryData.BlueCapsule, 0.8f, "42159-gamedata.base")]
    [InlineData(HusbandryData.GoldCapsule, 0.95f, "3-gamedata.base")]
    public void Each_kind_catches_at_its_own_chance_from_its_own_ingredients(string id, float chance, string metal)
    {
        var game = Game(withModels: false);
        var record = Made(game, CapsuleData.Kinds.Single(k => k.Id == id));

        Assert.Equal(chance, record.Floats[CapsuleData.CaptureField]);
        Assert.Equal([(metal, 100), ("2-gamedata.base", 100)], record.References["ingredients"].Select(r => (r.TargetStringId, r.Value0)));
        Assert.False(record.Floats.ContainsKey("profitability"));

        var data = new GameDatabase();
        var file = new FcsFile();
        file.Records.Add(record);
        data.Apply(file, "husbandry.mod");
        Assert.Equal(chance, CapsuleData.Chances(data)[id]);
    }

    /// <summary>
    /// Each capsule's description, which the craft list and the tooltip show, names its catch chance: 60% for the Beast Capsule, 80% blue, 95%
    /// gold. Catches kinds a player can't tell apart before crafting one.
    /// </summary>
    [Fact]
    public void Each_capsules_description_names_its_catch_chance()
    {
        var game = Game(withModels: false);
        var empty = CapsuleData.Build(game);

        Assert.Contains("Catch chance on a wild beast: 60%.", empty.Strings["description"]);
        Assert.Contains("Catch chance on a wild beast: 80%.", CapsuleData.Variant(game, empty, CapsuleData.Blue).Strings["description"]);
        Assert.Contains("Catch chance on a wild beast: 95%.", CapsuleData.Variant(game, empty, CapsuleData.Gold).Strings["description"]);
    }

    /// <summary>
    /// With the imported model a kind wears its own mesh and material; without, the Beast Capsule's look. Either way it has its own icon.
    /// Catches a kind that looks like the plain capsule when its model is there, or points at a missing mesh when it isn't.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Each_kind_wears_its_own_model_when_the_import_made_it(bool withModels)
    {
        var game = Game(withModels);

        foreach (var kind in CapsuleData.Kinds)
        {
            var record = CapsuleData.Variant(game, CapsuleData.Build(game), kind);

            Assert.Equal(withModels, record.Filenames.GetValueOrDefault("mesh") == kind.Mesh);
            Assert.Equal(withModels, record.References.TryGetValue("material", out var m) && m.Single().TargetStringId == kind.Material);
            Assert.Equal(kind.Icon, record.Filenames["icon"]);
            Assert.False(record.Bools["auto icon image"]);
        }
    }

    /// <summary>
    /// The icons tools/make-icons.py made are in the mod. Catches a kind pointing at an icon that was never made.
    /// </summary>
    [Fact]
    public void Each_kinds_icon_is_in_the_mod()
    {
        string icons = Path.Combine(Root(), "Husbandry", "items", "icons");

        Assert.All(CapsuleData.Kinds, k => Assert.True(File.Exists(Path.Combine(icons, $"husbandry-{k.IconName}.png")), k.IconName));
    }

    /// <summary>
    /// Advanced Capture (after Animal Husbandry) enables the blue capsule for four Books and an Ancient Science Book; Pre-Collapse Capture (after
    /// Advanced Capture) enables the gold one for four Books and an Engineering Research. Catches a capsule craftable without its research, or a
    /// research at the wrong price.
    /// </summary>
    [Fact]
    public void Each_kind_has_its_own_research()
    {
        var researches = CaptureResearch.Build(Game(withModels: false)).ToDictionary(r => r.StringId);

        var advanced = researches[HusbandryData.AdvancedCapture];
        Assert.Equal(HusbandryData.BlueCapsule, advanced.References["enable item"].Single().TargetStringId);
        Assert.Equal(HusbandryData.Research, advanced.References["requirements"].Single().TargetStringId);
        Assert.Equal([("4-gamedata.base", 4), ("5-gamedata.base", 1)], advanced.References["cost"].Select(r => (r.TargetStringId, r.Value0)));

        var preCollapse = researches[HusbandryData.PreCollapseCapture];
        Assert.Equal(HusbandryData.GoldCapsule, preCollapse.References["enable item"].Single().TargetStringId);
        Assert.Equal(HusbandryData.AdvancedCapture, preCollapse.References["requirements"].Single().TargetStringId);
        Assert.Equal([("4-gamedata.base", 4), ("6-gamedata.base", 1)], preCollapse.References["cost"].Select(r => (r.TargetStringId, r.Value0)));
        Assert.True(preCollapse.Ints["level"] > advanced.Ints["level"]);
    }

    /// <summary>
    /// A game without an ingredient (here Steel Bars, as under a mod that renamed it) still gets its records: that capsule has no recipe and the
    /// bench doesn't list it, the others are unchanged. Catches the whole mod failing to load over one missing item.
    /// </summary>
    [Fact]
    public void A_missing_ingredient_leaves_only_that_capsule_uncraftable()
    {
        var game = Game(withModels: false, withSteel: false);
        var gold = CapsuleData.Variant(game, CapsuleData.Build(game), CapsuleData.Gold);
        var blue = Made(game, CapsuleData.Blue);

        BenchData.AddKindRecipe(game, gold);
        var bench = BenchData.Build(game).Single(r => r.StringId == BenchData.Work);

        Assert.False(gold.References.ContainsKey("ingredients"));
        Assert.True(blue.References.ContainsKey("ingredients"));
        Assert.DoesNotContain(bench.References["item crafts"], r => r.TargetStringId == HusbandryData.GoldCapsule);
        Assert.Contains(bench.References["item crafts"], r => r.TargetStringId == HusbandryData.BlueCapsule);
    }

    /// <summary>
    /// A game without the rarer research book still gets the research, costing only the Books. Catches the mod failing to load over it.
    /// </summary>
    [Fact]
    public void A_missing_research_book_is_left_out_of_the_cost()
    {
        var file = new FcsFile();
        file.Records.Add(Record("4-gamedata.base", "Book", FcsRecordType.Item));
        var game = new GameDatabase();
        game.Apply(file, "test.mod");

        var researches = CaptureResearch.Build(game).ToList();

        Assert.All(researches, r => Assert.Equal([("4-gamedata.base", 4)], r.References["cost"].Select(c => (c.TargetStringId, c.Value0))));
    }

    /// <summary>
    /// The repository root, found above the test's directory by its solution file.
    /// </summary>
    static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !dir.EnumerateFiles("*.slnx").Any() && !dir.EnumerateFiles("*.sln").Any()) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("No solution file above the tests.");
    }
}
