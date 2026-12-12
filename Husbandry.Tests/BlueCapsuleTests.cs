using Husbandry.Capsules;
using Meitou.Data;
using Meitou.Data.Fcs;

namespace Husbandry.Tests;

/// <summary>
/// The Blue Beast Capsule (docs/husbandry.md "Beast Capsules"): a capsule item at 80% capture, made from an Iron Plate and an Electrical
/// Component, wearing its own model when the import made it.
/// </summary>
public sealed class BlueCapsuleTests
{
    /// <summary>
    /// The game items the records are made from, and the blue model's material when <paramref name="withModel"/>.
    /// </summary>
    static GameDatabase Game(bool withModel)
    {
        var file = new FcsFile();
        file.Records.Add(Record("1-gamedata.base", "Fertiliser", FcsRecordType.Item));
        file.Records.Add(Record("42159-gamedata.base", "Iron Plates", FcsRecordType.Item));
        file.Records.Add(Record("2-gamedata.base", "Electrical Components", FcsRecordType.Item));
        if (withModel) file.Records.Add(Record(CapsuleData.BlueMaterial, "Blue Beast Capsule", FcsRecordType.MaterialSpecsClothing));
        var game = new GameDatabase();
        game.Apply(file, "test.mod");
        return game;
    }

    /// <summary>
    /// A record of a type.
    /// </summary>
    static FcsRecord Record(string id, string name, FcsRecordType type) => new() { StringId = id, Flags = 0x10, Name = name, RecordType = type };

    /// <summary>
    /// The blue capsule catches at 80% (fails 20%), is made from one Iron Plate and one Electrical Component and is a capsule item the capture
    /// rules pick up. Catches a blue capsule at the Beast Capsule's rate, the wrong ingredients, or one that isn't a capsule at all.
    /// </summary>
    [Fact]
    public void The_blue_capsule_catches_at_eighty_percent_from_an_iron_plate_and_an_electrical_component()
    {
        var game = Game(withModel: false);
        var blue = CapsuleData.Blue(game, CapsuleData.Build(game));
        BenchData.AddBlueRecipe(game, blue);

        Assert.Equal(HusbandryData.BlueCapsule, blue.StringId);
        Assert.Equal(0.8f, blue.Floats[CapsuleData.CaptureField]);
        Assert.Equal(
            [("42159-gamedata.base", 100), ("2-gamedata.base", 100)],
            blue.References["ingredients"].Select(r => (r.TargetStringId, r.Value0)));
        Assert.False(blue.Floats.ContainsKey("profitability"));

        var data = new GameDatabase();
        var file = new FcsFile();
        file.Records.Add(blue);
        data.Apply(file, "husbandry.mod");
        Assert.Equal(0.8f, CapsuleData.Chances(data)[HusbandryData.BlueCapsule]);
    }

    /// <summary>
    /// With the imported model the blue capsule wears its own mesh and material and an icon drawn from it; without, the Beast Capsule's look.
    /// Catches a blue capsule that looks like the plain one when its model is there, or points at a missing mesh when it isn't.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_blue_capsule_wears_its_own_model_when_the_import_made_it(bool withModel)
    {
        var game = Game(withModel);
        var blue = CapsuleData.Blue(game, CapsuleData.Build(game));

        Assert.Equal(withModel, blue.Filenames.GetValueOrDefault("mesh") == CapsuleData.BlueMesh);
        Assert.Equal(withModel, blue.References.TryGetValue("material", out var m) && m.Single().TargetStringId == CapsuleData.BlueMaterial);
        Assert.Equal(withModel, blue.Bools["auto icon image"]);
    }
}
