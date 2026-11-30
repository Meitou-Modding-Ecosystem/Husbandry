using System.Numerics;
using System.Reflection;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using Meitou.Data.Gameplay.Construction;

namespace Husbandry.Tests;

/// <summary>
/// Animal Feeders for the tests: a finished storage building with its machine.
/// </summary>
static class Feeders
{
    /// <summary>
    /// The engine's machine registry's own add (internal: a game registers machines from its buildings' records, which these empty worlds have none
    /// of).
    /// </summary>
    static readonly MethodInfo AddMachine =
        typeof(MachineRegistry).GetMethod("Add", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(Machine)])!;

    /// <summary>
    /// A finished feeder at <paramref name="at"/> of <paramref name="owner"/>, holding <paramref name="count"/> raw meat (item function 15), inside
    /// the building <paramref name="parent"/> when one is given.
    /// </summary>
    public static BuildSite Add(World world, Vector3 at, int count = 10, int owner = 0, string? parent = null)
    {
        var site = new BuildSite
        {
            Id = $"{world.Buildings.All.Count + 100}-feeder-INGAME", Record = "64596-rebirth.mod", Position = at, Rotation = Quaternion.Identity,
            Owner = owner, Materials = [], Complete = true, Parent = parent,
        };
        world.Buildings.Add(site);
        var store = new Inventory();
        if (count > 0) store.Items.Add(new ItemInstance { Record = "raw-meat", ItemFunction = FeedSystem.RawFoodFunction, Quantity = count });
        var machine = new Machine { Site = site.Id, Data = new MachineData { Id = "feeder", Name = "Animal Feeder" }, Position = at, Storage = store };
        Register(world, machine);
        return site;
    }

    /// <summary>
    /// Adds a machine to the world's registry.
    /// </summary>
    public static void Register(World world, Machine machine) => AddMachine.Invoke(world.Machines, [machine]);
}
