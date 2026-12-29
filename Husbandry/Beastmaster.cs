using System.Numerics;
using System.Text;
using AnimalBehaviors;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;

namespace Husbandry;

/// <summary>
/// One place in the Beastmaster's pen: the kind and sex it holds, the animal there now (its portrait serial, 0 none) and, after a sale, when it is
/// filled again (game hours, -1 not waiting).
/// </summary>
public sealed class StockSlot(int kind, bool female)
{
    /// <summary>
    /// The index of its kind in <see cref="Beastmaster.Kinds"/>.
    /// </summary>
    public int Kind { get; } = kind;

    /// <summary>
    /// Whether it holds a female.
    /// </summary>
    public bool Female { get; } = female;

    /// <summary>
    /// The portrait serial of the animal in it; 0 when empty.
    /// </summary>
    public uint Serial { get; set; }

    /// <summary>
    /// When an empty place is filled again, in game hours; -1 at once.
    /// </summary>
    public double RefillAt { get; set; } = -1;
}

/// <summary>
/// The Hive Beastmaster of Mourn (docs/husbandry.md "The Beastmaster of Mourn"): a Western Hive soldier drone in the town's bar who sells garru,
/// crabs and bonedogs, a male and a female of each, kept in a pen behind the bar. His conversation's "Show me your beasts" opens the game's own
/// animal buying window (DA 48), which lists his town's animals of his faction (each stock animal is a held platoon of its own) and makes the
/// bought ones the player's; the mod then walks each bought animal out of the pen to follow the buyer, and fills the empty place a day later.
/// "Show me your packs" opens his shop of animal packs (<see cref="PackStock"/>). The debug menu can put another at a player settlement
/// (<see cref="OutpostPen"/>), with the same stock and shop. Serial steps only.
/// </summary>
public sealed class Beastmaster(PopulationSystem? population, Sexes sexes, Action<string> log, TraderPost post)
{
    /// <summary>
    /// Where he trades.
    /// </summary>
    public TraderPost Post => post;

    #region Stock

    /// <summary>
    /// The kinds he sells: the name his stock goes by and its ANIMAL_CHARACTER (the game's records; "Dog" is the bonedog).
    /// </summary>
    public static readonly (string Name, string Record)[] Kinds =
    [
        ("Garru", "42201-rebirth.mod"),
        ("Crab", "56088-Newwworld.mod"),
        ("Bonedog", "3979-gamedata.base"),
    ];

    /// <summary>
    /// The age of his stock: adults (the game's "Adult" from 0.6), so a bought pair can breed at once. Set in each kind's SQUAD_TEMPLATE
    /// (<see cref="TraderData"/>).
    /// </summary>
    public const float StockAge = 0.8f;

    /// <summary>
    /// Game hours before a sold place is filled again.
    /// </summary>
    public const double RestockHours = 24;

    /// <summary>
    /// How far a penned animal may stray from the pen's centre, in game units.
    /// </summary>
    public const float PenRadius = 50;

    /// <summary>
    /// How far round the pen's centre new stock is put.
    /// </summary>
    const float StockRing = 20;

    /// <summary>
    /// The chance at each check that an idle penned animal strolls to another spot.
    /// </summary>
    const float GrazeChance = 0.1f;

    /// <summary>
    /// The pen's places, a female then a male of each kind.
    /// </summary>
    public List<StockSlot> Slots { get; } = [.. Kinds.Index().SelectMany(k => new[] { new StockSlot(k.Index, true), new StockSlot(k.Index, false) })];

    /// <summary>
    /// Keeps his stock: notes the animals sold and sends them to the buyer, walks strays back into the pen, fills empty places that are due.
    /// </summary>
    void KeepStock(World world, BarPlace place, int trader, RngPurpose purpose)
    {
        var found = Find(world);
        foreach (var slot in Slots)
        {
            HoldStock(world, StockTag(Slots.IndexOf(slot)));
            if (slot.Serial != 0 && found.TryGetValue(slot.Serial, out int at)) Keep(world, slot, at, trader, place, purpose);
            else if (slot.Serial != 0) Lost(slot);
            if (slot.Serial == 0 && world.GameHours >= slot.RefillAt) Fill(world, slot, place);
        }
    }

    /// <summary>
    /// Holds a place's platoon, when it has one, so the engine never moves or removes it.
    /// </summary>
    static void HoldStock(World world, string tag)
    {
        if (world.Platoons.All.FirstOrDefault(p => p.ModTag == tag) is { } platoon) PopulationSystem.HoldPlatoon(world, platoon.Id, true);
    }

    /// <summary>
    /// The living characters holding a stock serial, by serial.
    /// </summary>
    Dictionary<uint, int> Find(World world)
    {
        var serials = Slots.Where(s => s.Serial != 0).Select(s => s.Serial).ToHashSet();
        var found = new Dictionary<uint, int>();
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (table.Next[s].Alive && table.Cold(s) is { Medical.Dead: false, PortraitSerial: { } serial } && serials.Contains(serial))
                found[serial] = s;
        }

        return found;
    }

    /// <summary>
    /// One stocked animal: sold when it has become the player's, else held in the pen.
    /// </summary>
    void Keep(World world, StockSlot slot, int at, int trader, BarPlace place, RngPurpose purpose)
    {
        var cold = world.Characters.Cold(at)!;
        if (cold.IsPlayer)
        {
            Sold(world, slot, at, trader, place);
            return;
        }

        if (!Idle(world, at, cold)) return;

        if (Stranded(world, at, place)) PutAt(world, at, Ground(world, StockSpot(world, place, Slots.IndexOf(slot)), place));
        else Pen(world, at, place, purpose);
    }

    /// <summary>
    /// Whether a penned animal stands above the bar's floor (on its roof or upper floor, where a pen placed by an older version put the stock), from
    /// where it cannot walk down into the pen.
    /// </summary>
    static bool Stranded(World world, int at, BarPlace place) => world.Characters.Next[at].Position.Y > place.Floor + MournBar.GroundSlack;

    /// <summary>
    /// The ground at a spot of the pen: its surface nearest the bar's floor, not a roof over it.
    /// </summary>
    static Vector3 Ground(World world, Vector2 spot, BarPlace place) =>
        new(spot.X, world.Walkability.GroundHeight(spot.X, spot.Y, place.Floor), spot.Y);

    /// <summary>
    /// A stocked animal the buying window made the player's: it is put on the ground outside the bar's door (from the pen behind the bar no path
    /// to the buyer is sure), follows the player character nearest the Beastmaster (the buyer stands talking to him), its sex stays set, and its
    /// place is filled a day later.
    /// </summary>
    void Sold(World world, StockSlot slot, int at, int trader, BarPlace place)
    {
        var table = world.Characters;
        PutAt(world, at, place.Front);
        slot.Serial = 0;
        slot.RefillAt = world.GameHours + RestockHours;
        if (Buyer(world, trader, table.Cold(at)!.Faction) is not { } buyer) return;

        world.Commands.Enqueue(new FollowOrder([table.IdOf(at)], table.IdOf(buyer)) { Tick = world.Tick + 1 });
        log($"husbandry: {table.Cold(at)!.Name} was bought and follows {table.Cold(buyer)!.Name}");
    }

    /// <summary>
    /// How near the bar's door a player's animal up on the bar is brought down, and how high over the bar's floor it may stand, in game units (the
    /// bar's roof is some 70 over its floor).
    /// </summary>
    const float RescueReach = 300, RescueHeight = 150;

    /// <summary>
    /// Puts the player's animals bought from him (their sex is in his table) that are stranded up on the bar (its roof or upper floor, where an
    /// older version penned the stock and sold it from) on the ground outside its door, out of a fight.
    /// </summary>
    void BringDown(World world, BarPlace place)
    {
        var table = world.Characters;
        var front = new Vector2(place.Front.X, place.Front.Z);
        for (int s = 0; s < table.HighWater; s++)
        {
            if (!table.Next[s].Alive || table.Cold(s) is not { IsPlayer: true, InCombat: false, Medical.Dead: false } c) continue;
            if (c.PortraitSerial is not { } serial || !sexes.Assigned.ContainsKey(serial)) continue;

            var pos = table.Next[s].Position;
            float over = pos.Y - place.Floor;
            if (over <= MournBar.GroundSlack || over > RescueHeight || Vector2.Distance(new Vector2(pos.X, pos.Z), front) > RescueReach) continue;

            PutAt(world, s, place.Front);
        }
    }

    /// <summary>
    /// The living player character of <paramref name="faction"/> (the bought animal's), not an animal, nearest the Beastmaster; null when none.
    /// </summary>
    internal static int? Buyer(World world, int trader, int faction)
    {
        var table = world.Characters;
        var from = table.Next[trader].Position;
        int? best = null;
        float bestDistance = float.MaxValue;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (!table.Next[s].Alive || table.Cold(s) is not { IsPlayer: true, Medical.Dead: false } c || SquadRegistry.IsAnimal(c)) continue;
            if (c.Faction != faction) continue;

            float d = Vector3.Distance(table.Next[s].Position, from);
            if (d >= bestDistance) continue;

            best = s;
            bestDistance = d;
        }

        return best;
    }

    /// <summary>
    /// A stocked animal that is gone without being sold (it died, or its squad left the world and came back without it): its place is filled at
    /// once and its set sex dropped.
    /// </summary>
    void Lost(StockSlot slot)
    {
        sexes.Assigned.Remove(slot.Serial);
        slot.Serial = 0;
        slot.RefillAt = -1;
    }

    /// <summary>
    /// The tag that finds a place's platoon again after a load (<see cref="Platoon.ModTag"/>): "husbandry.stock.N" in Mourn,
    /// "husbandry.stock.outpost.T.N" at a settlement.
    /// </summary>
    public string StockTag(int index) => post.Key is null ? $"husbandry.stock.{index}" : $"husbandry.stock.{post.Key}.{index}";

    /// <summary>
    /// Fills an empty place: adopts the living animal of its platoon once that platoon has loaded, else adds the platoon (one animal of the place's
    /// kind from its SQUAD_TEMPLATE, of his faction and town, so the buying window lists it as his town's animal) on the place's spot. A loaded
    /// platoon with no living animal is taken out, and a new one added at the next check.
    /// </summary>
    void Fill(World world, StockSlot slot, BarPlace place)
    {
        int index = Slots.IndexOf(slot);
        if (world.Platoons.All.FirstOrDefault(p => p.ModTag == StockTag(index)) is not { } platoon)
        {
            SpawnStock(world, slot, place, index);
            return;
        }

        if (platoon.SquadId < 0 || world.Squads.Find(platoon.SquadId) is not { } squad) return;

        if (Animal(world, squad) is { } at) Adopt(world, slot, at);
        else population!.DespawnPlatoon(world, platoon.Id);
    }

    /// <summary>
    /// Adds a place's platoon on its spot and holds it; tried again an hour later when that fails.
    /// </summary>
    void SpawnStock(World world, StockSlot slot, BarPlace place, int index)
    {
        int faction = population!.Data.FactionIndex(Faction);
        var spot = StockSpot(world, place, index);
        string template = HusbandryData.StockSquad(slot.Kind);
        int id = faction < 0 ? -1 : population.SpawnPlatoon(world, faction, template, place.Site.Index, spot, 0, SpawnSpread);
        if (world.Platoons.Find(id) is not { } platoon)
        {
            slot.RefillAt = world.GameHours + 1;
            log($"husbandry: the Beastmaster at {post.Where} could not stock a {Kinds[slot.Kind].Name} (are its records loaded?); trying again in an hour");
            return;
        }

        platoon.ModTag = StockTag(index);
        PopulationSystem.HoldPlatoon(world, platoon.Id, true);
    }

    /// <summary>
    /// How far from its spot a place's platoon may be put.
    /// </summary>
    const float SpawnSpread = 2;

    /// <summary>
    /// The living animal of a stock squad that is not the player's yet; null when none.
    /// </summary>
    static int? Animal(World world, Squad squad)
    {
        var table = world.Characters;
        foreach (var id in squad.Members)
        {
            if (!table.TryResolveNext(id, out int s) || !table.Next[s].Alive) continue;
            if (table.Cold(s) is { Medical.Dead: false, IsPlayer: false, PortraitSerial: not null } c && SquadRegistry.IsAnimal(c)) return s;
        }

        return null;
    }

    /// <summary>
    /// Makes a stock platoon's animal the place's, named for its kind and sex ("Garru (female)").
    /// </summary>
    void Adopt(World world, StockSlot slot, int at)
    {
        var cold = world.Characters.Cold(at)!;
        uint serial = cold.PortraitSerial!.Value;
        cold.Name = $"{Kinds[slot.Kind].Name} ({(slot.Female ? "female" : "male")})";
        sexes.Assigned[serial] = slot.Female;
        slot.Serial = serial;
        slot.RefillAt = -1;
    }

    /// <summary>
    /// Where a place's new animal is put: its own point on a ring round the pen's centre when open ground, else the centre.
    /// </summary>
    static Vector2 StockSpot(World world, BarPlace place, int index)
    {
        float angle = index * MathF.Tau / 6;
        var spot = place.Pen + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * StockRing;
        return MournBar.OpenGround(world, spot, place.Floor) ? spot : place.Pen;
    }

    /// <summary>
    /// Walks an idle animal back into the pen when it strayed, or now and then to another spot inside.
    /// </summary>
    static void Pen(World world, int at, BarPlace place, RngPurpose purpose)
    {
        var pen = place.Pen;
        var pos = world.Characters.Next[at].Position;
        float away = Vector2.Distance(new Vector2(pos.X, pos.Z), pen);
        ulong roll = Rng.Hash(world.Seed, world.Characters.Cold(at)!.PortraitSerial ?? (ulong)at, purpose, (ulong)world.Tick);
        if (away <= PenRadius && Rng.Float(roll) >= GrazeChance) return;

        float angle = Rng.Float(Rng.Hash(roll, 1, 0, 1)) * MathF.Tau;
        float r = MathF.Sqrt(Rng.Float(Rng.Hash(roll, 1, 0, 2))) * PenRadius * 0.5f;
        var goal = pen + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * r;
        if (!MournBar.OpenGround(world, goal, place.Floor)) goal = pen;

        Walk(world, at, Ground(world, goal, place));
    }

    #endregion

    #region Trader

    /// <summary>
    /// The tag that finds his platoon again after a load (<see cref="Platoon.ModTag"/>): "husbandry.beastmaster" in Mourn,
    /// "husbandry.beastmaster.outpost.T" at a settlement.
    /// </summary>
    public string Tag => post.Key is null ? "husbandry.beastmaster" : $"husbandry.beastmaster.{post.Key}";

    /// <summary>
    /// His faction: the Western Hive.
    /// </summary>
    public const string Faction = "18000-gamedata.base";

    /// <summary>
    /// How near his spot in the bar counts as there.
    /// </summary>
    const float CounterReach = 20;

    /// <summary>
    /// How far from his spot he is put straight back instead of walked: past this he has lost his way (a walk to the spot failed and left him
    /// across town), and a walk would fail again.
    /// </summary>
    const float LostReach = 150;

    /// <summary>
    /// Game hours between tries to place him when a try fails.
    /// </summary>
    const double RetryHours = 1;

    /// <summary>
    /// The bar once found (it does not move).
    /// </summary>
    BarPlace? _place;

    /// <summary>
    /// When the next try to place him may run, in game hours.
    /// </summary>
    double _nextTry;

    /// <summary>
    /// The animal packs in his shop; made with the population.
    /// </summary>
    PackStock? _packs;

    /// <summary>
    /// The tag another mod puts on his platoon (<see cref="Platoon.ModTags"/>, under its own id) while it takes him away from the bar, on a walk
    /// (docs/husbandry.md "Taking him for a walk"): he is not walked or put back meanwhile, for <see cref="AwayHours"/> at most.
    /// </summary>
    public const string AwayTag = "husbandry.away";

    /// <summary>
    /// Game hours he may be away before the tags are taken off and he goes back to the bar.
    /// </summary>
    public const double AwayHours = 3;

    /// <summary>
    /// When he was first seen away, in game hours; null while he is not.
    /// </summary>
    double? _awaySince;

    /// <summary>
    /// One check: places him while his place is loaded and he is not in the world yet, holds his loaded squad, keeps him at the bar and his stock in the
    /// pen; his shop sells Beast Capsules only when <paramref name="capsules"/> (the Beast capture setting).
    /// </summary>
    public void Run(World world, RngPurpose purpose, bool capsules = true)
    {
        if (population is null || Place(world) is not { } place) return;

        BringDown(world, place);
        var platoon = world.Platoons.All.FirstOrDefault(p => p.ModTag == Tag) ?? Spawn(world, place);
        if (platoon is null) return;

        PopulationSystem.HoldPlatoon(world, platoon.Id, true);
        if (platoon.SquadId < 0 || world.Squads.Find(platoon.SquadId) is not { } squad || Trader(world, squad) is not { } trader) return;

        if (!Away(platoon.ModTags, world.GameHours, ref _awaySince)) KeepAtBar(world, trader, place);
        KeepStock(world, place, trader, purpose);
        (_packs ??= new PackStock(population.Data, log)).Top(squad, capsules);
    }

    /// <summary>
    /// His place, found once while it is loaded.
    /// </summary>
    BarPlace? Place(World world) => _place ??= post.Find(world, population!.Data, PenRadius);

    /// <summary>
    /// Adds his platoon behind the bar (it loads as the player is near); null when that fails, tried again an hour later.
    /// </summary>
    Platoon? Spawn(World world, BarPlace place)
    {
        if (world.GameHours < _nextTry) return null;

        int faction = population!.Data.FactionIndex(Faction);
        int id = faction < 0 ? -1 : population.SpawnPlatoon(world, faction, HusbandryData.TraderSquad, place.Site.Index, place.Pen, 0, PenRadius);
        if (world.Platoons.Find(id) is not { } platoon)
        {
            _nextTry = world.GameHours + RetryHours;
            log($"husbandry: could not place the Beastmaster at {post.Where} (are its records loaded?); trying again in an hour");
            return null;
        }

        platoon.ModTag = Tag;
        log($"husbandry: the Beastmaster arrives at {post.Where}, his pen at {place.Pen.X:0}, {place.Pen.Y:0}");
        return platoon;
    }

    /// <summary>
    /// The Beastmaster himself: his squad's living member that is no animal; null when he is dead.
    /// </summary>
    static int? Trader(World world, Squad squad)
    {
        var table = world.Characters;
        foreach (var id in squad.Members)
        {
            if (table.TryResolveNext(id, out int s) && table.Cold(s) is { Medical.Dead: false } c && !SquadRegistry.IsAnimal(c)) return s;
        }

        return null;
    }

    /// <summary>
    /// Whether another mod has him away from the bar (<see cref="AwayTag"/> in <paramref name="tags"/>), keeping when that began in
    /// <paramref name="since"/>; past <see cref="AwayHours"/> it takes the tags off and he is back.
    /// </summary>
    internal static bool Away(IDictionary<string, string> tags, double now, ref double? since)
    {
        var holders = tags.Where(t => t.Value == AwayTag).Select(t => t.Key).ToList();
        if (holders.Count == 0)
        {
            since = null;
            return false;
        }

        since ??= now;
        if (now - since < AwayHours) return true;

        foreach (string mod in holders) tags.Remove(mod);
        since = null;
        return false;
    }

    /// <summary>
    /// Walks him back to his spot in the bar whenever he stands idle away from it, and puts him there when he is far from it
    /// out of a fight.
    /// </summary>
    static void KeepAtBar(World world, int trader, BarPlace place)
    {
        var cold = world.Characters.Cold(trader)!;
        var at = world.Characters.Next[trader].Position;
        float away = Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(place.Counter.X, place.Counter.Z));
        if (away > LostReach && !cold.InCombat && !Hitches.Down(cold))
        {
            PutAt(world, trader, place.Counter);
            return;
        }

        if (away <= CounterReach || !Idle(world, trader, cold)) return;

        Walk(world, trader, place.Counter);
    }

    /// <summary>
    /// Walks one of his squad to a point with a move order, which holds the character against its squad's mind until it arrives; the mind takes it
    /// back after (its package lists none, so it stands idle).
    /// </summary>
    static void Walk(World world, int slot, Vector3 point) =>
        world.GiveOrder(world.Characters.IdOf(slot), TaskType.MoveCusOrdered, point: point);

    /// <summary>
    /// Stands a character at a point, on the floor nearest its height there, as the debug menu's teleport does.
    /// </summary>
    static void PutAt(World world, int slot, Vector3 point)
    {
        var table = world.Characters;
        TaskStart.Stand(table, slot);
        table.Next[slot].Position = new Vector3(point.X, world.Walkability.GroundHeight(point.X, point.Z, point.Y), point.Z);
        table.Next[slot].Velocity = Vector3.Zero;
    }

    /// <summary>
    /// Whether a character stands idle and able.
    /// </summary>
    static bool Idle(World world, int slot, CharacterCold cold) =>
        !Hitches.Down(cold) && (CharacterTask)world.Characters.Next[slot].Task == CharacterTask.Idle;

    #endregion

    #region Saving and the debug view

    /// <summary>
    /// Writes the pen's places.
    /// </summary>
    public void Write(BinaryWriter w)
    {
        w.Write(Slots.Count);
        foreach (var slot in Slots)
        {
            w.Write(slot.Serial);
            w.Write(slot.RefillAt);
        }
    }

    /// <summary>
    /// Reads the pen's places (a count that does not match today's places is skipped).
    /// </summary>
    public void Read(BinaryReader r)
    {
        int count = r.ReadInt32();
        for (int k = 0; k < count; k++)
        {
            uint serial = r.ReadUInt32();
            double refill = r.ReadDouble();
            if (k >= Slots.Count) continue;

            Slots[k].Serial = serial;
            Slots[k].RefillAt = refill;
        }
    }

    /// <summary>
    /// Adds the pen's places to the state hash.
    /// </summary>
    public void Hash(ref StateHasher hasher)
    {
        foreach (var slot in Slots)
        {
            hasher.Add(slot.Serial);
            hasher.Add(slot.RefillAt);
        }
    }

    /// <summary>
    /// The debug view: where the bar and pen are, and each place.
    /// </summary>
    public string Describe(World world)
    {
        if (_place is not { } place) return $"Beastmaster at {post.Where}: not found yet (go there).";

        var text = new StringBuilder($"Beastmaster at {post.Where}: pen at {place.Pen.X:0}, {place.Pen.Y:0}");
        text.AppendLine(world.Platoons.All.Any(p => p.ModTag == Tag) ? "" : " (not placed yet)");
        foreach (var slot in Slots)
        {
            string state = slot.Serial != 0 ? "in the pen" : slot.RefillAt < 0 ? "filling" : $"sold, back at hour {slot.RefillAt:0}";
            text.AppendLine($"  {Kinds[slot.Kind].Name} ({(slot.Female ? "female" : "male")}): {state}");
        }

        return text.ToString();
    }

    #endregion
}
