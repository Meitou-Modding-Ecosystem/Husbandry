using GutenStructure.Localisation;
using Meitou.Data;
using Meitou.Data.Fcs;

namespace Husbandry.Capsules;

/// <summary>
/// The Beast Capsules' records (docs/husbandry.md "Beast Capsules", "Data file"): the empty capsule, an ITEM copied from a small game item (its
/// weight and other fields), wearing its own model from ItemModels/beast-capsule.glb when the import made it, with its own name, text, price, a
/// one-cell footprint, its own inventory icon and stacks of <see cref="EmptyStack"/>; and the filled capsule, a copy of it that never stacks, wears
/// a red-outlined icon and is never crafted.
/// </summary>
public static class CapsuleData
{
    /// <summary>
    /// The game items it is copied from, tried in order by name (the first the game has wins).
    /// </summary>
    static readonly string[] Models = ["Fertiliser", "Leather", "Hemp"];

    /// <summary>
    /// The mesh and MATERIAL_SPECS_CLOTHING the structure import makes from ItemModels/beast-capsule.glb: block 100 x n from 950000, n from
    /// ItemModels/ids.json; the mesh is named after the mod and the model.
    /// </summary>
    public const string Mesh = "husbandry_beast_capsule.mesh", Material = "950000-" + HusbandryData.FileName;

    /// <summary>
    /// Its price, in cats.
    /// </summary>
    public const int Price = 500;

    /// <summary>
    /// Its inventory icon, made by tools/make-icons.py from concept-art/beastcapsule-inventory.png; the game takes it by its bare name from its
    /// Icons group, which a mod's items/icons folder joins.
    /// </summary>
    public const string Icon = @".\mods\Husbandry\items\icons\husbandry-beastcapsule.png";

    /// <summary>
    /// The filled capsule's inventory icon: the empty one's picture with a bright red outline (tools/make-icons.py).
    /// </summary>
    public const string FilledIcon = @".\mods\Husbandry\items\icons\husbandry-beastcapsule-filled.png";

    /// <summary>
    /// How many empty capsules share an inventory stack (<c>stackable</c>).
    /// </summary>
    public const int EmptyStack = 5;

    /// <summary>
    /// The ITEM field that makes an item an empty capsule: its capture chance, 0 to 1 (docs/husbandry.md "Beast Capsules"). Any mod's ITEM with
    /// it catches beasts as the Beast Capsule does, at its own chance.
    /// </summary>
    public const string CaptureField = "husbandry capture chance";

    /// <summary>
    /// The Beast Capsule's capture chance: it fails 40% of the time.
    /// </summary>
    public const float CaptureChance = 0.6f;

    /// <summary>
    /// The Blue Beast Capsule: fails 20% of the time, made from an Iron Plate and an Electrical Component after Advanced Capture.
    /// </summary>
    public static readonly CapsuleKind Blue = new(HusbandryData.BlueCapsule, "Blue Beast Capsule", "blue_capsule", 1, "bluecapsule", 0.8f,
        "A capsule of blue lacquer over an iron shell, with a small charged coil in the seal. It holds a struggling beast far better than a"
        + " plain Beast Capsule. Throw it or use it as you would a Beast Capsule.");

    /// <summary>
    /// The Gold Beast Capsule: fails 5% of the time, made from a Steel Bar and an Electrical Component after Pre-Collapse Capture.
    /// </summary>
    public static readonly CapsuleKind Gold = new(HusbandryData.GoldCapsule, "Gold Beast Capsule", "gold_capsule", 2, "goldcapsule", 0.95f,
        "A capsule gilded over a steel shell, its seal worked from salvaged circuitry of the old world. Almost nothing breaks out of it. Throw it"
        + " or use it as you would a Beast Capsule.");

    /// <summary>
    /// The capsules made from the Beast Capsule, each at its own capture chance.
    /// </summary>
    public static readonly CapsuleKind[] Kinds = [Blue, Gold];

    /// <summary>
    /// Its text, shown as the tooltip hint.
    /// </summary>
    const string Text = "A lacquered capsule bound with cord. Right-click a knocked-out beast and choose Throw Beast Capsule, or right-click the"
        + " capsule in your inventory while standing next to the beast, to seal it inside. The filled capsule drops where the beast lay.";

    /// <summary>
    /// The line under an empty capsule's text that says how well it catches (docs/husbandry.md "Failed captures"), so the craft list and the
    /// tooltip tell the kinds apart.
    /// </summary>
    internal const string ChanceLine = "Catch chance on a wild beast: {1}%. Your own animals are always caught.";

    /// <summary>
    /// An empty capsule's description: its text, then <see cref="ChanceLine"/> at its capture chance.
    /// </summary>
    internal static string Description(string text, float chance) =>
        ModText.Get(text) + " " + ModText.Format(ChanceLine, (int)MathF.Round(chance * 100));

    /// <summary>
    /// The filled capsule's text, shown as the tooltip hint under the beast's lines.
    /// </summary>
    const string FilledText = "A Beast Capsule holding a beast, bound to it for good. Right-click it in your inventory to call the beast out at"
        + " your side, and again to call it back while it is within 30 m.";

    /// <summary>
    /// The capsule. Throws when the game has none of its models.
    /// </summary>
    public static FcsRecord Build(GameDatabase game)
    {
        var model = Models
            .Select(name => Model(game, name))
            .FirstOrDefault(m => m is not null)
            ?? throw new InvalidOperationException($"The game data has none of the ITEMs {string.Join(", ", Models)} for the Beast Capsule.");

        var record = HusbandryData.New(HusbandryData.Capsule, FcsRecordType.Item, "Beast Capsule");
        HusbandryData.CopyFields(model, record);
        foreach (string list in model.ReferenceLists) record.References[list] = [.. model.GetReferences(list).Select(HusbandryData.Link)];
        record.Strings["description"] = Description(Text, CaptureChance);
        record.Ints["value"] = Price;
        record.Ints["inventory footprint width"] = 1;
        record.Ints["inventory footprint height"] = 1;
        record.Ints["stackable"] = EmptyStack;
        record.Filenames["icon"] = Icon;
        record.Bools["auto icon image"] = false;
        record.Floats[CaptureField] = CaptureChance;
        if (game.Find(Material) is not null) WearOwnModel(record, Mesh, Material);
        return record;
    }

    /// <summary>
    /// A capsule kind made from the empty one (<see cref="Build"/>, before its recipe is added): its own id, name, text, capture chance and
    /// inventory icon, and its own model from ItemModels when the import made it (else the Beast Capsule's look). Its recipe is
    /// <see cref="BenchData.AddKindRecipe"/>.
    /// </summary>
    public static FcsRecord Variant(GameDatabase game, FcsRecord empty, CapsuleKind kind)
    {
        var record = Copy(empty, kind.Id, kind.Name);
        record.Strings["description"] = Description(kind.Text, kind.Chance);
        record.Floats[CaptureField] = kind.Chance;
        record.Filenames["icon"] = kind.Icon;
        if (game.Find(kind.Material) is not null) WearOwnModel(record, kind.Mesh, kind.Material);
        return record;
    }

    /// <summary>
    /// The filled capsule, made from the empty one (<see cref="Build"/>, before its recipe is added): its own id, name and text, one to a stack,
    /// the red-outlined icon and no recipe.
    /// </summary>
    public static FcsRecord Filled(FcsRecord empty)
    {
        var record = Copy(empty, HusbandryData.FilledCapsule, "Filled Beast Capsule");
        record.Strings["description"] = ModText.Get(FilledText);
        record.Ints["stackable"] = 1;
        record.Filenames["icon"] = FilledIcon;
        record.References.Remove("ingredients");
        record.Ints.Remove("production time");
        record.Floats.Remove("profitability");
        record.Floats.Remove(CaptureField);
        return record;
    }

    /// <summary>
    /// Every empty capsule item's capture chance by record id: each ITEM with <see cref="CaptureField"/>, clamped to 0..1, and the Beast Capsule
    /// at <see cref="CaptureChance"/> when the data lacks its field.
    /// </summary>
    public static Dictionary<string, float> Chances(GameDatabase game)
    {
        var chances = game.OfType(FcsRecordType.Item)
            .Where(r => r.Floats.ContainsKey(CaptureField))
            .ToDictionary(r => r.StringId, r => Math.Clamp(r.GetFloat(CaptureField), 0, 1), StringComparer.Ordinal);
        chances.TryAdd(HusbandryData.Capsule, CaptureChance);
        return chances;
    }

    /// <summary>
    /// A copy of a capsule record under another id and name: every field and link.
    /// </summary>
    static FcsRecord Copy(FcsRecord from, string id, string name)
    {
        var record = HusbandryData.New(id, FcsRecordType.Item, name);
        foreach (var (key, value) in from.Bools) record.Bools[key] = value;
        foreach (var (key, value) in from.Floats) record.Floats[key] = value;
        foreach (var (key, value) in from.Ints) record.Ints[key] = value;
        foreach (var (key, value) in from.Strings) record.Strings[key] = value;
        foreach (var (key, value) in from.Filenames) record.Filenames[key] = value;
        foreach (var (key, value) in from.Vector3S) record.Vector3S[key] = value;
        foreach (var (key, value) in from.Vector4S) record.Vector4S[key] = value;
        foreach (var (list, links) in from.References) record.References[list] = [.. links];
        return record;
    }

    /// <summary>
    /// Points a capsule at its own mesh and material, in place of its stand-in's look (an item's own texture map would win over its material).
    /// </summary>
    static void WearOwnModel(FcsRecord record, string mesh, string material)
    {
        record.Filenames["mesh"] = mesh;
        record.Filenames["ground mesh"] = mesh;
        record.Filenames["texture map"] = "";
        record.Filenames["normal map"] = "";
        record.References["material"] = [new FcsReference(material, 0, 0, 0)];
    }

    /// <summary>
    /// The game's item of a name (the lowest id when several share it), or null.
    /// </summary>
    static GameRecord? Model(GameDatabase game, string name) =>
        game.OfType(FcsRecordType.Item)
            .Where(r => r.Name == name)
            .OrderBy(r => r.StringId, StringComparer.Ordinal)
            .FirstOrDefault();
}
