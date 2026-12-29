using System.Collections.Frozen;
using System.Numerics;
using AnimalBehaviors;
using Husbandry.Training;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;

namespace Husbandry.Capsules;

/// <summary>
/// The player chose Throw Beast Capsule on a catchable beast (a knocked-out one, or one of the player's own) with these characters selected.
/// </summary>
public sealed record ThrowCapsuleCommand(IReadOnlyList<CharacterId> Throwers, CharacterId Target) : SimCommand;

/// <summary>
/// Throwing a Beast Capsule (docs/husbandry.md "Beast Capsules"): the player right-clicks a beast a capsule may catch (<see
/// cref="CapsuleSystem.Catchable"/>: a knocked-out one, or one of the player's own not bound to a capsule) and chooses Throw Beast Capsule; the
/// first selected character holding an empty capsule walks to within <see cref="Range"/> of it, stops, turns to face it and plays the throw,
/// held facing it until the clip ends and the capsule has landed. Only the player's order or a hit on the thrower before then interrupts the throw,
/// on the walk or in the throw, which then fails (the capsule is kept): while it lasts the thrower's jobs and goals are passed over
/// (<see cref="Desire"/>), so a job (First Aid, a medic's round) does not take it away. The capsule flies from the hand (<see cref="Flights"/>, drawn by the interface) and catches the beast as a
/// right click on the capsule beside it would, breaking free as often (<see cref="CapsuleSystem.Escapes"/>). Throws in progress are not saved. Serial steps, except <see cref="Move"/> and the published views.
/// </summary>
public sealed class CapsuleThrows(CapsuleSystem capsules, CombatTechnique? throwMove)
    : IGoalDesireFilter
{
    /// <summary>
    /// How near the beast the thrower must be, in game units (30 m).
    /// </summary>
    public const float Range = 300;

    /// <summary>
    /// How short of <see cref="Range"/> the thrower stops, so it is inside it on arrival.
    /// </summary>
    const float Margin = 20;

    /// <summary>
    /// How long the throw plays, in seconds: the length of its clip (<see cref="ThrowData.Clip"/>).
    /// </summary>
    const float ThrowSeconds = 1.7f;

    /// <summary>
    /// When the hand lets go, in seconds into the throw (the clip's release).
    /// </summary>
    public const float ReleaseSeconds = 0.9f;

    /// <summary>
    /// How fast the capsule flies, in game units a second.
    /// </summary>
    public const float FlightSpeed = 300;

    /// <summary>
    /// The hand's place at the release in the thrower's frame (X to its right, Y up, Z ahead), in game units: where the flight starts.
    /// </summary>
    public static readonly Vector3 Hand = new(3, 17, 4);

    /// <summary>
    /// How far a new goal may lie from where the thrower stopped before it counts as another order, in game units.
    /// </summary>
    const float NewGoal = 5;

    /// <summary>
    /// How often a walking thrower is sent on again (a move order ends when something interrupts it), in ticks.
    /// </summary>
    const int WalkEveryTicks = 60;

    /// <summary>
    /// The longest a throw may take before it is given up, in ticks (two minutes at 30 ticks a second).
    /// </summary>
    const int GiveUpTicks = 3600;

    /// <summary>
    /// How often the menu's views of catchable beasts and capsule holders are refreshed, in ticks.
    /// </summary>
    const int ViewEveryTicks = 10;

    /// <summary>
    /// One throw in progress: who throws at which beast, when it was chosen and when the throw started (-1 while walking).
    /// </summary>
    sealed record Throw(CharacterId Thrower, CharacterId Target, long ChosenAt)
    {
        /// <summary>
        /// The tick the throw started, -1 while the thrower is still walking.
        /// </summary>
        public long StartedAt { get; set; } = -1;

        /// <summary>
        /// Whether the capsule has landed; the thrower then finishes the clip.
        /// </summary>
        public bool Landed { get; set; }

        /// <summary>
        /// When the capsule lands, in seconds into the throw (<see cref="LandAt"/>).
        /// </summary>
        public float LandSeconds { get; set; }

        /// <summary>
        /// Where the thrower stopped to throw (X/Z): a goal elsewhere is another order.
        /// </summary>
        public Vector2 StoppedAt { get; set; }

        /// <summary>
        /// The order in hand when the throw started, or the last walk given on the way (null before the first): another one is another order.
        /// </summary>
        public object? Front { get; set; }

        /// <summary>
        /// Whether a hit landed on the thrower before the capsule landed.
        /// </summary>
        public bool Hit { get; set; }
    }

    /// <summary>
    /// A capsule in flight, for the interface to draw: from the hand to the beast, between two ticks.
    /// </summary>
    public sealed record Flight(Vector3 From, Vector3 To, long Released, long Lands);

    /// <summary>
    /// Where and at which tick a capsule landed, for the mist the interface draws there.
    /// </summary>
    public sealed record Landing(Vector3 At, long Tick);

    /// <summary>
    /// How long a landing stays in <see cref="Landings"/>, in ticks (a second): long enough for every machine's interface to see it once.
    /// </summary>
    public const int LandingTicks = 30;

    /// <summary>
    /// The throws in progress.
    /// </summary>
    readonly List<Throw> _throws = [];

    /// <summary>
    /// The landings of the last <see cref="LandingTicks"/>, published for the interface's mist (display only: never read by the world, not hashed).
    /// </summary>
    public IReadOnlyList<Landing> Landings => _landings;

    /// <summary>
    /// The latest <see cref="Landings"/>.
    /// </summary>
    volatile Landing[] _landings = [];

    /// <summary>
    /// The landings not yet <see cref="LandingTicks"/> old.
    /// </summary>
    readonly List<Landing> _recentLandings = [];

    /// <summary>
    /// The capsules thrown and not yet landed, published after each serial step for the interface (display only).
    /// </summary>
    public IReadOnlyList<Flight> Flights => _flights;

    /// <summary>
    /// The latest <see cref="Flights"/>.
    /// </summary>
    volatile Flight[] _flights = [];

    /// <summary>
    /// The throwers in their throw and the tick it started, published after each serial step for <see cref="Move"/>.
    /// </summary>
    volatile FrozenDictionary<CharacterId, long> _throwing = FrozenDictionary<CharacterId, long>.Empty;

    /// <summary>
    /// Every thrower with a throw in progress, walking or throwing, published after each serial step for <see cref="Desire"/>.
    /// </summary>
    volatile FrozenSet<CharacterId> _busy = FrozenSet<CharacterId>.Empty;

    /// <summary>
    /// The beasts a capsule may catch, each with its faction when it is a played faction's own animal (-1 for a knocked-out wild one), published
    /// for the right-click menu.
    /// </summary>
    volatile FrozenDictionary<CharacterId, int> _catchable = FrozenDictionary<CharacterId, int>.Empty;

    /// <summary>
    /// The player's characters holding an empty capsule, published for the right-click menu.
    /// </summary>
    volatile FrozenSet<CharacterId> _holders = FrozenSet<CharacterId>.Empty;

    /// <summary>
    /// Whether a beast may be caught by a throw now (as of the last serial step).
    /// </summary>
    public bool Catchable(CharacterId beast) => _catchable.ContainsKey(beast);

    /// <summary>
    /// The beasts a capsule may catch and whose own each is (-1 wild), as of the last refresh.
    /// </summary>
    public IReadOnlyDictionary<CharacterId, int> CatchableView => _catchable;

    /// <summary>
    /// Whether a character of <paramref name="faction"/> may throw at a beast: a wild one, or one of its own faction's (<paramref name="owner"/>,
    /// from <see cref="CatchableView"/>).
    /// </summary>
    public static bool MayThrowAt(int owner, int faction) => owner < 0 || owner == faction;

    /// <summary>
    /// The first of <paramref name="selected"/> holding an empty capsule (as of the last serial step), or null.
    /// </summary>
    public CharacterId? Holder(IEnumerable<CharacterId> selected) => selected.Where(_holders.Contains).Cast<CharacterId?>().FirstOrDefault();

    /// <summary>
    /// Takes the player's choices: the first chosen thrower holding an empty capsule gets the throw, replacing one it had; none while capture is
    /// off (<see cref="CapsuleSystem.CaptureOn"/>).
    /// </summary>
    public void Take(World world, ThrowCapsuleCommand command)
    {
        if (!capsules.CaptureOn) return;

        foreach (var thrower in command.Throwers)
        {
            if (!world.Characters.TryResolveNext(thrower, out int slot) || EmptyCapsule(world, slot) is null) continue;

            _throws.RemoveAll(t => t.Thrower == thrower);
            _throws.Add(new Throw(thrower, command.Target, world.Tick));
            return;
        }
    }

    /// <summary>
    /// The serial step: walks, throws and catches, then publishes the views.
    /// </summary>
    public void Run(World world)
    {
        _throws.RemoveAll(t => !Step(world, t));
        Publish(world);
    }

    /// <summary>
    /// The throw animation for a character in its throw (<c>AddCombatMove</c>): read-only, from the last serial step's view.
    /// </summary>
    public CombatMove? Move(World world, CharacterId id, long tick)
    {
        if (throwMove is null || !_throwing.TryGetValue(id, out long started)) return null;

        float progress = (tick - started) * world.TickSeconds / ThrowSeconds;
        return new CombatMove(throwMove, Math.Clamp(progress, 0, 1));
    }

    /// <summary>
    /// A resolved hit: a thrower hit on its walk or in its throw, before the capsule landed, has it interrupted.
    /// </summary>
    public void Observe(in CombatHit hit)
    {
        var victim = hit.Victim;
        foreach (var t in _throws)
            if (t.Thrower == victim && !t.Landed) t.Hit = true;
    }

    /// <summary>
    /// Whether a character has a throw in progress, walking or throwing (as of the last serial step).
    /// </summary>
    public bool Busy(CharacterId id) => _busy.Contains(id);

    /// <summary>
    /// The chooser's desire filter: a thrower's jobs and goals weigh 0 while its throw lasts, so a job of its list (First Aid, repairs) or a goal
    /// does not take it off the throw; its orders are left alone (the player's order interrupts the throw). Any thread, a pure read.
    /// </summary>
    public float Desire(World world, in GoalDesireAsk ask) => Holds(ask.Kind) && Busy(ask.Character) ? 0 : ask.Desire;

    /// <summary>
    /// Whether a thrower's desire of this kind is passed over during a throw: its jobs and its goals.
    /// </summary>
    public static bool Holds(GoalDesireKind kind) => kind is GoalDesireKind.Job or GoalDesireKind.Goal;

    /// <summary>
    /// When a capsule thrown at a beast <paramref name="distance"/> away lands, in seconds into the throw.
    /// </summary>
    public static float LandAt(float distance) => ReleaseSeconds + Math.Max(distance, 0) / FlightSpeed;

    /// <summary>
    /// The heading that faces from <paramref name="from"/> to <paramref name="to"/> (the engine's yaw: 0 along +Z, towards +X).
    /// </summary>
    public static float YawTowards(Vector3 from, Vector3 to) => MathF.Atan2(to.X - from.X, to.Z - from.Z);

    /// <summary>
    /// Where a capsule is <paramref name="progress"/> (0 to 1) along its flight: on the line from the hand to the beast, lifted by an arc that
    /// peaks a fifth of the distance up halfway.
    /// </summary>
    public static Vector3 AlongFlight(Flight flight, float progress)
    {
        float p = Math.Clamp(progress, 0, 1);
        float lift = Vector3.Distance(flight.From, flight.To) * 0.2f * 4 * p * (1 - p);
        return Vector3.Lerp(flight.From, flight.To, p) + new Vector3(0, lift, 0);
    }

    /// <summary>
    /// The throws in progress, for the state hash.
    /// </summary>
    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(_throws.Count);
        foreach (var t in _throws)
        {
            hasher.Add(t.Thrower.Slot);
            hasher.Add(t.Thrower.Generation);
            hasher.Add(t.Target.Slot);
            hasher.Add(t.Target.Generation);
            hasher.Add(t.StartedAt);
            hasher.Add(t.Landed);
            hasher.Add(t.LandSeconds);
            hasher.Add(t.Hit);
        }
    }

    /// <summary>
    /// One throw's step; false when it is over (caught or given up).
    /// </summary>
    bool Step(World world, Throw t)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(t.Thrower, out int thrower) || table.Cold(thrower) is not { } cold || Hitches.Down(cold)) return false;
        if (t.Landed) return HoldFacing(world, t, thrower);
        if (!capsules.CaptureOn) return Said(world, thrower, CapsuleSystem.CaptureOff);
        if (world.Tick - t.ChosenAt > GiveUpTicks) return Said(world, thrower, "Gave up the throw");
        if (!table.TryResolveNext(t.Target, out int beast) || !capsules.CatchableBy(table.Cold(beast)!, cold.Faction))
            return Said(world, thrower, "The beast got away");
        if (EmptyCapsule(world, thrower) is not { } capsule) return Said(world, thrower, "No empty Beast Capsule");
        if (Interrupted(world, t, thrower, cold)) return Said(world, thrower, "Throw interrupted");

        if (t.StartedAt < 0) return Approach(world, t, thrower, beast);

        Face(world, thrower, beast);
        if (Seconds(world, t) < t.LandSeconds) return true;

        _recentLandings.Add(new Landing(world.Characters.Next[beast].Position, world.Tick));
        capsules.CatchThrown(world, thrower, capsule, cold.Inventory!, beast);
        t.Landed = true;
        return true;
    }

    /// <summary>
    /// Whether the throw was interrupted before the capsule landed: the thrower was hit or given another order (an order in hand that is not the
    /// walk the throw gave), or, in the throw, sent elsewhere (a goal away from where it stopped). Its jobs and goals cannot do it
    /// (<see cref="Desire"/>).
    /// </summary>
    static bool Interrupted(World world, Throw t, int thrower, CharacterCold cold)
    {
        if (t.Hit) return true;
        if (OtherOrder(cold.OrderQueue.Front, t)) return true;
        if (t.StartedAt < 0) return false;

        return Vector2.Distance(world.Characters.Next[thrower].Goal, t.StoppedAt) > NewGoal;
    }

    /// <summary>
    /// Whether <paramref name="front"/>, the thrower's order in hand, is another order than the throw's own: one there that is not the walk or stop
    /// the throw last gave. Before the first walk any order in hand is the one the throw replaces.
    /// </summary>
    static bool OtherOrder(object? front, Throw t) =>
        front is not null && (t.StartedAt >= 0 || t.Front is not null) && !ReferenceEquals(front, t.Front);

    /// <summary>
    /// Turns the thrower to face the beast.
    /// </summary>
    static void Face(World world, int thrower, int beast)
    {
        var table = world.Characters;
        table.Next[thrower].Yaw = YawTowards(table.Next[thrower].Position, table.Next[beast].Position);
    }

    /// <summary>
    /// After the landing: keeps the thrower facing the beast's spot until the clip ends; false then.
    /// </summary>
    static bool HoldFacing(World world, Throw t, int thrower)
    {
        if (Seconds(world, t) >= ThrowSeconds) return false;

        if (world.Characters.TryResolveNext(t.Target, out int beast)) Face(world, thrower, beast);
        return true;
    }

    /// <summary>
    /// How long a started throw has played, in seconds.
    /// </summary>
    static float Seconds(World world, Throw t) => (world.Tick - t.StartedAt) * world.TickSeconds;

    /// <summary>
    /// Walks the thrower towards the beast until it is in range, then starts the throw; always true.
    /// </summary>
    static bool Approach(World world, Throw t, int thrower, int beast)
    {
        var target = world.Characters.Next[beast].Position;
        if (AnimalWork.Away(world, thrower, target) <= Range)
        {
            Start(world, t, thrower, target);
            return true;
        }

        if ((world.Tick - t.ChosenAt) % WalkEveryTicks != 0) return true;

        AnimalWork.Walk(world, thrower, StopShort(world, thrower, target));
        t.Front = world.Characters.Cold(thrower)!.OrderQueue.Front;
        return true;
    }

    /// <summary>
    /// Starts the throw: the thrower stops where it stands, turns to the beast, and the capsule's landing is timed by the distance.
    /// </summary>
    static void Start(World world, Throw t, int thrower, Vector3 target)
    {
        var table = world.Characters;
        var at = table.Next[thrower].Position;
        AnimalWork.Walk(world, thrower, at);
        table.Next[thrower].Yaw = YawTowards(at, target);

        t.StartedAt = world.Tick;
        t.LandSeconds = LandAt(Vector3.Distance(at, target));
        t.StoppedAt = new Vector2(at.X, at.Z);
        t.Front = table.Cold(thrower)!.OrderQueue.Front;
    }

    /// <summary>
    /// The point on the line from the beast to the thrower just inside <see cref="Range"/> of the beast.
    /// </summary>
    static Vector3 StopShort(World world, int thrower, Vector3 target)
    {
        var at = world.Characters.Next[thrower].Position;
        var away = new Vector3(at.X - target.X, 0, at.Z - target.Z);
        return target + Vector3.Normalize(away) * (Range - Margin);
    }

    /// <summary>
    /// Tells the player why a throw ended; false.
    /// </summary>
    static bool Said(World world, int slot, string text)
    {
        AnimalWork.Say(world, slot, text);
        return false;
    }

    /// <summary>
    /// An empty capsule in a character's own inventory, or null.
    /// </summary>
    ItemInstance? EmptyCapsule(World world, int slot) =>
        world.Characters.Cold(slot)?.Inventory?.All().FirstOrDefault(capsules.Empty);

    /// <summary>
    /// The flight of a started throw whose capsule has not landed: from the thrower's hand at the release to the beast's middle.
    /// </summary>
    static Flight? FlightOf(World world, Throw t)
    {
        var table = world.Characters;
        if (t.StartedAt < 0 || t.Landed || !table.TryResolveNext(t.Thrower, out int thrower) || !table.TryResolveNext(t.Target, out int beast))
            return null;

        var hot = table.Next[thrower];
        var hand = hot.Position + Vector3.Transform(Hand, Quaternion.CreateFromAxisAngle(Vector3.UnitY, hot.Yaw));
        var to = table.Next[beast].Position + new Vector3(0, 5, 0);
        long released = t.StartedAt + (long)MathF.Round(ReleaseSeconds / world.TickSeconds);
        long lands = t.StartedAt + (long)MathF.Round(t.LandSeconds / world.TickSeconds);
        return new Flight(hand, to, released, lands);
    }

    /// <summary>
    /// Publishes the throwers in their throw, and every <see cref="ViewEveryTicks"/> the catchable beasts and the player's characters holding an
    /// empty capsule.
    /// </summary>
    void Publish(World world)
    {
        _throwing = _throws.Where(t => t.StartedAt >= 0).ToFrozenDictionary(t => t.Thrower, t => t.StartedAt);
        _busy = _throws.Select(t => t.Thrower).ToFrozenSet();
        PublishFlights(world);
        if (world.Tick % ViewEveryTicks != 0) return;

        var table = world.Characters;
        var catchable = new Dictionary<CharacterId, int>();
        var holders = new HashSet<CharacterId>();
        for (int s = 0; s < table.HighWater; s++)
        {
            if (!table.Next[s].Alive || table.Cold(s) is not { Medical.Dead: false } c) continue;

            if (capsules.Catchable(c)) catchable[table.IdOf(s)] = c.IsPlayer ? c.Faction : -1;
            if (c.IsPlayer && EmptyCapsule(world, s) is not null) holders.Add(table.IdOf(s));
        }

        if (!SameCatchable(catchable)) _catchable = catchable.ToFrozenDictionary();
        _holders = holders.ToFrozenSet();
    }

    /// <summary>
    /// Publishes the flights in the air and the recent landings, each replaced only when it changed (the view crosses to other machines).
    /// </summary>
    void PublishFlights(World world)
    {
        var flights = _throws.Select(t => FlightOf(world, t)).OfType<Flight>().ToArray();
        if (!flights.SequenceEqual(_flights)) _flights = flights;

        int before = _recentLandings.Count;
        _recentLandings.RemoveAll(l => world.Tick - l.Tick >= LandingTicks);
        if (before != _recentLandings.Count || _recentLandings.Count != _landings.Length) _landings = [.. _recentLandings];
    }

    /// <summary>
    /// Whether the newly found catchable beasts are those published.
    /// </summary>
    bool SameCatchable(Dictionary<CharacterId, int> catchable) =>
        catchable.Count == _catchable.Count && catchable.All(c => _catchable.TryGetValue(c.Key, out int owner) && owner == c.Value);
}
