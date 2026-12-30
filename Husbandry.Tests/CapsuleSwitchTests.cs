using System.Numerics;
using System.Reflection;
using AnimalBehaviors;
using Husbandry.Capsules;
using Husbandry.Network;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Construction;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;

namespace Husbandry.Tests;

/// <summary>
/// The Capsule crafting and Beast capture settings (docs/husbandry.md "Settings"): off, capture stops catching, throwing and calling back but
/// still lets a beast out; crafting off (or capture off) refuses the Capsule Bench in build mode and empties a built bench's queue; both are
/// server-wide where the engine can.
/// </summary>
public sealed class CapsuleSwitchTests
{
    /// <summary>
    /// A world with nothing in it.
    /// </summary>
    static World Empty()
    {
        var world = new World(new WorldSettings { Seed = 5, Threads = 1, PublishSnapshots = false }, new OpenGroundWalkability((_, _) => 0), []);
        world.Player.Faction = 0;
        return world;
    }

    /// <summary>
    /// A capsule system whose every race supports everything.
    /// </summary>
    static CapsuleSystem Capsules() => new(null, new Sexes(), new AnimalRegistry(_ => (AnimalSupport)~0), _ => { });

    /// <summary>
    /// A character of the player's at <paramref name="at"/>: a Gorillo when <paramref name="animal"/>, else a person holding an empty capsule.
    /// </summary>
    static CharacterId Spawn(World world, Vector3 at, bool animal)
    {
        var cold = new CharacterCold
        {
            Name = animal ? "Grumble" : "Tamer",
            IsPlayer = true,
            Race = new RaceData { StringId = animal ? "12-gamedata.base" : "17-gamedata.base", Name = animal ? "Gorillo" : "Greenlander" },
            Fighter = animal ? new Fighter(null) { IsAnimal = true } : null,
            Medical = new MedicalState([]),
        };
        if (!animal)
        {
            cold.Inventory = new Inventory();
            cold.Inventory.Items.Add(new ItemInstance { Record = HusbandryData.Capsule });
        }

        return world.Characters.Spawn(new CharacterHot { Position = at }, cold, world.Tick);
    }

    /// <summary>
    /// A character's cold half.
    /// </summary>
    static CharacterCold Cold(World world, CharacterId id)
    {
        Assert.True(world.Characters.TryResolveNext(id, out int slot));
        return world.Characters.Cold(slot)!;
    }

    /// <summary>
    /// With capture off no beast is catchable, the throw row offers none, and a throw chosen anyway is not taken. Catches beasts still being
    /// caught on a server that turned capture off.
    /// </summary>
    [Fact]
    public void With_capture_off_nothing_is_caught_or_thrown_at()
    {
        using var world = Empty();
        var capsules = Capsules();
        var throws = new CapsuleThrows(capsules, null);
        var beast = Spawn(world, new Vector3(1000, 0, 1000), animal: true);
        var tamer = Spawn(world, new Vector3(1100, 0, 1000), animal: false);
        Assert.True(capsules.Catchable(Cold(world, beast)));

        capsules.CaptureOn = false;
        throws.Run(world);
        throws.Take(world, new ThrowCapsuleCommand([tamer], beast) { Tick = world.Tick });
        throws.Run(world);

        Assert.False(capsules.Catchable(Cold(world, beast)));
        Assert.False(throws.Catchable(beast));
        Assert.False(throws.Busy(tamer));
    }

    /// <summary>
    /// A throw under way when capture is turned off ends without a catch. Catches a throw chosen just before the switch still catching.
    /// </summary>
    [Fact]
    public void A_throw_under_way_ends_when_capture_is_turned_off()
    {
        using var world = Empty();
        var capsules = Capsules();
        var throws = new CapsuleThrows(capsules, null);
        var beast = Spawn(world, new Vector3(1000, 0, 1000), animal: true);
        var tamer = Spawn(world, new Vector3(3000, 0, 1000), animal: false);

        throws.Take(world, new ThrowCapsuleCommand([tamer], beast) { Tick = world.Tick });
        throws.Run(world);
        Assert.True(throws.Busy(tamer));

        capsules.CaptureOn = false;
        throws.Run(world);

        Assert.False(throws.Busy(tamer));
        Assert.True(world.Characters.IsAlive(beast));
    }

    /// <summary>
    /// Capsules are made only with both crafting and capture on. Catches the bench staying buildable when capture alone is off.
    /// </summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    public void Capsules_are_made_only_with_crafting_and_capture_on(bool crafting, bool capture, bool made) =>
        Assert.Equal(made, new HusbandrySettings { CapsuleCrafting = crafting, Capture = capture }.CraftsCapsules);

    /// <summary>
    /// Build mode refuses the Capsule Bench only while capsules are not made, and never another building. Catches the bench staying buildable, or
    /// the rule refusing every building.
    /// </summary>
    [Fact]
    public void Build_mode_refuses_only_the_capsule_bench_while_capsules_are_not_made()
    {
        Assert.Equal(CapsuleCrafting.Off, CapsuleCrafting.Refusal(BenchData.Bench, crafts: false));
        Assert.Null(CapsuleCrafting.Refusal(BenchData.Bench, crafts: true));
        Assert.Null(CapsuleCrafting.Refusal(HusbandryData.TrainingPost, crafts: false));

        bool crafts = false;
        var rule = CapsuleCrafting.Rule(() => crafts);
        var ask = new PlacementAsk(new BuildingBuildData { Id = BenchData.Bench, Name = "Capsule Bench" }, Vector3.Zero, 0, null, 0, false);
        Assert.NotNull(rule.Refuse!(ask));
        crafts = true;
        Assert.Null(rule.Refuse!(ask));
    }

    /// <summary>
    /// Stopping empties every Capsule Bench's queue and leaves other benches' alone. Catches a bench built before the switch going on making
    /// capsules.
    /// </summary>
    [Fact]
    public void Stopping_empties_capsule_bench_queues_only()
    {
        using var world = Empty();
        var capsuleBench = Bench(BenchData.Bench, "capsule-bench");
        var other = Bench("other", "other-bench");
        Feeders.Register(world, capsuleBench);
        Feeders.Register(world, other);

        Assert.Equal(2, CapsuleCrafting.Stop(world));

        Assert.Empty(capsuleBench.Craft!.Queue);
        Assert.Equal(2, other.Craft!.Queue.Count);
    }

    /// <summary>
    /// A bench of <paramref name="record"/> with two capsules queued.
    /// </summary>
    static Machine Bench(string record, string site)
    {
        var recipe = new CraftRecipe(new CraftOption(CraftKind.Item, HusbandryData.Capsule, null, 0, 1), "Beast Capsule", 4, [], 0);
        var craft = new CraftState();
        craft.Queue.Add(new CraftJob(recipe));
        craft.Queue.Add(new CraftJob(recipe));
        return new Machine { Site = site, Data = new MachineData { Id = record, Name = "Bench" }, Craft = craft, Storage = new Inventory() };
    }

    /// <summary>
    /// A settings group of a game with <c>MakeServerWide</c>, recording the keys it is given.
    /// </summary>
    sealed class NewGroup
    {
        public List<string> Shared { get; } = [];

        public void MakeServerWide(params string[] keys) => Shared.AddRange(keys);
    }

    /// <summary>
    /// Both capsule switches are server-wide on a game that can, and an older game is left alone. Catches a player on a server building benches
    /// the admin turned off, or the mod failing to load on an older game.
    /// </summary>
    [Fact]
    public void The_capsule_switches_are_server_wide_where_the_game_can()
    {
        var group = new NewGroup();

        Assert.True(ServerSettings.Share(group));
        Assert.Equal([nameof(HusbandrySettings.CapsuleCrafting), nameof(HusbandrySettings.Capture)], group.Shared);
        Assert.False(ServerSettings.Share(new object()));
        Assert.All(ServerSettings.Keys, key => Assert.NotNull(typeof(HusbandrySettings).GetProperty(key)!.GetCustomAttribute<SettingAttribute>()));
    }
}
