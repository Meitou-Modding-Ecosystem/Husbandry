using System.Numerics;
using AnimalBehaviors;
using Husbandry.Training;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace Husbandry.Tests;

/// <summary>
/// Hungry animals on their jobs and the Bone Pile hunters' cycle (docs/husbandry.md "Hunger", "Hunt"): a hungry animal is sent nowhere by its job,
/// so its food goals take it to a feeder, and a hunter is home at least twice a game day (Matthew's 2026-11-29 replay: both Black Gorillos starved).
/// </summary>
public sealed class HungryAnimalTests
{
    /// <summary>
    /// An empty stomach below the game's eating mark makes an animal hungry: not free for its job, though still ready for it; a fed stomach or a
    /// hunger above the mark does not. Catches the jobs walking a hungry animal away from its food, or holding back one that does not eat.
    /// </summary>
    [Theory]
    [InlineData(1.5f, 0f, true)]
    [InlineData(2.8f, 0f, false)]
    [InlineData(1.5f, 0.5f, false)]
    public void Hunger_takes_an_animal_off_its_jobs_walks(float hunger, float fed, bool hungry)
    {
        using var world = Empty();
        var pile = Pile(world);
        int slot = Hunter(world, pile, pile.Position + new Vector3(30, 0, 0));
        var cold = world.Characters.Cold(slot)!;
        cold.Medical!.Hunger = hunger;
        cold.Medical.Feed(fed);

        Assert.Equal(hungry, AnimalWork.Hungry(cold));
        Assert.True(AnimalWork.Ready(world, slot, cold));
        Assert.Equal(!hungry, AnimalWork.Free(world, slot, cold));
    }

    /// <summary>
    /// A hunter whose rest is over sets out when fed and stays home when hungry. Catches a hungry hunter run off on a hunt, where no feeder is.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hungry_hunter_sets_out_on_no_hunt(bool hungry)
    {
        using var world = Empty();
        var pile = Pile(world);
        int slot = Hunter(world, pile, pile.Position + new Vector3(30, 0, 0));
        var hunting = Hunting();
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose);
        if (hungry) world.Characters.Cold(slot)!.Medical!.Hunger = 1.5f;

        world.GameHours += Training.Hunting.CycleHours;
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose);

        var walk = world.Characters.Cold(slot)!.OrderQueue.Front;
        if (hungry) Assert.Null(walk);
        else Assert.InRange(Flat(Assert.IsType<Meitou.Simulation.Player.OrderEntry>(walk).Point, pile.Position), Training.Hunting.MinRange - 1,
            Training.Hunting.Range + 1);
    }

    /// <summary>
    /// A hunter out on a run that gets hungry is walked back to its pile at the next check. Catches it running on into the wild while it starves.
    /// </summary>
    [Fact]
    public void A_hunter_out_on_a_run_turns_back_when_hungry()
    {
        using var world = Empty();
        var pile = Pile(world);
        int slot = Hunter(world, pile, pile.Position + new Vector3(30, 0, 0));
        var hunting = Hunting();
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose);
        world.GameHours += Training.Hunting.CycleHours;
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose);
        var cold = world.Characters.Cold(slot)!;
        Assert.NotNull(cold.OrderQueue.Front);

        cold.Medical!.Hunger = 1.5f;
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose);

        var walk = cold.OrderQueue.Front;
        Assert.NotNull(walk);
        Assert.InRange(Flat(walk.Point, pile.Position), 0, 1);
        Assert.Equal("Coming back", Assert.Single(hunting.Views).Doing);
    }

    /// <summary>
    /// The longest hunt, the longest rest (at Hunt 10) and both legs at their limit, brings the hunter home within 12 game hours: twice a game day.
    /// Catches a cycle that keeps a hunter away from its pile, and the feeder by it, for most of a day.
    /// </summary>
    [Fact]
    public void A_hunter_is_home_at_least_twice_a_game_day()
    {
        using var world = Empty();
        var pile = Pile(world);
        int slot = Hunter(world, pile, pile.Position);
        var w = new Worker(slot, world.Characters.Cold(slot)!, pile, Training.Hunting.Type);

        Assert.True(Training.Hunting.RestHours(w) + 2 * Training.Hunting.LegHours <= 24.0 / 2);
    }

    /// <summary>
    /// The hunting job on an empty game (no meat record, so a hunt brings nothing back).
    /// </summary>
    static Hunting Hunting() => new(new PopulationSystem(PopulationData.Create(new Meitou.Data.GameDatabase(), [])), _ => { });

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
    /// A finished Bone Pile of the player's at (1000, 0, 1000).
    /// </summary>
    static BuildSite Pile(World world)
    {
        var site = new BuildSite
        {
            Id = "1-test-INGAME", Record = HusbandryData.BonePile, Position = new Vector3(1000, 0, 1000), Rotation = Quaternion.Identity, Owner = 0,
            Materials = [], Complete = true,
        };
        world.Buildings.Add(site);
        return site;
    }

    /// <summary>
    /// A player's animal with Hunt 10, holding the pile's Hunt job, standing idle at <paramref name="at"/>.
    /// </summary>
    static int Hunter(World world, BuildSite pile, Vector3 at)
    {
        var cold = new CharacterCold
        {
            Name = "Black Gorillo", IsPlayer = true, Race = new RaceData { StringId = "12-gamedata.base", Name = "Gorillo" },
            Fighter = new Fighter(null) { IsAnimal = true }, Medical = new MedicalState([]), Stats = new CharacterStats(),
        };
        AnimalSkills.Hunt.Set(cold.Stats, AnimalSkills.Unlocked);
        cold.Jobs.Add(new PermaJob(Training.Hunting.Type, pile.Id));
        var id = world.Characters.Spawn(new CharacterHot { Position = at }, cold, world.Tick);
        Assert.True(world.Characters.TryResolveNext(id, out int slot));
        return slot;
    }

    /// <summary>
    /// The distance on the ground between two points.
    /// </summary>
    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z));
}
