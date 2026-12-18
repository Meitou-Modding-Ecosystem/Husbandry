using Meitou.Simulation;
using Meitou.Simulation.Construction;

namespace Husbandry;

/// <summary>
/// Who plays (docs/husbandry.md "Multiplayer"): in a shared game every clan is a faction of its own (the engine's <c>PlayerRoster</c>), so "the
/// player's" building is one of any faction a human plays, and an animal works only at its own faction's buildings.
/// </summary>
public static class Played
{
    /// <summary>
    /// Whether a human plays <paramref name="faction"/>: the host's faction or any clan's.
    /// </summary>
    public static bool Faction(World world, int faction) =>
        faction >= 0 && (faction == world.Player.Faction || world.Players.Of(faction) is not null);

    /// <summary>
    /// Whether <paramref name="site"/> is finished and belongs to <paramref name="faction"/>, a faction a human plays.
    /// </summary>
    public static bool Owns(World world, BuildSite? site, int faction) =>
        site is { Complete: true } && site.Owner == faction && Faction(world, faction);

    /// <summary>
    /// The finished building <paramref name="id"/> when it belongs to <paramref name="faction"/>, a faction a human plays; else null.
    /// </summary>
    public static BuildSite? Site(World world, string? id, int faction) =>
        id is not null && world.Buildings.Find(id) is { } site && Owns(world, site, faction) ? site : null;
}
