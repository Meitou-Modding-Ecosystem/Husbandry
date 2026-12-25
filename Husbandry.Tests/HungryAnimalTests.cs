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
    /// An empty stomach below 2 makes an animal hungry, and with a stocked feeder near it is not free for its job, though still ready for it; a fed
    /// stomach, a hunger above 2 (2.45 too, just under the game's eating mark, where an animal that eats a little at a time hovers) or no food near
    /// leaves it free. Catches the jobs walking a hungry animal away from its
    /// food, or holding back one that does not eat or has nothing to eat (Matthew's Testers save 2026-11-30: the feeder empty, no lessons; the
    /// fetching Gorillo at 2.4 to 2.55 idling half the time).
    /// </summary>
    [Theory]
    [InlineData(1.5f, 0f, true, true)]
    [InlineData(1.5f, 0f, false, false)]
    [InlineData(2.8f, 0f, true, false)]
    [InlineData(1.5f, 0.5f, true, false)]
    [InlineData(2.45f, 0f, true, false)]
    public void Hunger_takes_an_animal_off_its_jobs_walks_while_food_is_near(float hunger, float fed, bool food, bool eats)
    {
        using var world = Empty();
        var pile = Pile(world);
        int slot = Hunter(world, pile, pile.Position + new Vector3(30, 0, 0));
        if (food) Feeders.Add(world, pile.Position + new Vector3(0, 0, 200));
        var cold = world.Characters.Cold(slot)!;
        cold.Medical!.Hunger = hunger;
        cold.Medical.Feed(fed);

        Assert.True(AnimalWork.Ready(world, slot, cold));
        Assert.Equal(eats, AnimalWork.Eats(world, cold, pile.Position));
        Assert.Equal(!eats, AnimalWork.Free(world, slot, cold));
    }

    /// <summary>
    /// Only a stocked, finished storage of the player's standing on its own within 300 m counts as food near: not an empty one, one inside another
    /// building (an animal's food finder skips it), another faction's or a far one. Catches a job giving way for food the animal cannot reach.
    /// </summary>
    [Theory]
    [InlineData(10, 0, null, 200f, true)]
    [InlineData(0, 0, null, 200f, false)]
    [InlineData(10, 0, "2-house-INGAME", 200f, false)]
    [InlineData(10, 3, null, 200f, false)]
    [InlineData(10, 0, null, AnimalWork.FoodReach + 100, false)]
    public void Only_a_stocked_feeder_of_the_players_nearby_is_food(int count, int owner, string? parent, float away, bool near)
    {
        using var world = Empty();
        var at = new Vector3(1000, 0, 1000);
        Feeders.Add(world, at + new Vector3(away, 0, 0), count, owner, parent);

        Assert.Equal(near, AnimalWork.FoodNear(world, at, world.Player.Faction));
    }

    /// <summary>
    /// A hunter whose rest is over sets out when fed and stays home when hungry with a stocked feeder by its pile. Catches a hungry hunter run off
    /// on a hunt, where no feeder is.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hungry_hunter_sets_out_on_no_hunt(bool hungry)
    {
        using var world = Empty();
        var pile = Pile(world);
        int slot = Hunter(world, pile, pile.Position + new Vector3(30, 0, 0));
        Feeders.Add(world, pile.Position + new Vector3(0, 0, 200));
        var hunting = Hunting();
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);
        if (hungry) world.Characters.Cold(slot)!.Medical!.Hunger = 1.5f;

        world.GameHours += Training.Hunting.CycleHours;
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);

        var walk = world.Characters.Cold(slot)!.OrderQueue.Front;
        if (hungry) Assert.Null(walk);
        else Assert.InRange(Flat(Assert.IsType<Meitou.Simulation.Player.OrderEntry>(walk).Point, pile.Position),
            Training.Hunting.MinRange(world, pile) - 1, Training.Hunting.Range(world, pile) + 1);
    }

    /// <summary>
    /// A hunter out on a run that gets hungry is walked back to its pile, a stocked feeder by it, at the next check. Catches it running on into the
    /// wild while it starves.
    /// </summary>
    [Fact]
    public void A_hunter_out_on_a_run_turns_back_when_hungry()
    {
        using var world = Empty();
        var pile = Pile(world);
        int slot = Hunter(world, pile, pile.Position + new Vector3(30, 0, 0));
        Feeders.Add(world, pile.Position + new Vector3(0, 0, 200));
        var hunting = Hunting();
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);
        world.GameHours += Training.Hunting.CycleHours;
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);
        var cold = world.Characters.Cold(slot)!;
        Assert.NotNull(cold.OrderQueue.Front);

        cold.Medical!.Hunger = 1.5f;
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);

        var walk = cold.OrderQueue.Front;
        Assert.NotNull(walk);
        Assert.InRange(Flat(walk.Point, pile.Position), 0, 1);
        Assert.Equal("Coming back", Assert.Single(hunting.Views).Doing);
    }

    /// <summary>
    /// A hunt goes just past the edge of the pile's outpost: at most its radius plus 30 m, at least half that; a pile in no outpost takes a new
    /// outpost's 125 m. Catches hunters running hundreds of metres out into the wild (Husbandry #190).
    /// </summary>
    [Theory]
    [InlineData(false, 1250f)]
    [InlineData(true, 2000f)]
    public void A_hunt_goes_just_past_the_outposts_edge(bool outpost, float radius)
    {
        using var world = Empty();
        var pile = Pile(world);
        if (outpost)
        {
            var town = world.Buildings.AddTown(pile.Position, 0);
            town.Override = radius;
            pile.Town = town.Number;
        }

        int slot = Hunter(world, pile, pile.Position + new Vector3(30, 0, 0));
        var hunting = Hunting();
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);
        world.GameHours += Training.Hunting.CycleHours;
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);

        Assert.Equal(radius + Training.Hunting.Margin, Training.Hunting.Range(world, pile));
        var walk = Assert.IsType<Meitou.Simulation.Player.OrderEntry>(world.Characters.Cold(slot)!.OrderQueue.Front);
        Assert.InRange(Flat(walk.Point, pile.Position), (radius + Training.Hunting.Margin) / 2 - 1, radius + Training.Hunting.Margin + 1);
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
    internal static Hunting Hunting() => new(new PopulationSystem(PopulationData.Create(new Meitou.Data.GameDatabase(), [])), _ => { });

    /// <summary>
    /// A world of dry open ground with nothing on it but movement, the player's faction 0.
    /// </summary>
    internal static World Empty()
    {
        var ground = new OpenGroundWalkability((_, _) => WorldWater.Height + 100);
        var world = new World(new WorldSettings { Seed = 5, Threads = 1, PublishSnapshots = false }, ground, [new MovementSystem(new PathService(ground, true))]);
        world.Player.Faction = 0;
        return world;
    }

    /// <summary>
    /// A finished Bone Pile of the player's at (1000, 0, 1000).
    /// </summary>
    internal static BuildSite Pile(World world)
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
    internal static int Hunter(World world, BuildSite pile, Vector3 at)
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
