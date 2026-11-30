using System.Numerics;
using AnimalBehaviors;
using Husbandry.Training;
using Meitou.Data.Gameplay.Ai;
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
/// An animal on a job it cannot do yet keeps the job and stands idle (docs/husbandry.md "Training", Husbandry #143): Fiefdom's town animals get a
/// job back each check, so taking it off made them loop on the refusal.
/// </summary>
public sealed class JobRefusalTests
{
    /// <summary>
    /// The skill the training tests use.
    /// </summary>
    static readonly ModSkill Skill = new("test.skill", "Beast: Test", SkillColumn.Sciences);

    /// <summary>
    /// The test skill's training job type.
    /// </summary>
    const TaskType TrainType = (TaskType)4510;

    /// <summary>
    /// A hunter below Hunt 10 keeps its Hunt job through checks, an hour mark among them, and is sent on no hunt. Catches the job coming off, which
    /// Fiefdom puts back at once.
    /// </summary>
    [Fact]
    public void An_untrained_hunter_keeps_its_job_and_stays_put()
    {
        using var world = Empty();
        var pile = Site(world, HusbandryData.BonePile);
        int slot = Animal(world, Training.Hunting.Type, pile, pile.Position + new Vector3(30, 0, 0));
        var hunting = new Hunting(new PopulationSystem(PopulationData.Create(new Meitou.Data.GameDatabase(), [])), _ => { });

        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, false);
        world.GameHours += Training.Hunting.CycleHours;
        hunting.Run(world, new AnimalSettings { Grazing = false }, Sexes.Purpose, true);

        var cold = world.Characters.Cold(slot)!;
        Assert.Contains(cold.Jobs, j => j.Type == Training.Hunting.Type);
        Assert.Null(cold.OrderQueue.Front);
        Assert.Empty(hunting.Views);
    }

    /// <summary>
    /// An animal whose race may not learn the skill keeps its training job and has no lesson. Catches the job coming off.
    /// </summary>
    [Fact]
    public void An_animal_that_cannot_learn_keeps_its_training_job()
    {
        using var world = Empty();
        var post = Site(world, HusbandryData.TrainingPost);
        int slot = Animal(world, TrainType, post, post.Position + new Vector3(30, 0, 0));

        var lessons = Run(world, Registry(AnimalSupport.Breeding), [], 1);

        Assert.Empty(lessons);
        Assert.Contains(world.Characters.Cold(slot)!.Jobs, j => j.Type == TrainType);
    }

    /// <summary>
    /// A second animal sent to a post that has one waits on the job and takes the post once the first leaves it. Catches the second animal's job
    /// coming off, so it never trains.
    /// </summary>
    [Fact]
    public void A_second_animal_at_a_post_waits_for_its_turn()
    {
        using var world = Empty();
        var post = Site(world, HusbandryData.TrainingPost);
        int first = Animal(world, TrainType, post, post.Position + new Vector3(30, 0, 0));
        int second = Animal(world, TrainType, post, post.Position + new Vector3(-30, 0, 0));
        var registry = Registry(AnimalSupport.All);
        var pupils = new Dictionary<string, CharacterId>();

        var before = Run(world, registry, pupils, 1);
        world.Characters.Cold(first)!.Jobs.Clear();
        var after = Run(world, registry, pupils, 1);

        Assert.Equal(first, Assert.Single(before).Animal.Slot);
        Assert.Contains(world.Characters.Cold(second)!.Jobs, j => j.Type == TrainType);
        Assert.Equal(second, Assert.Single(after).Animal.Slot);
    }

    /// <summary>
    /// One training check covering <paramref name="hours"/> game hours.
    /// </summary>
    static List<Lesson> Run(World world, AnimalRegistry registry, Dictionary<string, CharacterId> pupils, double hours) =>
        TrainingPost.Run(world, registry, new AnimalSettings(), Sexes.Purpose, hours, "", pupils, new Trainers(registry, () => ""));

    /// <summary>
    /// A registry whose every race has <paramref name="support"/>, training the test skill.
    /// </summary>
    static AnimalRegistry Registry(AnimalSupport support)
    {
        var registry = new AnimalRegistry(_ => support);
        registry.AddSkill("test", Skill, TrainType, null);
        return registry;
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
    /// A finished building of <paramref name="record"/> of the player's at (1000, 0, 1000).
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
    /// A player's animal with no skills, holding a <paramref name="type"/> job on <paramref name="site"/>, standing idle at <paramref name="at"/>.
    /// </summary>
    static int Animal(World world, TaskType type, BuildSite site, Vector3 at)
    {
        var cold = new CharacterCold
        {
            Name = "Black Gorillo", IsPlayer = true, Race = new RaceData { StringId = "12-gamedata.base", Name = "Gorillo" },
            Fighter = new Fighter(null) { IsAnimal = true }, Medical = new MedicalState([]), Stats = new CharacterStats(),
        };
        cold.Jobs.Add(new PermaJob(type, site.Id));
        var id = world.Characters.Spawn(new CharacterHot { Position = at }, cold, world.Tick);
        Assert.True(world.Characters.TryResolveNext(id, out int slot));
        return slot;
    }
}
