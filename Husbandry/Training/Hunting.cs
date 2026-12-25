using System.Numerics;
using AnimalBehaviors;
using GutenStructure.Localisation;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace Husbandry.Training;

/// <summary>
/// The Bone Pile (docs/husbandry.md "Training"): an animal with Hunt unlocked, given the Hunt job on a pile, rests in a pen round it, then runs
/// out to a spot up to <see cref="Range"/> away and back, and drops raw meat into the pile (one piece, and one more for every 25 levels of Hunt).
/// It rests 8 game hours between hunts at Hunt 10, down to 2 at 100, and each run out and back takes at most <see cref="LegHours"/>, so it is home
/// at least every <see cref="CycleHours"/> (twice a game day). A hungry animal with food by its pile (<see cref="AnimalWork.Eats"/>) sets out on no
/// hunt and turns back from one, so it eats at a feeder at home. Serial steps only.
/// </summary>
public sealed class Hunting(PopulationSystem? population, Action<string> log)
{
    /// <summary>
    /// One hunter at the last check, for the building panel (<see cref="BuildingStatus"/>): its pile, the animal, how far round its cycle it is
    /// (<see cref="Progress"/>) and what it is doing (English, for <see cref="ModText"/>).
    /// </summary>
    public readonly record struct View(string Site, CharacterCold Animal, float Progress, string Doing);

    /// <summary>
    /// The hunters of the last check.
    /// </summary>
    public IReadOnlyList<View> Views { get; private set; } = [];

    /// <summary>
    /// The job's task type.
    /// </summary>
    public const TaskType Type = (TaskType)4522;

    /// <summary>
    /// The job's name in the jobs list.
    /// </summary>
    public const string Name = "Hunting";

    /// <summary>
    /// How far past its outpost's edge a hunt goes at most, in game units: 30 m (Husbandry #190).
    /// </summary>
    public const float Margin = 300;

    /// <summary>
    /// How far from its pile a hunt goes at most, in game units: just past the edge of the player outpost the pile stands in, its radius plus
    /// <see cref="Margin"/>. An outpost's radius is its farthest building plus 20 m, at least 125 m (engine <c>TownRefit</c>,
    /// <see cref="ConstructionSystem.TownRadiusStart"/>); a pile in no outpost takes that 125 m.
    /// </summary>
    public static float Range(World world, BuildSite pile) =>
        (world.Buildings.FindTown(pile.Town)?.Radius ?? ConstructionSystem.TownRadiusStart) + Margin;

    /// <summary>
    /// How far from its pile a hunt goes at least: half of <see cref="Range"/>.
    /// </summary>
    public static float MinRange(World world, BuildSite pile) => Range(world, pile) / 2;

    /// <summary>
    /// The meat: the game's "Raw Meat" ITEM, found by name.
    /// </summary>
    public const string MeatName = "Raw Meat";

    /// <summary>
    /// Game hours a run out or back may take before the animal turns round or is let rest.
    /// </summary>
    public const double LegHours = 2;

    /// <summary>
    /// The longest hunt cycle in game hours, the longest rest and both legs: a hunter comes home at least twice a game day.
    /// </summary>
    public const double CycleHours = 12;

    /// <summary>
    /// Hunt gained for each hunt brought home.
    /// </summary>
    const float GainPerHunt = 2;

    /// <summary>
    /// The job set, for <see cref="AnimalWork.Holders"/>.
    /// </summary>
    static readonly HashSet<TaskType> Types = [Type];

    /// <summary>
    /// A hunt's leg: resting at the pile, running out, or coming back.
    /// </summary>
    enum Leg
    {
        Resting,
        Out,
        Back,
    }

    /// <summary>
    /// Each hunting animal's leg and when it ends (game hours), by portrait serial.
    /// </summary>
    readonly SortedDictionary<uint, (Leg Leg, double Until)> _hunts = [];

    /// <summary>
    /// The meat record, found once; empty when the game has none.
    /// </summary>
    string? _meat;

    /// <summary>
    /// The job as the pile offers it to animals.
    /// </summary>
    public static ModJobOffer Offer => new(Type, [HusbandryData.BonePile], ModText.Get("Hunt from here"), ModJobTakers.Animals);

    /// <summary>
    /// One check of every hunting animal; <paramref name="hourMark"/>: the check passes a game hour mark (<see cref="AnimalWork.Refused"/>).
    /// </summary>
    public void Run(World world, AnimalSettings pens, RngPurpose purpose, bool hourMark)
    {
        if (population is null) return;

        var progress = new Dictionary<string, float>();
        var views = new List<View>();
        foreach (var w in AnimalWork.Holders(world, Types))
        {
            if (AnimalWork.Refused(world, w, AnimalSkills.Hunt, hourMark)) continue;

            uint serial = w.Cold.PortraitSerial ?? (uint)w.Slot;
            var hunt = _hunts.GetValueOrDefault(serial, (Leg.Resting, world.GameHours + RestHours(w)));
            hunt = Step(world, w, hunt, pens, purpose);
            _hunts[serial] = hunt;
            float done = Progress(world, w, hunt);
            progress[w.Site.Id] = Math.Max(progress.GetValueOrDefault(w.Site.Id), done);
            views.Add(new View(w.Site.Id, w.Cold, done, Doing(hunt.Item1)));
        }

        Views = views;
        ShowProgress(world, progress);
        Forget(world);
    }

    /// <summary>
    /// Drops the hunts of animals that no longer hold the job (it was taken off them, or they died, were sold or left), so the table keeps only
    /// the hunters'. One taking the job again starts with a rest.
    /// </summary>
    void Forget(World world)
    {
        if (_hunts.Count == 0) return;

        var hunters = new HashSet<uint>();
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (table.Next[s].Alive && table.Cold(s) is { IsPlayer: true, DiedTick: < 0 } cold && cold.Jobs.Any(j => j.Type == Type))
                hunters.Add(cold.PortraitSerial ?? (uint)s);
        }

        foreach (uint gone in _hunts.Keys.Where(k => !hunters.Contains(k)).ToList()) _hunts.Remove(gone);
    }

    /// <summary>
    /// How far round its work cycle a hunter is, as the pile's progress bar shows it: resting fills the bar to half, the run out to three quarters,
    /// the run back to nearly full; the meat it brings home fills a slot.
    /// </summary>
    static float Progress(World world, Worker w, (Leg Leg, double Until) hunt)
    {
        var (from, to, hours) = hunt.Leg switch
        {
            Leg.Resting => (0f, 0.5f, RestHours(w)),
            Leg.Out => (0.5f, 0.75f, LegHours),
            _ => (0.75f, 0.99f, LegHours),
        };
        float done = (float)Math.Clamp(1 - (hunt.Until - world.GameHours) / hours, 0, 1);
        return from + (to - from) * done;
    }

    /// <summary>
    /// What a hunter on a leg is doing, as the panel says it.
    /// </summary>
    static string Doing(Leg leg) => leg switch
    {
        Leg.Resting => "Resting",
        Leg.Out => "Out hunting",
        _ => "Coming back",
    };

    /// <summary>
    /// Sets each pile's output progress to its furthest hunter's (a pile with no hunter, or a full one, shows none).
    /// </summary>
    static void ShowProgress(World world, Dictionary<string, float> progress)
    {
        bool changed = false;
        foreach (var m in world.Machines.All)
        {
            if (m.Data.Functionality != TrainingData.PileWork || m.Output is not { } output) continue;

            float want = output.Full ? 0 : progress.GetValueOrDefault(m.Site);
            if (output.Progress == want) continue;

            output.Progress = want;
            changed = true;
        }

        if (changed) world.Machines.Touch();
    }

    /// <summary>
    /// One animal's leg: rests until its time, runs out, turns back when it arrives, its time is up or it gets hungry, and drops its meat at the
    /// pile. A hungry animal at rest stays home, where its food goals take it to a feeder.
    /// </summary>
    (Leg, double) Step(World world, Worker w, (Leg Leg, double Until) hunt, AnimalSettings pens, RngPurpose purpose)
    {
        bool free = AnimalWork.Ready(world, w.Slot, w.Cold);
        bool hungry = AnimalWork.Eats(world, w.Cold, w.Site.Position);
        bool due = world.GameHours >= hunt.Until;
        switch (hunt.Leg)
        {
            case Leg.Resting when due && free && !hungry:
                return Out(world, w, purpose) ?? (Leg.Resting, world.GameHours + 1);
            case Leg.Resting:
                Pens.Keep(world, w.AsHitched, pens, purpose);
                return hunt;
            case Leg.Out when free || due || hungry:
                AnimalWork.Walk(world, w.Slot, w.Site.Position);
                return (Leg.Back, world.GameHours + LegHours);
            case Leg.Back when free && AnimalWork.Away(world, w.Slot, w.Site.Position) <= AnimalWork.Reach * 1.5f:
            case Leg.Back when due:
                Home(world, w);
                return (Leg.Resting, world.GameHours + RestHours(w));
            case Leg.Back when free:
                AnimalWork.Walk(world, w.Slot, w.Site.Position);
                return hunt;
            default:
                return hunt;
        }
    }

    /// <summary>
    /// Sends the animal out to a walkable spot; null when none was found.
    /// </summary>
    (Leg, double)? Out(World world, Worker w, RngPurpose purpose)
    {
        ulong roll = Rng.Hash(world.Seed, w.Cold.PortraitSerial ?? (ulong)w.Slot, purpose, (ulong)world.Tick);
        if (AnimalWork.Spot(world, w.Site.Position, MinRange(world, w.Site), Range(world, w.Site), roll) is not { } goal) return null;

        AnimalWork.Walk(world, w.Slot, goal);
        return (Leg.Out, world.GameHours + LegHours);
    }

    /// <summary>
    /// Puts the hunt's meat into the pile's output (on the ground by it what does not fit) and trains Hunt; only for an animal that made it home.
    /// </summary>
    void Home(World world, Worker w)
    {
        if (AnimalWork.Away(world, w.Slot, w.Site.Position) > AnimalWork.Reach * 1.5f) return;
        int pieces = 1 + (int)(AnimalSkills.Level(w.Cold, AnimalSkills.Hunt) / 25);
        if (Meat() is not { Length: > 0 } meat) return;

        if (world.Machines.Find(w.Site.Id)?.Output is { } output && output.Recipe.Item == meat)
        {
            int fits = Math.Min(pieces, output.Recipe.Capacity - output.Count);
            output.Count += fits;
            pieces -= fits;
        }

        if (pieces > 0 && population!.Data.Items.Create(meat, pieces) is { } spill)
            world.GroundItems.Drop(spill, w.Site.Position + new Vector3(0, 5, 0), 0);

        world.Machines.Touch();
        AnimalWork.Say(world, w.Slot, "Brought back meat");
        AnimalSkills.Gain(w.Cold, AnimalSkills.Hunt, GainPerHunt);
    }

    /// <summary>
    /// The game hours an animal rests between hunts: 8 at Hunt 10 (<see cref="CycleHours"/> less both legs), down to 2 at 100.
    /// </summary>
    internal static double RestHours(Worker w)
    {
        const double longest = CycleHours - 2 * LegHours;
        float level = Math.Clamp(AnimalSkills.Level(w.Cold, AnimalSkills.Hunt), AnimalSkills.Unlocked, 100);
        return longest - (longest - 2) * (level - AnimalSkills.Unlocked) / (100 - AnimalSkills.Unlocked);
    }

    /// <summary>
    /// The meat record's string id (the Training Post's treats too); empty without a population or when the game has no meat.
    /// </summary>
    public string MeatId => population is null ? "" : Meat();

    /// <summary>
    /// The meat record, found by name once.
    /// </summary>
    string Meat()
    {
        if (_meat is not null) return _meat;

        _meat = population!.Data.Db.OfType(FcsRecordType.Item)
            .Where(r => r.Name == MeatName)
            .Select(r => r.StringId)
            .OrderBy(id => id, StringComparer.Ordinal)
            .FirstOrDefault() ?? "";
        if (_meat.Length == 0) log($"husbandry: the game has no '{MeatName}' item, so hunting animals bring nothing back");
        return _meat;
    }

    /// <summary>
    /// Writes the hunts (sidecar version 10): each hunter's leg and the game hour it ends.
    /// </summary>
    public void Write(BinaryWriter w)
    {
        w.Write(_hunts.Count);
        foreach (var (serial, hunt) in _hunts)
        {
            w.Write(serial);
            w.Write((int)hunt.Leg);
            w.Write(hunt.Until);
        }
    }

    /// <summary>
    /// Reads them back.
    /// </summary>
    public void Read(BinaryReader r)
    {
        _hunts.Clear();
        int count = r.ReadInt32();
        for (int k = 0; k < count; k++)
        {
            uint serial = r.ReadUInt32();
            var leg = (Leg)r.ReadInt32();
            double until = r.ReadDouble();
            if (Enum.IsDefined(leg)) _hunts[serial] = (leg, until);
        }
    }

    /// <summary>
    /// Adds the hunts to the state hash.
    /// </summary>
    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(_hunts.Count);
        foreach (var (serial, hunt) in _hunts)
        {
            hasher.Add(serial);
            hasher.Add((int)hunt.Leg);
            hasher.Add(hunt.Until);
        }
    }
}
