using System.Numerics;
using AnimalBehaviors;
using Husbandry.Training;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace Husbandry.Tests;

/// <summary>
/// The animals' jobs are work round the base (docs/husbandry.md "Working"): an animal works Guard, Hunt or Fetch only while its jobs switch is on
/// and it stands on no other job of its list; otherwise it is released and does the rest of its list (Husbandry #183).
/// </summary>
public sealed class JobsSwitchTests
{
    /// <summary>
    /// A guard at its Pet Station guards (and learns Guard by the hour) with its jobs on and not with them off. Catches a guard still guarding with
    /// its jobs off.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_guard_guards_only_with_its_jobs_on(bool jobs)
    {
        using var world = Empty();
        var station = Site(world, HusbandryData.PetStation);
        int slot = Animal(world, Guarding.Type, station.Id, station.Position);
        var cold = world.Characters.Cold(slot)!;
        AnimalSkills.Guard.Set(cold.Stats!, AnimalSkills.Unlocked);
        if (!jobs) cold.Orders &= ~CharacterOrders.Jobs;

        Guarding.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, 1);

        Assert.Equal(jobs, AnimalSkills.Level(cold, AnimalSkills.Guard) > AnimalSkills.Unlocked);
    }

    /// <summary>
    /// A hunter out on a run whose jobs are switched off stops at once: its hunt's walk ends and it leaves the pile's panel. With its jobs on it
    /// runs on. Catches a released hunter walking on into the wild instead of following its squad.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_hunter_out_on_a_run_stops_when_its_jobs_go_off(bool jobs)
    {
        using var world = Empty();
        var pile = Site(world, HusbandryData.BonePile);
        var (hunting, cold) = OutHunting(world, pile);
        if (!jobs) cold.Orders &= ~CharacterOrders.Jobs;

        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);

        Assert.Equal(jobs, cold.OrderQueue.Front is not null);
        Assert.Equal(jobs ? 1 : 0, hunting.Views.Count);
    }

    /// <summary>
    /// A release leaves a move of the player's alone: only the job's own walk ends. Catches a release cancelling the player's order.
    /// </summary>
    [Fact]
    public void A_release_leaves_the_players_move_alone()
    {
        using var world = Empty();
        var pile = Site(world, HusbandryData.BonePile);
        var (hunting, cold) = OutHunting(world, pile);
        int slot = Slot(world, cold);
        var there = pile.Position + new Vector3(-400, 0, 0);
        world.GiveOrder(world.Characters.IdOf(slot), TaskType.MoveCusOrdered, point: there);
        cold.Orders &= ~CharacterOrders.Jobs;

        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);

        var move = Assert.Single(cold.OrderQueue);
        Assert.InRange(Flat(move.Point, there), 0, 1);
    }

    /// <summary>
    /// An animal running a Staying close job higher in its list (the bodyguard's follow) is not on its Guard job, and the follow is left running.
    /// Catches a job's pen pulling a following animal back to its station.
    /// </summary>
    [Fact]
    public void An_animal_following_on_another_job_is_released_from_its_job()
    {
        using var world = Empty();
        var station = Site(world, HusbandryData.PetStation);
        int slot = Animal(world, Guarding.Type, station.Id, station.Position + new Vector3(500, 0, 0));
        var cold = world.Characters.Cold(slot)!;
        var leader = new CharacterId(1, 0);
        cold.Jobs.Insert(0, PermaJob.OfCharacter(TaskType.Unnamed289, leader));
        var follow = new RunningTask(CharacterTask.Idle, TaskType.Unnamed289, TaskSource.Job, 0, leader, null, 0);
        cold.Running = follow;

        Assert.Empty(AnimalWork.Holders(world, Guarding.Types));
        Assert.Same(follow, cold.Running);
        Assert.Null(cold.OrderQueue.Front);
    }

    /// <summary>
    /// A Hunt 10 hunter at the pile, one check, then a cycle later out on its first run (holding the hunt's walk).
    /// </summary>
    static (Hunting Hunting, CharacterCold Cold) OutHunting(World world, BuildSite pile)
    {
        int slot = Animal(world, Hunting.Type, pile.Id, pile.Position + new Vector3(30, 0, 0));
        var cold = world.Characters.Cold(slot)!;
        AnimalSkills.Hunt.Set(cold.Stats!, AnimalSkills.Unlocked);
        var hunting = new Hunting(new PopulationSystem(PopulationData.Create(new Meitou.Data.GameDatabase(), [])), _ => { });
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);
        world.GameHours += Hunting.CycleHours;
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);
        Assert.NotNull(cold.OrderQueue.Front);
        return (hunting, cold);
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
    /// A finished building of the player's of <paramref name="record"/> at (1000, 0, 1000).
    /// </summary>
    static BuildSite Site(World world, string record)
    {
        var site = new BuildSite
        {
            Id = "1-test-INGAME", Record = record, Position = new Vector3(1000, 0, 1000), Rotation = Quaternion.Identity, Owner = 0, Materials = [],
            Complete = true,
        };
        world.Buildings.Add(site);
        return site;
    }

    /// <summary>
    /// A player's animal holding a job of <paramref name="type"/> on the building, standing idle at <paramref name="at"/>; its slot.
    /// </summary>
    static int Animal(World world, TaskType type, string site, Vector3 at)
    {
        var cold = new CharacterCold
        {
            Name = "Black Gorillo", IsPlayer = true, Race = new RaceData { StringId = "12-gamedata.base", Name = "Gorillo" },
            Fighter = new Fighter(null) { IsAnimal = true }, Medical = new MedicalState([]), Stats = new CharacterStats(),
        };
        cold.Jobs.Add(new PermaJob(type, site));
        var id = world.Characters.Spawn(new CharacterHot { Position = at }, cold, world.Tick);
        Assert.True(world.Characters.TryResolveNext(id, out int slot));
        return slot;
    }

    /// <summary>
    /// The character's slot.
    /// </summary>
    static int Slot(World world, CharacterCold cold)
    {
        for (int s = 0; s < world.Characters.HighWater; s++)
        {
            if (ReferenceEquals(world.Characters.Cold(s), cold)) return s;
        }

        throw new InvalidOperationException("not in the world");
    }

    /// <summary>
    /// The distance on the ground between two points.
    /// </summary>
    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z));
}
