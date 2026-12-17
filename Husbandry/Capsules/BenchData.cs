using System.Numerics;
using GutenStructure.Localisation;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Economy;

namespace Husbandry.Capsules;

/// <summary>
/// The Capsule Bench (docs/husbandry.md "Beast Capsules", "Data file"): a crafting bench that makes Beast Capsules from their ingredients. Its
/// functionality is the game's basic medical crafting with only the capsule in its list; the building wears its own look from
/// Structures/capsule-bench.glb when the import made it, else the Basic Medical Workbench's, and keeps that bench's build cost and power draw.
/// </summary>
public static class BenchData
{
    /// <summary>
    /// The record ids: the BUILDING and its BUILDING_FUNCTIONALITY.
    /// </summary>
    public const string Bench = "36-" + HusbandryData.FileName, Work = "37-" + HusbandryData.FileName;

    /// <summary>
    /// The building the structure import makes from Structures/capsule-bench.glb (block 3 in Structures/ids.json).
    /// </summary>
    public const string Look = "900300-" + HusbandryData.FileName;

    /// <summary>
    /// The game's bench it stands in for, and that bench's functionality: string id, then name.
    /// </summary>
    const string StandInId = "1966-gamedata.base", StandInName = "Basic Medical Workbench", WorkModelId = "2268-gamedata.base",
        WorkModelName = "medical crafting basic";

    /// <summary>
    /// The capsule's ingredients, in hundredths of an item: two Iron Plates and a Leather (string id, then name).
    /// </summary>
    static readonly (string Id, string Name, int Hundredths)[] Ingredients =
        [("42159-gamedata.base", "Iron Plates", 200), ("2292-gamedata.base", "Leather", 100)];

    /// <summary>
    /// The names the game's Electrical Components may go by.
    /// </summary>
    static readonly string[] Electrical = ["Electrical Components", "Electrical Component"];

    /// <summary>
    /// The other capsules' ingredients by record id (by id, else by the first of the names the game has): the Blue Beast Capsule an Iron Plate
    /// and an Electrical Component, the Gold Beast Capsule a Steel Bar and an Electrical Component.
    /// </summary>
    static readonly Dictionary<string, (string Id, string[] Names, int Hundredths)[]> KindIngredients = new()
    {
        [HusbandryData.BlueCapsule] = [("42159-gamedata.base", ["Iron Plates", "Iron Plate"], 100), ("", Electrical, 100)],
        [HusbandryData.GoldCapsule] = [("", ["Steel Bars", "Steel Bar"], 100), ("", Electrical, 100)],
    };

    /// <summary>
    /// Game hours to make one capsule (an item craft's <c>production time</c>).
    /// </summary>
    const int CraftHours = 4;

    /// <summary>
    /// How near its use node the operator works (the functionality's <c>use range</c>), so the operator walks to the front of the bench.
    /// </summary>
    const float OperatorReach = 10;

    /// <summary>
    /// The use nodes on its own look: 6 units (room for a body) in front of the table's front edge at local +Z 4.4 (the toolboard is at -Z), 3 units
    /// either side of its middle, turned -90 degrees about Y as the game's front nodes are, so their markers point back at the bench. Two, because
    /// the game takes a machine's position marker from its use nodes only when it has two or more; with one the operator works from the footprint
    /// and can end up at the back or inside the model.
    /// </summary>
    internal static readonly Vector3[] FrontNodes = [new(-3, 0, 10.4f), new(3, 0, 10.4f)];

    /// <summary>
    /// The game's use node record.
    /// </summary>
    const string UseNode = "1183-gamedata.base";

    /// <summary>
    /// The build menu text.
    /// </summary>
    public const string Text = "A workbench for making Beast Capsules from two Iron Plates and a Leather each. With more research it makes Blue"
        + " Beast Capsules from an Iron Plate and an Electrical Component, and Gold Beast Capsules from a Steel Bar and an Electrical Component."
        + " Give one of your people its operate job and keep it stocked.";

    /// <summary>
    /// The functionality and the bench. Throws when the game lacks the stand-in or its functionality.
    /// </summary>
    public static IEnumerable<FcsRecord> Build(GameDatabase game) => [WorkRecord(game), BenchRecord(game)];

    /// <summary>
    /// Gives the capsule its recipe, priced so it still sells for <see cref="CapsuleData.Price"/>: the game prices a crafted item at its
    /// ingredients' worth times 1 + its <c>profitability</c>, ignoring its own <c>value</c>.
    /// </summary>
    public static void AddRecipe(GameDatabase game, FcsRecord capsule)
    {
        var prices = PriceConstants.FromDatabase(game);
        float worth = 0;
        foreach (var (id, name, hundredths) in Ingredients)
            worth += ItemValue.Of(game, Model(game, FcsRecordType.Item, id, name), 50, true, prices) * hundredths / 100f;
        if (worth <= 0) return;

        SetIngredients(game, capsule, Ingredients);
        capsule.Floats["profitability"] = Math.Max(CapsuleData.Price / worth - 1, 0);
    }

    /// <summary>
    /// Gives another capsule kind its recipe (<see cref="KindIngredients"/>); it sells for what the game makes of its ingredients' worth (no
    /// <c>profitability</c> of its own).
    /// </summary>
    public static void AddKindRecipe(GameDatabase game, FcsRecord capsule)
    {
        capsule.Floats.Remove("profitability");
        if (KindRecipe(game, capsule.StringId) is not { } ingredients) return;

        capsule.References["ingredients"] = ingredients;
        capsule.Ints["production time"] = CraftHours;
    }

    /// <summary>
    /// A capsule kind's ingredients, or null when the game lacks one of them (then the kind is not crafted, and the mod still loads).
    /// </summary>
    static List<FcsReference>? KindRecipe(GameDatabase game, string kind)
    {
        var ingredients = new List<FcsReference>();
        foreach (var (id, names, hundredths) in KindIngredients[kind])
        {
            if (FindItem(game, id, names) is not { } item) return null;
            ingredients.Add(new FcsReference(item, hundredths, 0, 0));
        }

        return ingredients;
    }

    /// <summary>
    /// The string id of the game's ITEM <paramref name="id"/>, else of the first of <paramref name="names"/> it has (the lowest id when several
    /// share a name), or null.
    /// </summary>
    internal static string? FindItem(GameDatabase game, string id, string[] names)
    {
        if (game.Find(id) is { Type: FcsRecordType.Item } byId) return byId.StringId;

        return names
            .Select(name => game.OfType(FcsRecordType.Item)
                .Where(r => r.Name == name)
                .OrderBy(r => r.StringId, StringComparer.Ordinal)
                .FirstOrDefault())
            .FirstOrDefault(r => r is not null)?.StringId;
    }

    /// <summary>
    /// Sets an item's ingredients and its craft time.
    /// </summary>
    static void SetIngredients(GameDatabase game, FcsRecord item, (string Id, string Name, int Hundredths)[] ingredients)
    {
        item.References["ingredients"] = [.. ingredients.Select(i => new FcsReference(Model(game, FcsRecordType.Item, i.Id, i.Name).StringId,
            i.Hundredths, 0, 0))];
        item.Ints["production time"] = CraftHours;
    }

    /// <summary>
    /// The functionality: the model's, crafting only the Beast Capsules (the model's Fabrics input is dropped: a craft draws its item's ingredients).
    /// </summary>
    static FcsRecord WorkRecord(GameDatabase game)
    {
        var model = Model(game, FcsRecordType.BuildingFunctionality, WorkModelId, WorkModelName);
        var record = HusbandryData.New(Work, FcsRecordType.BuildingFunctionality, "Capsule Bench");
        HusbandryData.CopyFields(model, record);
        foreach (string list in model.ReferenceLists.Where(l => l != "consumes"))
            record.References[list] = [.. model.GetReferences(list).Select(HusbandryData.Link)];

        record.References["item crafts"] =
        [
            new FcsReference(HusbandryData.Capsule, 5, 0, 0),
            .. CapsuleData.Kinds.Where(k => KindRecipe(game, k.Id) is not null).Select(k => new FcsReference(k.Id, 5, 0, 0)),
        ];
        record.Floats["use range"] = OperatorReach;
        return record;
    }

    /// <summary>
    /// The bench: its own look when the data has it (with the stand-in's cost and power and two front use nodes), else the stand-in's.
    /// </summary>
    static FcsRecord BenchRecord(GameDatabase game)
    {
        var standIn = Model(game, FcsRecordType.Building, StandInId, StandInName);
        var model = game.Find(Look) ?? standIn;

        var record = HusbandryData.New(Bench, FcsRecordType.Building, "Capsule Bench");
        HusbandryData.CopyFields(model, record);
        foreach (string list in model.ReferenceLists)
            record.References[list] = [.. model.GetReferences(list).Select(HusbandryData.Link)];

        if (model != standIn) WearOwnLook(standIn, record);

        record.References["functionality"] = [new FcsReference(Work, 0, 0, 0)];
        record.References["upgrades to"] = [];
        record.Strings["building category"] = HusbandryData.Category;
        record.Strings["building group"] = "";
        record.Strings["Description"] = ModText.Get(Text);
        record.Bools["creates player town"] = true;
        return record;
    }

    /// <summary>
    /// On its own look the bench keeps the stand-in's build cost and power draw, and its operator stands at one of its use nodes in front of it.
    /// </summary>
    static void WearOwnLook(GameRecord standIn, FcsRecord record)
    {
        record.References["construction"] = [.. standIn.GetReferences("construction").Select(HusbandryData.Link)];
        if (standIn.Ints.TryGetValue("power output", out int power)) record.Ints["power output"] = power;
        else record.Ints.Remove("power output");

        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2);
        foreach (var at in FrontNodes)
            record.Instances.Add(new FcsInstance { Id = $"usenode{record.Instances.Count + 1}", Target = UseNode, Position = at, Rotation = turn });
    }

    /// <summary>
    /// The game's record of a type by string id, else by name (the lowest id when several share it). Throws when it has neither.
    /// </summary>
    internal static GameRecord Model(GameDatabase game, FcsRecordType type, string id, string name) =>
        game.Find(id) is { } byId && byId.Type == type
            ? byId
            : game.OfType(type)
                .Where(r => r.Name == name)
                .OrderBy(r => r.StringId, StringComparer.Ordinal)
                .FirstOrDefault()
            ?? throw new InvalidOperationException($"The game data has no {type} '{name}' for the Beast Capsules.");
}
