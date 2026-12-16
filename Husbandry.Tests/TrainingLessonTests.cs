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
using Meitou.Simulation.Factions;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation.Production;

namespace Husbandry.Tests;

/// <summary>
/// A lesson at the Training Post (docs/husbandry.md "Training"): the trainer and the animal stand within 5 m of the post, facing each other, and
/// the animal learns only while both are there (Matthew's play-test 2026-11-28: Beetle trained Black Gorillo from across the pen).
/// </summary>
[Collection("Training skill registration")]
public sealed class TrainingLessonTests
{
    /// <summary>
    /// The skill the tests train.
    /// </summary>
    static readonly ModSkill Skill = new("test.skill", "Beast: Test", SkillColumn.Sciences);

    /// <summary>
    /// The test skill's training job type.
    /// </summary>
    const TaskType TrainType = (TaskType)4510;

    /// <summary>
    /// The trainer's and the animal's spots stand within 5 m of the post, apart from each other, and turn with the post. Catches the pair standing
    /// on one spot, or a spot out of the lesson's reach.
    /// </summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(MathF.PI / 2)]
    public void The_spots_stand_within_the_lesson_reach_of_the_post(float turn)
    {
        using var world = Empty();
        var post = Post(world, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn));

        var trainer = Trainers.TrainerSpot(world, post);
        var pupil = Trainers.PupilSpot(world, post);

        Assert.InRange(Flat(trainer, post.Position), 1, Trainers.LessonReach);
        Assert.InRange(Flat(pupil, post.Position), 1, Trainers.LessonReach);
        Assert.InRange(Flat(trainer, pupil), 30, 2 * Trainers.LessonReach);
    }

    /// <summary>
    /// With a trainer working the post, an animal grazing far off learns nothing and is walked to its spot by the post. Catches the animal
    /// learning from across the pen while the trainer stands alone.
    /// </summary>
    [Fact]
    public void An_animal_far_from_the_post_walks_to_it_and_learns_nothing_meanwhile()
    {
        using var world = Empty();
        var post = Post(world, Quaternion.Identity);
        var registry = Registry();
        var trainer = Trainer(world, post, Trainers.TrainerSpot(world, post));
        var animal = Animal(world, post, post.Position + new Vector3(90, 0, 0));

        var lessons = Run(world, registry);

        var lesson = Assert.Single(lessons);
        Assert.Equal(Slot(world, trainer), lesson.Trainer);
        Assert.False(lesson.Ready);
        Assert.Equal(Skill.Start, AnimalSkills.Level(Cold(world, animal), Skill));
        var walk = Cold(world, animal).OrderQueue.Front;
        Assert.NotNull(walk);
        Assert.True(walk.IsMove);
        Assert.InRange(Flat(walk.Point, Trainers.PupilSpot(world, post)), 0, Trainers.SpotReach);
    }

    /// <summary>
    /// An animal standing still for a medic (its AI's goal 62 Standing still, on an idle task) is not walked to the post and learns nothing
    /// meanwhile. Catches the Training Post walking a patient away from the medic treating it (Matthew's play-test 2026-11-30: Feck and Slowline
    /// circled Black Gorillo without treating it).
    /// </summary>
    [Fact]
    public void An_animal_standing_still_for_a_medic_is_not_walked_to_the_post()
    {
        using var world = Empty();
        var post = Post(world, Quaternion.Identity);
        var registry = Registry();
        Trainer(world, post, Trainers.TrainerSpot(world, post));
        var animal = Animal(world, post, post.Position + new Vector3(90, 0, 0));
        var stand = new AiTask("t", "stand", TaskType.StandStill, TaskPriority.Urgent, TaskTargetType.Specific, TaskEndEvent.Nothing);
        Cold(world, animal).Ai = new AiMind { Squad = new Squad { Id = 1, TemplateId = "t" }, Goal = new AiGoal(stand, 0, 24, 1) };

        var lesson = Assert.Single(Run(world, registry));

        Assert.False(lesson.Ready);
        Assert.Null(Cold(world, animal).OrderQueue.Front);
        Assert.Equal(Skill.Start, AnimalSkills.Level(Cold(world, animal), Skill));
    }

    /// <summary>
    /// A hungry animal (stomach empty, hunger below the game's eating mark) with a stocked feeder near is not walked to the post and learns nothing
    /// meanwhile; with nothing to eat near it is walked there and trains. Catches the Training Post's move order, which outranks the food goals,
    /// keeping a hungry animal from the feeder (Matthew's 2026-11-29 replay: both Black Gorillos starved on their jobs), and a hungry animal with
    /// nothing to eat standing out of every lesson (his Testers save 2026-11-30: no training animation).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_hungry_animal_is_walked_to_the_post_only_when_it_has_nothing_to_eat(bool food)
    {
        using var world = Empty();
        var post = Post(world, Quaternion.Identity);
        var registry = Registry();
        Trainer(world, post, Trainers.TrainerSpot(world, post));
        var animal = Animal(world, post, post.Position + new Vector3(90, 0, 0));
        Cold(world, animal).Medical!.Hunger = 1.5f;
        if (food) Feeders.Add(world, post.Position + new Vector3(0, 0, 200));

        var lesson = Assert.Single(Run(world, registry));

        Assert.False(lesson.Ready);
        Assert.Equal(food, Cold(world, animal).OrderQueue.Front is null);
        Assert.Equal(Skill.Start, AnimalSkills.Level(Cold(world, animal), Skill));
    }

    /// <summary>
    /// A hungry animal with nothing to eat near, standing by the post with its trainer, has its lesson and learns. Catches the lesson (and the
    /// trainer's drill) held back for food that is not there.
    /// </summary>
    [Fact]
    public void A_hungry_animal_with_nothing_to_eat_learns_by_the_post()
    {
        using var world = Empty();
        var post = Post(world, Quaternion.Identity);
        var registry = Registry();
        Trainer(world, post, Trainers.TrainerSpot(world, post));
        var animal = Animal(world, post, Trainers.PupilSpot(world, post));
        Cold(world, animal).Medical!.Hunger = 1.5f;

        var lesson = Assert.Single(Run(world, registry));

        Assert.True(lesson.Ready);
        Assert.True(AnimalSkills.Level(Cold(world, animal), Skill) > Skill.Start);
    }

    sealed class Gains : IExperienceFilter
    {
        public List<ExperienceGain> Seen { get; } = [];

        public float Gain(World world, in ExperienceGain gain)
        {
            Seen.Add(gain);
            return gain.Amount;
        }
    }

    /// <summary>
    /// A real post lesson gives the trainer the usual amount. Only the trainer earns work experience on Meitou 0.31+.
    /// </summary>
    [Fact]
    public void Only_the_handler_earns_work_experience_at_the_post()
    {
        ModSkills.Add(Trainers.Handling);
        ModSkills.Add(Skill);
        using var world = Empty();
        var gains = new Gains();
        world.AddSystem(gains);
        var post = Post(world, Quaternion.Identity);
        var trainer = Trainer(world, post, Trainers.TrainerSpot(world, post));
        var animal = Animal(world, post, Trainers.PupilSpot(world, post));
        var expected = Trainers.Handling.Gain(new CharacterStats(), Trainers.HandlingPerHour);

        Assert.True(Assert.Single(Run(world, Registry())).Ready);
        Assert.Equal(expected, AnimalSkills.Level(Cold(world, trainer), Trainers.Handling));
        Assert.True(AnimalSkills.Level(Cold(world, animal), Skill) > Skill.Start);

        if (typeof(CharacterStats).GetMethod(nameof(CharacterStats.Gain),
            [typeof(StatsEnumerated), typeof(float), typeof(float), typeof(ExperienceSource)]) is null)
        {
            Assert.Empty(gains.Seen);
            return;
        }

        var work = Assert.Single(gains.Seen, g => g.Source == ExperienceSource.Work);
        Assert.Equal(trainer, work.Character);
        Assert.Equal(Trainers.Handling.Stat, work.Skill);
        var other = Assert.Single(gains.Seen, g => g.Character == animal);
        Assert.Equal(ExperienceSource.Other, other.Source);
        Assert.Equal(Skill.Stat, other.Skill);
    }

    /// <summary>
    /// With the trainer and the animal both by the post, the lesson is ready and the animal learns. Catches the lesson never starting once the
    /// pair has come together.
    /// </summary>
    [Fact]
    public void An_animal_by_the_post_learns_from_its_trainer()
    {
        using var world = Empty();
        var post = Post(world, Quaternion.Identity);
        var registry = Registry();
        Trainer(world, post, Trainers.TrainerSpot(world, post));
        var animal = Animal(world, post, Trainers.PupilSpot(world, post));

        var lesson = Assert.Single(Run(world, registry));

        Assert.True(lesson.Ready);
        Assert.True(AnimalSkills.Level(Cold(world, animal), Skill) > Skill.Start);
    }

    /// <summary>
    /// A trainer working more than 5 m from the post does not teach: the animal waits for one. Catches a trainer teaching from 8 m off, where
    /// the old reach let it start work without walking.
    /// </summary>
    [Fact]
    public void A_trainer_more_than_5_m_from_the_post_does_not_teach()
    {
        using var world = Empty();
        var post = Post(world, Quaternion.Identity);
        var registry = Registry();
        Trainer(world, post, post.Position + new Vector3(0, 0, Trainers.LessonReach + 20));
        var animal = Animal(world, post, Trainers.PupilSpot(world, post));

        var lesson = Assert.Single(Run(world, registry));

        Assert.Equal(-1, lesson.Trainer);
        Assert.Equal(Skill.Start, AnimalSkills.Level(Cold(world, animal), Skill));
    }

    /// <summary>
    /// Once paired, the trainer and the animal turn to face each other between drills too. Catches the trainer facing the animal only while the
    /// drill clip plays.
    /// </summary>
    [Fact]
    public void A_paired_trainer_and_animal_face_each_other_between_drills()
    {
        using var world = Empty();
        var post = Post(world, Quaternion.Identity);
        var registry = Registry();
        var trainer = Trainer(world, post, Trainers.TrainerSpot(world, post));
        var animal = Animal(world, post, Trainers.PupilSpot(world, post));
        var drills = new TrainingDrills(new DrillClip(null, 3), new DrillClip(null, 5), new HashSet<string>());

        drills.Pair(world, Run(world, registry));
        drills.Step(world);

        var table = world.Characters;
        int t = Slot(world, trainer), a = Slot(world, animal);
        Assert.Equal(Husbandry.Capsules.CapsuleThrows.YawTowards(table.Next[t].Position, table.Next[a].Position), table.Next[t].Yaw, 3);
        Assert.Equal(Husbandry.Capsules.CapsuleThrows.YawTowards(table.Next[a].Position, table.Next[t].Position), table.Next[a].Yaw, 3);
    }

    /// <summary>
    /// A trainer above 30 Animal Handling plays the advanced drill, one below it the basic one (the hour's lesson adds 0.5 first). Catches skilled trainers stuck on the
    /// beginner's clip, or every trainer playing the advanced one.
    /// </summary>
    [Theory]
    [InlineData(29f, false)]
    [InlineData(31f, true)]
    public void A_trainer_above_30_handling_plays_the_advanced_drill(float handling, bool advanced)
    {
        using var world = Empty();
        var post = Post(world, Quaternion.Identity);
        var registry = Registry();
        var trainer = Trainer(world, post, Trainers.TrainerSpot(world, post));
        Trainers.Handling.Set(Cold(world, trainer).Stats!, handling);
        Animal(world, post, Trainers.PupilSpot(world, post));
        var basic = new Meitou.Data.Gameplay.Combat.CombatTechnique { StringId = Husbandry.Capsules.ThrowData.DrillTechnique };
        var skilled = new Meitou.Data.Gameplay.Combat.CombatTechnique { StringId = Husbandry.Capsules.ThrowData.AdvancedTechnique };
        var drills = new TrainingDrills(new DrillClip(basic, 3), new DrillClip(skilled, 5), new HashSet<string>());

        drills.Pair(world, Run(world, registry));

        var move = drills.Move(world, trainer, world.Tick);
        Assert.NotNull(move);
        Assert.Same(advanced ? skilled : basic, move.Value.Technique);
    }

    /// <summary>
    /// An animal whose jobs switch is off is released from the post: no lesson, nothing learnt, the job's task it stood on ends and the trainer's
    /// job no longer runs. Catches an animal still counted as in training with its jobs off (Husbandry #181).
    /// </summary>
    [Fact]
    public void An_animal_with_its_jobs_off_is_released_from_the_post()
    {
        using var world = Empty();
        var post = Post(world, Quaternion.Identity);
        var registry = Registry();
        var trainer = Trainer(world, post, Trainers.TrainerSpot(world, post));
        var animal = Animal(world, post, Trainers.PupilSpot(world, post));
        var cold = Cold(world, animal);
        cold.Running = new RunningTask(CharacterTask.Idle, TrainType, TaskSource.Job, 0, CharacterId.None, post.Id, 0);
        cold.Orders &= ~CharacterOrders.Jobs;

        var lessons = Run(world, registry);

        Assert.Empty(lessons);
        Assert.Null(cold.Running);
        Assert.Equal(Skill.Start, AnimalSkills.Level(cold, Skill));
        Assert.False(new Trainers(registry, () => "").CanRun(world, Slot(world, trainer), 0).Can);
    }

    /// <summary>
    /// With its jobs switch back on the animal takes its place at the post again and learns. Catches a release that sticks.
    /// </summary>
    [Fact]
    public void An_animal_whose_jobs_come_back_on_trains_again()
    {
        using var world = Empty();
        var post = Post(world, Quaternion.Identity);
        var registry = Registry();
        var trainer = Trainer(world, post, Trainers.TrainerSpot(world, post));
        var animal = Animal(world, post, Trainers.PupilSpot(world, post));
        var cold = Cold(world, animal);
        cold.Orders &= ~CharacterOrders.Jobs;
        Run(world, registry);

        cold.Orders |= CharacterOrders.Jobs;
        var lesson = Assert.Single(Run(world, registry));

        Assert.True(lesson.Ready);
        Assert.True(AnimalSkills.Level(cold, Skill) > Skill.Start);
        Assert.True(new Trainers(registry, () => "").CanRun(world, Slot(world, trainer), 0).Can);
    }

    /// <summary>
    /// An animal working another job of its list is released from the post, and the next animal sent there takes its place and learns. Catches
    /// an animal off on other work holding the post's one place (Husbandry #181).
    /// </summary>
    [Fact]
    public void An_animal_working_another_job_gives_up_the_post()
    {
        using var world = Empty();
        var post = Post(world, Quaternion.Identity);
        var registry = Registry();
        Trainer(world, post, Trainers.TrainerSpot(world, post));
        var busy = Animal(world, post, Trainers.PupilSpot(world, post));
        var next = Animal(world, post, Trainers.PupilSpot(world, post));
        var cold = Cold(world, busy);
        const TaskType other = (TaskType)4520;
        cold.Jobs.Insert(0, new PermaJob(other, "store"));
        var running = new RunningTask(CharacterTask.Idle, other, TaskSource.Job, 0, CharacterId.None, "store", 0);
        cold.Running = running;

        var lesson = Assert.Single(Run(world, registry));

        Assert.Equal(Slot(world, next), lesson.Animal.Slot);
        Assert.True(lesson.Ready);
        Assert.Same(running, cold.Running);
        Assert.Equal(Skill.Start, AnimalSkills.Level(cold, Skill));
    }

    /// <summary>
    /// One training check of an hour.
    /// </summary>
    static List<Lesson> Run(World world, AnimalRegistry registry) =>
        TrainingPost.Run(world, registry, new AnimalSettings(), Sexes.Purpose, 1, "", [], new Trainers(registry, () => ""));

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
    /// A registry whose every race supports everything, training the test skill.
    /// </summary>
    static AnimalRegistry Registry()
    {
        var registry = new AnimalRegistry(_ => (AnimalSupport)~0);
        registry.AddSkill("test", Skill, TrainType, null);
        return registry;
    }

    /// <summary>
    /// A finished Training Post of the player's at (1000, 0, 1000).
    /// </summary>
    static BuildSite Post(World world, Quaternion rotation)
    {
        var post = new BuildSite
        {
            Id = "1-test-INGAME", Record = HusbandryData.TrainingPost, Position = new Vector3(1000, 0, 1000), Rotation = rotation, Owner = 0,
            Materials = [], Complete = true,
        };
        world.Buildings.Add(post);
        return post;
    }

    /// <summary>
    /// A person of the player's working the post's Train animals job, standing at <paramref name="at"/>.
    /// </summary>
    static CharacterId Trainer(World world, BuildSite post, Vector3 at)
    {
        var cold = new CharacterCold { Name = "Beetle", IsPlayer = true, Race = new RaceData { StringId = "crevan", Name = "Crevan" }, Medical = new MedicalState([]),
            Stats = new CharacterStats() };
        cold.Jobs.Add(new PermaJob(Trainers.Type, post.Id));
        cold.Running = new RunningTask(CharacterTask.Idle, Trainers.Type, TaskSource.Job, 0, CharacterId.None, post.Id, 0);
        return world.Characters.Spawn(new CharacterHot { Position = at }, cold, world.Tick);
    }

    /// <summary>
    /// An animal of the player's holding the post's training job, standing idle at <paramref name="at"/>.
    /// </summary>
    static CharacterId Animal(World world, BuildSite post, Vector3 at)
    {
        var cold = new CharacterCold
        {
            Name = "Black Gorillo", IsPlayer = true, Race = new RaceData { StringId = "12-gamedata.base", Name = "Gorillo" },
            Fighter = new Fighter(null) { IsAnimal = true }, Medical = new MedicalState([]), Stats = new CharacterStats(),
        };
        cold.Jobs.Add(new PermaJob(TrainType, post.Id));
        return world.Characters.Spawn(new CharacterHot { Position = at }, cold, world.Tick);
    }

    /// <summary>
    /// The distance on the ground between two points.
    /// </summary>
    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z));

    /// <summary>
    /// The character's slot.
    /// </summary>
    static int Slot(World world, CharacterId id)
    {
        Assert.True(world.Characters.TryResolveNext(id, out int slot));
        return slot;
    }

    /// <summary>
    /// The character's cold state.
    /// </summary>
    static CharacterCold Cold(World world, CharacterId id) => world.Characters.Cold(Slot(world, id))!;
}

/// <summary>Meitou registers skills globally, so register the test skills after parallel tests finish.</summary>
[CollectionDefinition("Training skill registration", DisableParallelization = true)]
public sealed class TrainingSkillRegistration;
