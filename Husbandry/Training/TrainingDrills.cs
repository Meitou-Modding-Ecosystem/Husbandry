using System.Collections.Frozen;
using Husbandry.Capsules;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Movement;

namespace Husbandry.Training;

/// <summary>
/// One drill clip: its COMBAT_TECHNIQUE (null when the data phase did not add it) and its length in seconds.
/// </summary>
public readonly record struct DrillClip(CombatTechnique? Move, float Seconds);

/// <summary>
/// The trainer's drill at a Training Post (docs/husbandry.md "Training"): while a trainer works the post for its animal and the animal stands at
/// the post (<see cref="Lesson.Ready"/>), the two face each other, and every <see cref="PeriodSeconds"/> (or the clip's length, if longer) from
/// the moment the pair formed the trainer plays its drill clip once as a mod combat move: <paramref name="basic"/>
/// (<see cref="Capsules.ThrowData.DrillClip"/>), or <paramref name="advanced"/> (<see cref="Capsules.ThrowData.AdvancedClip"/>) for a trainer
/// above <see cref="AdvancedLevel"/> Animal Handling. Without the clip's record, or on a race that does not link Husbandry's animation file
/// (<paramref name="races"/>), the trainer only turns. Pairs come from each training check (<see cref="Pair"/>), the facing from every serial
/// step (<see cref="Step"/>). Nothing is saved: a loaded pair starts its drill again.
/// </summary>
public sealed class TrainingDrills(DrillClip basic, DrillClip advanced, IReadOnlySet<string> races)
{
    #region Drills

    /// <summary>
    /// Seconds from the start of one drill to the start of the next, at least (a longer clip plays whole: its length is the period).
    /// </summary>
    public const float PeriodSeconds = 10;

    /// <summary>
    /// The Animal Handling above which a trainer plays the advanced drill.
    /// </summary>
    public const float AdvancedLevel = 30;

    /// <summary>
    /// A trainer's drill: the animal it trains, the tick the pair formed and whether it plays the advanced clip.
    /// </summary>
    readonly record struct Drill(CharacterId Animal, long Since, bool Advanced);

    /// <summary>
    /// The drills by trainer (serial steps only).
    /// </summary>
    readonly Dictionary<CharacterId, Drill> _drills = [];

    /// <summary>
    /// The drills by trainer, published for <see cref="Move"/>, which runs on other threads.
    /// </summary>
    volatile FrozenDictionary<CharacterId, Drill> _published = FrozenDictionary<CharacterId, Drill>.Empty;

    /// <summary>
    /// The debug row's view (<see cref="View"/>), written at each check.
    /// </summary>
    volatile string _view = "No training drills yet.";

    /// <summary>
    /// The debug row's view: whether the drill clip loaded, then each pair and where it is in its drill.
    /// </summary>
    public string View => _view;

    /// <summary>
    /// The pairs of this check: a trainer that keeps its animal and its clip keeps its rhythm, a new pair (or a trainer that just passed
    /// <see cref="AdvancedLevel"/>) starts now, a pair no longer training ends.
    /// </summary>
    public void Pair(World world, IReadOnlyList<Lesson> lessons)
    {
        var table = world.Characters;
        var pairs = new Dictionary<CharacterId, Drill>();
        foreach (var lesson in lessons)
        {
            if (lesson.Trainer < 0 || !lesson.Ready) continue;

            var trainer = table.IdOf(lesson.Trainer);
            var animal = table.IdOf(lesson.Animal.Slot);
            bool skilled = Advanced(table.Cold(lesson.Trainer)!);
            bool keeps = _drills.TryGetValue(trainer, out var kept) && kept.Animal == animal && kept.Advanced == skilled;
            pairs[trainer] = keeps ? kept : new Drill(animal, world.Tick, skilled);
        }

        _drills.Clear();
        foreach (var (trainer, drill) in pairs) _drills[trainer] = drill;
        _published = _drills.ToFrozenDictionary();
        _view = Describe(world);
    }

    /// <summary>
    /// The debug view: the clip, then per pair the trainer, the animal and the drill's progress (or "resting").
    /// </summary>
    string Describe(World world)
    {
        var table = world.Characters;
        var text = new System.Text.StringBuilder();
        text.Append(Loaded("Drill clip", basic, Capsules.ThrowData.DrillTechnique));
        text.Append(Loaded("Advanced drill clip", advanced, Capsules.ThrowData.AdvancedTechnique));
        if (_drills.Count == 0) text.Append("No trainer is paired with an animal.");

        foreach (var (trainer, drill) in _drills)
        {
            string who = table.TryResolveNext(trainer, out int t) ? table.Cold(t)?.Name ?? "?" : "gone";
            string animal = table.TryResolveNext(drill.Animal, out int a) ? table.Cold(a)?.Name ?? "?" : "gone";
            string state = Progress(drill.Since, world.Tick, world.TickSeconds, ClipOf(drill).Seconds) is { } p
                ? "drilling " + (p * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%"
                : "resting";
            string kind = drill.Advanced ? " (advanced)" : "";
            text.AppendLine(who + " trains " + animal + kind + ": " + state + Linked(table, trainer));
        }

        return text.ToString();
    }

    /// <summary>
    /// The debug line of one clip: its technique and length, or that it is missing.
    /// </summary>
    static string Loaded(string label, DrillClip clip, string technique)
    {
        if (clip.Move is null) return label + " MISSING (no COMBAT_TECHNIQUE " + technique + ").\n";

        string seconds = clip.Seconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        return label + " " + clip.Move.StringId + " (" + seconds + " s).\n";
    }

    /// <summary>
    /// Whether a trainer plays the advanced drill: above <see cref="AdvancedLevel"/> Animal Handling.
    /// </summary>
    public static bool Advanced(CharacterCold trainer) => AnimalSkills.Level(trainer, Trainers.Handling) > AdvancedLevel;

    /// <summary>
    /// The clip a drill plays: the advanced one for a skilled trainer when it loaded, else the basic one.
    /// </summary>
    DrillClip ClipOf(Drill drill) => drill.Advanced && advanced.Move is not null ? advanced : basic;

    /// <summary>
    /// Whether the trainer's race links Husbandry's animation file, for the debug view (its body has no drill clip when not).
    /// </summary>
    string Linked(CharacterTable table, CharacterId trainer)
    {
        if (!table.TryResolveNext(trainer, out int t) || table.Cold(t)?.Race is not { } race) return "";

        return races.Contains(race.StringId) ? "" : " (" + race.Name + " has no drill clip: it only turns)";
    }

    /// <summary>
    /// The serial step: each paired trainer and animal standing idle face each other.
    /// </summary>
    public void Step(World world)
    {
        var table = world.Characters;
        foreach (var (trainer, drill) in _drills)
        {
            if (!table.TryResolveNext(trainer, out int t) || !table.TryResolveNext(drill.Animal, out int a)) continue;

            Face(table, t, a);
            Face(table, a, t);
        }
    }

    /// <summary>
    /// Turns a character standing idle to face another.
    /// </summary>
    static void Face(CharacterTable table, int slot, int other)
    {
        if ((CharacterTask)table.Next[slot].Task != CharacterTask.Idle) return;

        table.Next[slot].Yaw = CapsuleThrows.YawTowards(table.Next[slot].Position, table.Next[other].Position);
    }

    /// <summary>
    /// The drill clip as a mod combat move while the character is in its drill; null otherwise, or without the clip. Any thread.
    /// </summary>
    public CombatMove? Move(World world, CharacterId id, long tick)
    {
        if (!_published.TryGetValue(id, out var drill) || ClipOf(drill) is not { Move: { } move } clip) return null;

        return Progress(drill.Since, tick, world.TickSeconds, clip.Seconds) is { } progress ? new CombatMove(move, progress) : null;
    }

    /// <summary>
    /// How far into its drill a pair formed at <paramref name="since"/> is at <paramref name="tick"/>, 0 to 1, or null between drills: the drill
    /// plays for <paramref name="clip"/> seconds at the start of every <see cref="PeriodSeconds"/>, or back to back when the clip is longer.
    /// </summary>
    public static float? Progress(long since, long tick, float tickSeconds, float clip)
    {
        if (tick < since || clip <= 0) return null;

        double into = (tick - since) * (double)tickSeconds % Math.Max(PeriodSeconds, clip);
        return into < clip ? (float)(into / clip) : null;
    }

    #endregion
}
