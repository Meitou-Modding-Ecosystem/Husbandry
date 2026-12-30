using GutenStructure.Localisation;
using Meitou.Modding;
using Meitou.Simulation;

namespace Husbandry.Capsules;

/// <summary>
/// The Capsule crafting and Beast capture settings' hold on the Capsule Bench (docs/husbandry.md "Settings"): while capsules are not made
/// (<see cref="HusbandrySettings.CraftsCapsules"/>) build mode refuses the bench, and a bench already built has its craft queue emptied at each
/// slow world, so it makes nothing. Its record stays in the build menu: the engine has no way for a mod to take a building out of it at run time,
/// and a server-wide setting changes while the game runs.
/// </summary>
public static class CapsuleCrafting
{
    /// <summary>
    /// Build mode's message for the bench while capsules are not made.
    /// </summary>
    public const string Off = "Beast Capsule crafting is turned off";

    /// <summary>
    /// The placement rule: refuses the Capsule Bench while <paramref name="crafts"/> is false (read on the host's thread at each ghost).
    /// </summary>
    public static PlacementRule Rule(Func<bool> crafts) => new() { Refuse = ask => Refusal(ask.Building.Id, crafts()) };

    /// <summary>
    /// The refusal for a building: <see cref="Off"/> for the Capsule Bench while capsules are not made, else none.
    /// </summary>
    public static string? Refusal(string building, bool crafts) => !crafts && building == BenchData.Bench ? ModText.Get(Off) : null;

    /// <summary>
    /// Empties every Capsule Bench's craft queue; the number of crafts dropped.
    /// </summary>
    public static int Stop(World world)
    {
        int dropped = 0;
        foreach (var machine in world.Machines.All)
        {
            if (machine.Data.Id != BenchData.Bench || machine.Craft is not { Queue.Count: > 0 } craft) continue;

            dropped += craft.Queue.Count;
            craft.Queue.Clear();
        }

        return dropped;
    }
}
