using System.Numerics;
using Husbandry.Training;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace Husbandry.Tests;

/// <summary>
/// The Fetch job (docs/husbandry.md "Fetch"): an animal with a pack carries a machine's output into its storage.
/// </summary>
public sealed class FetchingTests
{
    /// <summary>
    /// The crop the source machine makes.
    /// </summary>
    const string Crop = "riceweed-t";

    /// <summary>
    /// A fetcher by a machine with 5 of a crop takes all 5 into its pack and the machine's output drops to 0. Catches the take counting nothing
    /// moved when every unit fits (the engine places the made item itself, its quantity unchanged): the output never fell, the goods were
    /// duplicated and "Pack full" floated after one unit (Matthew's Testers save 2026-11-30).
    /// </summary>
    [Fact]
    public void A_fetcher_takes_the_whole_output_into_its_pack()
    {
        using var world = Empty();
        var store = AddMachine(world, "store", new Vector3(1000, 0, 1000), new MachineData
        {
            Id = "store", Name = "Store", HasInventory = true, Function = MachineData.GeneralStorageFunction,
        });
        var source = AddMachine(world, "farm", new Vector3(1400, 0, 1000), new MachineData { Id = "farm", Name = "Farm" });
        source.Output!.Count = 5;
        int slot = Fetcher(world, store.Site, source.Position + new Vector3(20, 0, 0));
        var fetching = new Fetching(new PopulationSystem(PopulationData.Create(Database(), [])));

        fetching.Run(world, false);

        var pack = world.Characters.Cold(slot)!.Inventory!.Backpack!.Contents!;
        Assert.Equal(5, pack.All().Where(i => i.Record == Crop).Sum(i => i.Quantity));
        Assert.Equal(0, source.Output.Count);
    }

    /// <summary>
    /// A fetcher on its way to a machine that dies, or has the job taken off, leaves the walks table. Catches a table, in the state hash, that grows
    /// with every fetcher that ever died or left the job on a walk.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_fetcher_that_leaves_the_job_or_dies_leaves_the_walks(bool dies)
    {
        using var world = Empty();
        var store = AddMachine(world, "store", new Vector3(1000, 0, 1000), new MachineData
        {
            Id = "store", Name = "Store", HasInventory = true, Function = MachineData.GeneralStorageFunction,
        });
        var source = AddMachine(world, "farm", new Vector3(1400, 0, 1000), new MachineData { Id = "farm", Name = "Farm" });
        source.Output!.Count = 5;
        int slot = Fetcher(world, store.Site, store.Position);
        var fetching = new Fetching(new PopulationSystem(PopulationData.Create(Database(), [])));
        fetching.Run(world, false);
        Assert.NotEqual(Hash(Fresh()), Hash(fetching));

        var cold = world.Characters.Cold(slot)!;
        if (dies) cold.DiedTick = world.Tick;
        else cold.Jobs.Clear();
        fetching.Run(world, false);

        Assert.Equal(Hash(Fresh()), Hash(fetching));
    }

    /// <summary>
    /// A fetching job with no walks.
    /// </summary>
    static Fetching Fresh() => new(new PopulationSystem(PopulationData.Create(Database(), [])));

    /// <summary>
    /// The walks' state hash.
    /// </summary>
    static ulong Hash(Fetching fetching)
    {
        var hasher = new StateHasher();
        fetching.Hash(ref hasher);
        return hasher.Value;
    }

    /// <summary>
    /// A game database with the crop item.
    /// </summary>
    static GameDatabase Database()
    {
        var crop = new FcsRecord { StringId = Crop, Flags = 0x10, Name = "Riceweed", RecordType = FcsRecordType.Item };
        crop.Floats["weight kg"] = 1;
        var file = new FcsFile();
        file.Records.Add(crop);
        var db = new GameDatabase();
        db.Apply(file, "test.mod");
        return db;
    }

    /// <summary>
    /// A world of dry open ground with nothing on it but movement, the player's faction 0.
    /// </summary>
    static World Empty()
    {
        var ground = new OpenGroundWalkability((_, _) => WorldWater.Height + 100);
        var world = new World(new WorldSettings { Seed = 5, Threads = 1, PublishSnapshots = false }, ground, [new MovementSystem(new PathService(ground, true))]);
        world.Player.Faction = 0;
        return world;
    }

    /// <summary>
    /// A finished building of the player's at <paramref name="at"/> with its machine (a storage, or one making up to 20 of the crop).
    /// </summary>
    static Machine AddMachine(World world, string id, Vector3 at, MachineData data)
    {
        var site = new BuildSite
        {
            Id = $"{world.Buildings.All.Count + 1}-{id}-INGAME", Record = id, Position = at, Rotation = Quaternion.Identity, Owner = 0, Materials = [],
            Complete = true,
        };
        world.Buildings.Add(site);
        var machine = new Machine
        {
            Site = site.Id, Data = data, Position = at, Storage = data.IsStorage ? new Inventory() : null,
            Output = data.IsStorage ? null : new OutputSlot(new RecipeOutput(Crop, 20)),
        };
        Feeders.Register(world, machine);
        return machine;
    }

    /// <summary>
    /// A player's animal with Fetch 10 and an empty 6 x 4 pack, holding the Fetch job on <paramref name="store"/>, standing idle at
    /// <paramref name="at"/>.
    /// </summary>
    static int Fetcher(World world, string store, Vector3 at)
    {
        var cold = new CharacterCold
        {
            Name = "Black Gorillo", IsPlayer = true, Race = new RaceData { StringId = "12-gamedata.base", Name = "Gorillo" },
            Fighter = new Fighter(null) { IsAnimal = true }, Medical = new MedicalState([]), Stats = new CharacterStats(), Inventory = new Inventory(),
        };
        cold.Inventory.Items.Add(new ItemInstance { Record = "pack", Section = "backpack_attach", Contents = new Inventory(6, 4) });
        AnimalSkills.Fetch.Set(cold.Stats, AnimalSkills.Unlocked);
        cold.Jobs.Add(new PermaJob(Fetching.Type, store));
        var id = world.Characters.Spawn(new CharacterHot { Position = at }, cold, world.Tick);
        Assert.True(world.Characters.TryResolveNext(id, out int slot));
        return slot;
    }
}
