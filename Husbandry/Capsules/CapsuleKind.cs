namespace Husbandry.Capsules;

/// <summary>
/// A capsule made from the Beast Capsule (<see cref="CapsuleData.Variant"/>): its record id and name, its model's name in ItemModels (with
/// <c>_</c> for <c>-</c>) and block in ItemModels/ids.json, its icon's name, its capture chance and its tooltip text.
/// </summary>
public sealed record CapsuleKind(string Id, string Name, string Model, int Block, string IconName, float Chance, string Text)
{
    /// <summary>
    /// The mesh the structure import makes from its model.
    /// </summary>
    public string Mesh => $"husbandry_{Model}.mesh";

    /// <summary>
    /// The MATERIAL_SPECS_CLOTHING the structure import makes from its model: 950000 + 100 x its block.
    /// </summary>
    public string Material => $"{950000 + 100 * Block}-{HusbandryData.FileName}";

    /// <summary>
    /// Its inventory icon, made by tools/make-icons.py (RECOLOURED).
    /// </summary>
    public string Icon => $@".\mods\Husbandry\items\icons\husbandry-{IconName}.png";
}
