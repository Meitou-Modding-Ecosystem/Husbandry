using System.Numerics;
using System.Runtime.CompilerServices;
using AnimalBehaviors;
using GutenStructure.Localisation;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation.Production;

namespace Husbandry.Training;

/// <summary>
/// One of the player's animals holding a training or work job: its slot, its character, the building and the job's type.
/// </summary>
public readonly record struct Worker(int Slot, CharacterCold Cold, BuildSite Site, TaskType Type)
{
    /// <summary>
    /// The worker as a hitched animal, for <see cref="Pens.Keep"/>.
    /// </summary>
    public Hitched AsHitched => new(Slot, Cold, Site);
}

/// <summary>
/// What the training and work jobs share (docs/husbandry.md "Training"): finding the animals that hold them, whether one is free to be sent,
/// walking it, and telling the player why it refuses a job.
/// </summary>
public static class AnimalWork
{
    /// <summary>
    /// How near a building's centre counts as at it, in game units.
    /// </summary>
    public const float Reach = 80;

    /// <summary>
    /// The living player animals working a job of one of <paramref name="types"/> on a finished building of their own faction (<see cref="Working"/>;
    /// one holding it but not working it is released, <see cref="Release"/>); a job on a building that is gone or not theirs is taken off.
    /// </summary>
    public static List<Worker> Holders(World world, IReadOnlySet<TaskType> types)
    {
        var list = new List<Worker>();
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (!table.Next[s].Alive || table.Cold(s) is not { IsPlayer: true, DiedTick: < 0 } cold || !SquadRegistry.IsAnimal(cold)) continue;

            foreach (var job in cold.Jobs.Where(j => types.Contains(j.Type)).ToList())
            {
                if (job.Site is not { } id || Played.Site(world, id, cold.Faction) is not { } site)
                {
                    cold.Jobs.Remove(job);
                    continue;
                }

                var worker = new Worker(s, cold, site, job.Type);
                if (Working(cold, job.Type, id)) list.Add(worker);
                else Release(world, worker);
            }
        }

        return list;
    }

    /// <summary>
    /// Whether an animal works its job of <paramref name="type"/> on building <paramref name="site"/> now (Husbandry #181, #183): its jobs switch is
    /// on (an animal job, like work round the base, does not run with it off, engine <c>PermaJobs.IgnoresSwitch</c>) and it does not stand on
    /// another job of its list (a Bodyguard or Staying close the switch leaves running, or a job higher in its list). One that does not is released:
    /// it leaves the job's pen, post, bonus and panel row and does the rest of its list, until it is back on the job.
    /// </summary>
    public static bool Working(CharacterCold cold, TaskType type, string site)
    {
        if ((cold.Orders & CharacterOrders.Jobs) == 0) return false;
        if (cold.Running is not { Source: TaskSource.Job } run || (uint)run.Job >= (uint)cold.Jobs.Count) return true;

        return cold.Jobs[run.Job] is { } job && job.Type == type && job.Site == site;
    }

    /// <summary>
    /// Releases an animal no longer working its job: the job's task it still stands on (the jobs switch turned off under it) ends, and so does a
    /// walk the job sent it on (<see cref="Walk"/>) that is still its only order, so it is decided again at once and takes up the rest of its list.
    /// </summary>
    public static void Release(World world, Worker w)
    {
        bool onJob = w.Cold.Running is { Source: TaskSource.Job } run && run.Row == w.Type && run.Site == w.Site.Id;
        bool walking = OnJobWalk(w.Cold);
        if (!onJob && !walking) return;

        if (walking) w.Cold.OrderQueue.Clear();
        JobWalks.Remove(w.Cold);
        TaskStart.End(world, w.Slot, TaskEnd.Stopped);
    }

    /// <summary>
    /// Whether the animal's only order is the last walk a job sent it on (<see cref="Walk"/>), not a move of the player's.
    /// </summary>
    static bool OnJobWalk(CharacterCold cold) =>
        JobWalks.TryGetValue(cold, out var walk) && cold.OrderQueue is { Count: 1, Front: { } front } && ReferenceEquals(front, walk);

    /// <summary>
    /// The last walk a job gave each animal (<see cref="Walk"/>), so a release ends that walk and no move of the player's; not saved.
    /// </summary>
    static readonly ConditionalWeakTable<CharacterCold, OrderEntry> JobWalks = new();

    /// <summary>
    /// How far from a point a store with food counts as near it, in game units (300 m).
    /// </summary>
    public const float FoodReach = 3000;

    /// <summary>
    /// Whether an animal can be sent somewhere: <see cref="Ready"/> and not off to eat (<see cref="Eats"/>, from where it stands).
    /// </summary>
    public static bool Free(World world, int slot, CharacterCold cold) =>
        Ready(world, slot, cold) && !Eats(world, cold, world.Characters.Next[slot].Position);

    /// <summary>
    /// Whether an animal stands ready for its work: up, idle, out of a fight, holding no order of the player's and not standing still for a medic
    /// (its AI's goal 62 Standing still, the request first aid files on its patient: it stands on an idle task, and a walk would carry the patient
    /// away from the treatment).
    /// </summary>
    public static bool Ready(World world, int slot, CharacterCold cold) =>
        !Hitches.Down(cold) && !cold.InCombat && !PlayerOrders.Holds(world, slot) && cold.Ai?.Goal?.Task.Type != TaskType.StandStill
        && (CharacterTask)world.Characters.Next[slot].Task == CharacterTask.Idle;

    /// <summary>
    /// Whether an animal is hungry enough to leave its job: its stomach is empty and its hunger is below <see cref="HungryBelow"/> (its food goals,
    /// 243 Getting food from a feeder and 259 food on the ground, weigh from 2.5). Its jobs give way then, so no walk of theirs, a player-style
    /// move order that outranks the food goals, carries it off, while it has food to go to (<see cref="Eats"/>).
    /// </summary>
    public static bool Hungry(CharacterCold cold) => cold.Medical is { Dead: false, Fed: <= 0 } med && med.Hunger < HungryBelow;

    /// <summary>
    /// The hunger below which an animal's jobs give way to its food goals: well under the game's eating mark (<see cref="FeedSystem.HungryBelow"/>,
    /// 2.5), where an animal that eats a little at a time hovers for hours (Matthew's Testers save 2026-11-30: the fetching Gorillo sat between 2.40
    /// and 2.55 and idled half the time). Above it the animal works and its food goals still win between its jobs' walks.
    /// </summary>
    public const float HungryBelow = 2;

    /// <summary>
    /// Whether a hungry animal (<see cref="Hungry"/>) has food to go to: a store near <paramref name="near"/> (<see cref="FoodNear"/>). Only then do
    /// its jobs give way; with nothing to eat it keeps working (Matthew's Testers save 2026-11-30: with the feeder empty the training Gorillo stood
    /// out of every lesson).
    /// </summary>
    public static bool Eats(World world, CharacterCold cold, Vector3 near) => Hungry(cold) && FoodNear(world, near, cold.Faction);

    /// <summary>
    /// Whether a finished storage of <paramref name="faction"/> (the animal's, one a human plays) within <see cref="FoodReach"/> of <paramref name="near"/>, standing on its own (an animal's food
    /// finder skips one inside another building, engine <c>TownDutySystem.Store</c>), holds food an animal eats (item function 3 food or 15 raw
    /// food, engine <c>FeedSystem.FoodFunction</c> and <c>RawFoodFunction</c>), such as a stocked Animal Feeder.
    /// </summary>
    public static bool FoodNear(World world, Vector3 near, int faction)
    {
        foreach (var m in world.Machines.All)
        {
            if (m.Storage is not { } store || !store.Items.Exists(AnimalFood)) continue;
            if (world.Buildings.Find(m.Site) is not { Parent: null } site || !Played.Owns(world, site, faction)) continue;

            if (Vector2.Distance(new Vector2(site.Position.X, site.Position.Z), new Vector2(near.X, near.Z)) <= FoodReach) return true;
        }

        return false;
    }

    /// <summary>
    /// Whether an animal eats the item (function 3 food or 15 raw food).
    /// </summary>
    static bool AnimalFood(ItemInstance item) => item.ItemFunction is FeedSystem.FoodFunction or FeedSystem.RawFoodFunction;

    /// <summary>
    /// The distance on the ground between a character and a point.
    /// </summary>
    public static float Away(World world, int slot, Vector3 point)
    {
        var at = world.Characters.Next[slot].Position;
        return Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(point.X, point.Z));
    }

    /// <summary>
    /// Walks a character to a point with a move order (held against its squad's mind until it arrives), kept as its job's walk (<see cref="Release"/>).
    /// </summary>
    public static void Walk(World world, int slot, Vector3 point)
    {
        world.GiveOrder(world.Characters.IdOf(slot), TaskType.MoveCusOrdered, point: point);
        if (world.Characters.Cold(slot) is { OrderQueue.Front: { IsMove: true } walk } cold) JobWalks.AddOrUpdate(cold, walk);
    }

    /// <summary>
    /// Floats a line of text over a character.
    /// </summary>
    public static void Say(World world, int slot, string text) =>
        world.Floaters?.Enqueue(Floater.Label(world.Characters.Next[slot].Position + new Vector3(0, 20, 0), ModText.Get(text)));

    /// <summary>
    /// Whether a check that covers the last <paramref name="hours"/> game hours passes a game hour mark.
    /// </summary>
    public static bool HourMark(World world, double hours) => Math.Floor(world.GameHours) > Math.Floor(world.GameHours - hours);

    /// <summary>
    /// Whether an animal holding a job has not unlocked its skill: it keeps the job and stands idle on it, telling the player at each game hour mark
    /// (<paramref name="hourMark"/>) to train it at a Training Post. The job stays so a mod that hands jobs out (Fiefdom's town animals, which
    /// gets the job back each check) does not loop on a refusal (Husbandry #143).
    /// </summary>
    public static bool Refused(World world, Worker w, ModSkill skill, bool hourMark)
    {
        if (AnimalSkills.Has(w.Cold, skill)) return false;
        if (!hourMark) return true;

        Say(world, w.Slot, ModText.Format("Needs {1} {2}: train it at a Training Post", ModText.Get(TrainableSkill.ShortOf(skill.Label)), (int)AnimalSkills.Unlocked));
        return true;
    }

    /// <summary>
    /// A walkable spot round a centre between <paramref name="min"/> and <paramref name="max"/> away, from a roll; null when none of a few tries is.
    /// </summary>
    public static Vector3? Spot(World world, Vector3 centre, float min, float max, ulong roll)
    {
        for (int k = 0; k < 8; k++)
        {
            float angle = Rng.Float(Rng.Hash(roll, (ulong)k, 0, 1)) * MathF.Tau;
            float r = min + Rng.Float(Rng.Hash(roll, (ulong)k, 0, 2)) * (max - min);
            var spot = new Vector2(centre.X, centre.Z) + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * r;
            if (world.Walkability.IsWalkable(spot.X, spot.Y)) return new Vector3(spot.X, world.Walkability.GroundHeight(spot.X, spot.Y), spot.Y);
        }

        return null;
    }
}
