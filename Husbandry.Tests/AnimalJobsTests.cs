using System.Numerics;
using AnimalBehaviors;
using Husbandry.Training;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Production;

namespace Husbandry.Tests;

/// <summary>
/// The animals' jobs as job tasks (<see cref="AnimalJobs"/>): an idle animal on its Training Post or Bone Pile job stands on that job's task, so the
/// HUD's Goal line can name the job (Matthew's play-test 2026-11-29: the training Gorillo and the Bone Pile hunter read Aimless).
/// </summary>
public sealed class AnimalJobsTests
{
    /// <summary>
    /// An animal holding a hunting job on the player's finished Bone Pile can run it, stands on its task once started, and then runs it. Catches the
    /// animal never taking its job's task, so the Goal line keeps reading Aimless.
    /// </summary>
    [Fact]
    public void An_animal_on_its_job_stands_on_the_jobs_task()
    {
        using var world = Empty();
        var pile = Building(world, HusbandryData.BonePile, owner: 0, complete: true);
        int slot = Animal(world, Hunting.Type, pile, animal: true);
        var jobs = new AnimalJobs();

        var before = jobs.CanRun(world, slot, 0);
        jobs.Start(world, slot, 0);
        var after = jobs.CanRun(world, slot, 0);

        Assert.True(before.Can);
        Assert.False(before.Running);
        var run = world.Characters.Cold(slot)!.Running;
        Assert.NotNull(run);
        Assert.Equal((TaskSource.Job, Hunting.Type, CharacterTask.Idle, 0, pile.Id), (run.Source, run.Row, run.Task, run.Job, run.Site));
        Assert.True(after.Running);
    }

    /// <summary>
    /// A job on an unfinished building, on another faction's, or held by a person is no animal job to run. Catches an animal standing on a job it
    /// cannot work, or the animals' contributor taking over a person's job.
    /// </summary>
    [Theory]
    [InlineData(0, false, true)]
    [InlineData(3, true, true)]
    [InlineData(0, true, false)]
    public void Only_an_animal_on_the_players_finished_building_runs_it(int owner, bool complete, bool animal)
    {
        using var world = Empty();
        var pile = Building(world, HusbandryData.BonePile, owner, complete);
        int slot = Animal(world, Hunting.Type, pile, animal);

        Assert.False(new AnimalJobs().CanRun(world, slot, 0).Can);
    }

    /// <summary>
    /// Husbandry registers its own animal jobs with the chooser, not a dependent's training type (that mod's claim, which would make the whole
    /// registration throw). Catches the trainers' job dropping with it when a dependent adds a skill.
    /// </summary>
    [Fact]
    public void Only_Husbandrys_own_animal_jobs_are_registered()
    {
        var registry = new AnimalRegistry(_ => (AnimalSupport)~0);
        registry.AddSkill(HusbandryMod.Id, new ModSkill("own.skill", "Beast: Own", SkillColumn.Sciences), (TaskType)4511, null);
        registry.AddSkill("other.mod", new ModSkill("other.skill", "Beast: Other", SkillColumn.Sciences), (TaskType)4610, null);

        var types = HusbandrySystem.AnimalJobTypes(registry).ToList();

        Assert.Contains(Hunting.Type, types);
        Assert.Contains(Fetching.Type, types);
        Assert.Contains(Guarding.Type, types);
        Assert.Contains((TaskType)4511, types);
        Assert.DoesNotContain((TaskType)4610, types);
    }

    /// <summary>
    /// A world of dry open ground with nothing on it, the player's faction 0.
    /// </summary>
    static World Empty()
    {
        var ground = new OpenGroundWalkability((_, _) => WorldWater.Height + 100);
        var world = new World(new WorldSettings { Seed = 5, Threads = 1, PublishSnapshots = false }, ground);
        world.Player.Faction = 0;
        return world;
    }

    /// <summary>
    /// A building of <paramref name="record"/> at (1000, 0, 1000).
    /// </summary>
    static BuildSite Building(World world, string record, int owner, bool complete)
    {
        var site = new BuildSite
        {
            Id = "1-test-INGAME", Record = record, Position = new Vector3(1000, 0, 1000), Rotation = Quaternion.Identity, Owner = owner,
            Materials = [], Complete = complete,
        };
        world.Buildings.Add(site);
        return site;
    }

    /// <summary>
    /// A player's character (an animal or a person) holding a <paramref name="type"/> job on <paramref name="site"/>, standing idle by it.
    /// </summary>
    static int Animal(World world, TaskType type, BuildSite site, bool animal)
    {
        var cold = new CharacterCold
        {
            Name = "Black Gorillo", IsPlayer = true, Race = new RaceData { StringId = "12-gamedata.base", Name = "Gorillo" },
            Fighter = new Fighter(null) { IsAnimal = animal }, Medical = new MedicalState([]), Stats = new CharacterStats(),
        };
        cold.Jobs.Add(new PermaJob(type, site.Id));
        var id = world.Characters.Spawn(new CharacterHot { Position = site.Position + new Vector3(30, 0, 0) }, cold, world.Tick);
        Assert.True(world.Characters.TryResolveNext(id, out int slot));
        return slot;
    }
}
