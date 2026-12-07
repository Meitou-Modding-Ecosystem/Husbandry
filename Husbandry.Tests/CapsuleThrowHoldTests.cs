using System.Numerics;
using AnimalBehaviors;
using Husbandry.Capsules;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;

namespace Husbandry.Tests;

/// <summary>
/// A capsule throw holds its thrower (docs/husbandry.md "Beast Capsules", issue #177): its jobs and goals weigh nothing until the throw is over,
/// so a job such as First Aid can't take it off the throw, while a hit or the player's order still interrupts it, on the walk or in the throw.
/// </summary>
public sealed class CapsuleThrowHoldTests
{
    /// <summary>
    /// Where the beast stands.
    /// </summary>
    static readonly Vector3 BeastAt = new(1000, 0, 1000);

    /// <summary>
    /// A world of open ground with nothing on it but movement.
    /// </summary>
    static World Empty()
    {
        var ground = new OpenGroundWalkability((_, _) => WorldWater.Height + 100);
        var world = new World(new WorldSettings { Seed = 5, Threads = 1, PublishSnapshots = false }, ground,
            [new MovementSystem(new PathService(ground, true))]);
        world.Player.Faction = 0;
        return world;
    }

    /// <summary>
    /// A world, its throws, the player's own beast at <see cref="BeastAt"/> and a thrower of the player's holding an empty capsule
    /// <paramref name="away"/> from it.
    /// </summary>
    static (World World, CapsuleThrows Throws, CharacterId Thrower, CharacterId Beast) Scene(float away)
    {
        var world = Empty();
        var capsules = new CapsuleSystem(null, new Sexes(), new AnimalRegistry(_ => (AnimalSupport)~0), _ => { });
        var throws = new CapsuleThrows(capsules, HusbandryData.Capsule, null, Sexes.Purpose);
        var beast = Spawn(world, BeastAt, animal: true);
        var thrower = Spawn(world, BeastAt + new Vector3(away, 0, 0), animal: false);
        var cold = Cold(world, thrower);
        cold.Inventory = new Inventory();
        cold.Inventory.Items.Add(new ItemInstance { Record = HusbandryData.Capsule });
        return (world, throws, thrower, beast);
    }

    /// <summary>
    /// A character of the player's at <paramref name="at"/>: a Gorillo when <paramref name="animal"/>, else a person.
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
    /// The desire <paramref name="throws"/> lets through for <paramref name="who"/> of <paramref name="kind"/>, asked as 1.
    /// </summary>
    static float Desire(World world, CapsuleThrows throws, CharacterId who, GoalDesireKind kind) =>
        throws.Desire(world, new GoalDesireAsk(world.Tick, who, TaskType.JobMedic, kind, 1, kind == GoalDesireKind.Job ? 0 : -1));

    /// <summary>
    /// While a throw lasts its thrower's jobs and goals weigh 0, its orders are left alone, and anyone else's desires are untouched. Catches the
    /// First Aid job taking the tamer off the throw the moment it stops to throw (Matthew's play-test 2026-12-07).
    /// </summary>
    [Fact]
    public void A_throwers_jobs_and_goals_weigh_nothing_while_its_throw_lasts()
    {
        var (world, throws, thrower, beast) = Scene(away: 100);
        using var _ = world;

        throws.Take(world, new ThrowCapsuleCommand([thrower], beast) { Tick = world.Tick });
        throws.Run(world);

        Assert.True(throws.Busy(thrower));
        Assert.Equal(0, Desire(world, throws, thrower, GoalDesireKind.Job));
        Assert.Equal(0, Desire(world, throws, thrower, GoalDesireKind.Goal));
        Assert.Equal(1, Desire(world, throws, thrower, GoalDesireKind.Order));
        Assert.Equal(1, Desire(world, throws, thrower, GoalDesireKind.PlanStep));
        Assert.Equal(1, Desire(world, throws, beast, GoalDesireKind.Job));
    }

    /// <summary>
    /// A thrower still walking to the beast holds it too. Catches a job pulling the thrower away between two of the walk's move orders.
    /// </summary>
    [Fact]
    public void A_thrower_on_its_walk_is_held_and_keeps_walking_on_its_own_orders()
    {
        var (world, throws, thrower, beast) = Scene(away: 2000);
        using var _ = world;

        throws.Take(world, new ThrowCapsuleCommand([thrower], beast) { Tick = world.Tick });
        for (int i = 0; i < 3; i++) throws.Run(world);

        Assert.True(throws.Busy(thrower));
        Assert.Equal(0, Desire(world, throws, thrower, GoalDesireKind.Job));
    }

    /// <summary>
    /// A hit on the thrower on its walk interrupts the throw and lets its jobs run again. Catches a thrower walking on through a fight.
    /// </summary>
    [Fact]
    public void A_hit_on_the_walk_interrupts_the_throw()
    {
        var (world, throws, thrower, beast) = Scene(away: 2000);
        using var _ = world;

        throws.Take(world, new ThrowCapsuleCommand([thrower], beast) { Tick = world.Tick });
        throws.Run(world);
        throws.Observe(default(CombatHit) with { Victim = thrower });
        throws.Run(world);

        Assert.False(throws.Busy(thrower));
        Assert.Equal(1, Desire(world, throws, thrower, GoalDesireKind.Job));
    }

    /// <summary>
    /// A hit on the thrower in its throw interrupts it.
    /// </summary>
    [Fact]
    public void A_hit_in_the_throw_interrupts_it()
    {
        var (world, throws, thrower, beast) = Scene(away: 100);
        using var _ = world;

        throws.Take(world, new ThrowCapsuleCommand([thrower], beast) { Tick = world.Tick });
        throws.Run(world);
        throws.Observe(default(CombatHit) with { Victim = thrower });
        throws.Run(world);

        Assert.False(throws.Busy(thrower));
    }

    /// <summary>
    /// The player's order on the walk interrupts the throw instead of the walk being given again over it. Catches the throw dragging the
    /// thrower back after the player sent it elsewhere.
    /// </summary>
    [Fact]
    public void The_players_order_on_the_walk_interrupts_the_throw()
    {
        var (world, throws, thrower, beast) = Scene(away: 2000);
        using var _ = world;

        throws.Take(world, new ThrowCapsuleCommand([thrower], beast) { Tick = world.Tick });
        throws.Run(world);
        Assert.NotNull(Cold(world, thrower).OrderQueue.Front);
        world.GiveOrder(thrower, TaskType.MoveCusOrdered, point: BeastAt + new Vector3(-3000, 0, 0));
        throws.Run(world);

        Assert.False(throws.Busy(thrower));
    }
}
