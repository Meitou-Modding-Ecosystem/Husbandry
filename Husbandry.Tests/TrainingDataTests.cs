using Meitou.Data;
using Meitou.Data.Fcs;

namespace Husbandry.Tests;

/// <summary>
/// The training buildings' records (docs/husbandry.md "Data file"): each needs a stand-in building the game has.
/// </summary>
public sealed class TrainingDataTests
{
    /// <summary>
    /// With neither a Wooden Barrel nor a Storage: General in the data (a mod renamed or removed them), the Bone Pile stands in on the Prisoner
    /// Pole, as the other two buildings do, instead of failing the whole mod's load.
    /// </summary>
    [Fact]
    public void Bone_pile_without_storage_buildings_stands_in_on_the_prisoner_pole()
    {
        var game = new GameDatabase();
        var file = new FcsFile();
        file.Records.Add(Building("1-test.mod", HusbandryData.ModelName));
        game.Apply(file, "test.mod");

        var records = TrainingData.Build(game).ToList();

        var pile = Assert.Single(records, r => r.StringId == HusbandryData.BonePile);
        Assert.Equal("Bone Pile", pile.Name);
        Assert.False(pile.Bools["has inventory"]);
    }

    /// <summary>
    /// A BUILDING record.
    /// </summary>
    static FcsRecord Building(string id, string name) => new() { StringId = id, Name = name, RecordType = FcsRecordType.Building };
}
