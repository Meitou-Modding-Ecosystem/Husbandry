using System.Collections.Frozen;
using System.Globalization;
using System.Numerics;
using System.Text;
using AnimalBehaviors;
using GutenStructure.Localisation;
using Husbandry.Training;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Session;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace Husbandry.Capsules;

/// <summary>
/// What a click on a filled capsule does (<see cref="CapsuleSystem.Decide"/>).
/// </summary>
public enum CapsuleAction
{
    /// <summary>
    /// The capsule's beast is gone for good: it becomes an empty capsule.
    /// </summary>
    Empty,
    /// <summary>
    /// The capsule was used too recently (a summon or recall is still settling, or the game is paused): nothing happens.
    /// </summary>
    Wait,
    /// <summary>
    /// The beast went in less than <see cref="CapsuleSystem.RedeployTicks"/> ago: it rests there a while longer, and nothing happens.
    /// </summary>
    Resting,
    /// <summary>
    /// The beast is inside: it comes out.
    /// </summary>
    Summon,
    /// <summary>
    /// The beast is out: it goes back in.
    /// </summary>
    Recall,
}

/// <summary>
/// A beast bound to a filled capsule: the beast as last stored, the lasting id of its body while it is out (none while inside), the tick the
/// capsule was last used and the tick the beast last went in.
/// </summary>
public sealed class BoundBeast(StoredBeast beast)
{
    /// <summary>
    /// The beast as it was when it last went in.
    /// </summary>
    public StoredBeast Beast { get; set; } = beast;

    /// <summary>
    /// Its body's lasting id while it is out; none while it is inside.
    /// </summary>
    public LastingId Out { get; set; }

    /// <summary>
    /// The tick the capsule last summoned or recalled it; long.MinValue never.
    /// </summary>
    public long UsedAt { get; set; } = long.MinValue;

    /// <summary>
    /// The tick the beast last went in (caught or recalled), for its rest (<see cref="CapsuleSystem.RedeployTicks"/>) and its healing inside;
    /// long.MinValue unknown (an older save's beast).
    /// </summary>
    public long InAt { get; set; } = long.MinValue;
}

/// <summary>
/// What a capsule's tooltip shows of its beast (<see cref="CapsuleTooltip"/>), published for the host's thread.
/// </summary>
public sealed record BeastView(StoredBeast Beast, bool Out);

/// <summary>
/// Beast Capsules (docs/husbandry.md "Beast Capsules"). An empty capsule catches a beast (thrown, <see cref="CapsuleThrows"/>, or right-clicked
/// next to it): the beast leaves the world and a filled capsule bound to it drops where it lay. Right-clicking the filled capsule calls the beast
/// out as one of the player's, with the same name, sex, stats, skills and traits; right-clicking it again calls that same beast back in. A capsule
/// acts at most once per <see cref="SettleTicks"/>, so a second click before the first has settled (or any while paused) does nothing. A filled
/// capsule's <see cref="ItemInstance.ModTag"/> holds its key; the beasts are saved in the mod's sidecar. A catch of a beast not the player's
/// fails at the capsule's chance (<see cref="Chances"/>, <see cref="Escapes"/>). Item uses run in the player system's serial step; the rest in
/// serial steps.
/// </summary>
/// <param name="chances">
/// Each empty capsule item's capture chance by record id (<see cref="CapsuleData.Chances"/>); null for the Beast Capsule alone.
/// </param>
/// <param name="purpose">
/// The purpose of the capture rolls.
/// </param>
public sealed class CapsuleSystem(
    PopulationSystem? population,
    Sexes sexes,
    AnimalRegistry registry,
    Action<string> log,
    IReadOnlyDictionary<string, float>? chances = null,
    RngPurpose purpose = default)
{
    /// <summary>
    /// The salt of the capture roll.
    /// </summary>
    const ulong EscapeSalt = 0xCA75;

    /// <summary>
    /// What the blood of a beast that breaks free is brought up to, at least: just above where it would stay down.
    /// </summary>
    const float FreedBlood = 1;

    /// <summary>
    /// Each empty capsule item's capture chance (0 to 1) by record id.
    /// </summary>
    public IReadOnlyDictionary<string, float> Chances { get; } =
        chances ?? new Dictionary<string, float> { [HusbandryData.Capsule] = CapsuleData.CaptureChance };

    /// <summary>
    /// The start of a filled capsule's tag; its key follows.
    /// </summary>
    public const string TagPrefix = "husbandry.capsule:";

    /// <summary>
    /// What a character says when the Beast capture setting is off and it tries to catch or call back a beast.
    /// </summary>
    public const string CaptureOff = "Beast capture is turned off";

    /// <summary>
    /// Whether beasts may be caught and called back in (the Beast capture setting, docs/husbandry.md "Settings"); off, a capsule's beast can still
    /// come out. Set at each slow world from the settings.
    /// </summary>
    public bool CaptureOn { get; set; } = true;

    /// <summary>
    /// How near the character an animal must be to be caught by a right click, in game units.
    /// </summary>
    public const float CatchReach = 40;

    /// <summary>
    /// How near the character a beast that is out must be to be called back, in game units (30 m).
    /// </summary>
    public const float RecallReach = 300;

    /// <summary>
    /// How far from the character a summoned animal comes out.
    /// </summary>
    const float SummonDistance = 15;

    /// <summary>
    /// How long after a summon or recall the capsule does nothing, in ticks (one second): the beast is still appearing or leaving.
    /// </summary>
    public const int SettleTicks = 30;

    /// <summary>
    /// How long a beast stays in its capsule after it went in before it can come out again, in ticks (20 seconds of game time).
    /// </summary>
    public const int RedeployTicks = 20 * (int)SimulationClock.TickRate;

    /// <summary>
    /// The beasts by key.
    /// </summary>
    readonly SortedDictionary<int, BoundBeast> _bound = [];

    /// <summary>
    /// The bodies that went into a capsule this tick, taken out of the world at the slow world (<see cref="Settle"/>): an item use runs in the
    /// inputs phase, where the engine refuses removals (<c>CharacterTable.Remove</c> throws there).
    /// </summary>
    readonly List<(CharacterId Id, CharacterCold Cold)> _leaving = [];

    /// <summary>
    /// The beasts by key as of the last change, for the tooltips (host's thread).
    /// </summary>
    volatile FrozenDictionary<int, BeastView> _views = FrozenDictionary<int, BeastView>.Empty;

    /// <summary>
    /// The next key.
    /// </summary>
    int _nextKey = 1;

    /// <summary>
    /// Whether a capsule holds a beast: a filled capsule, or an old save's capsule carrying a key.
    /// </summary>
    public static bool Full(ItemInstance capsule) => capsule.Record == HusbandryData.FilledCapsule || Key(capsule.ModTag) is not null;

    /// <summary>
    /// Whether an item is an empty capsule: one of the capsule items (<see cref="Chances"/>) holding no beast.
    /// </summary>
    public bool Empty(ItemInstance item) => Chances.ContainsKey(item.Record) && !Full(item);

    /// <summary>
    /// The key a tag holds, or null.
    /// </summary>
    public static int? Key(string tag) =>
        tag.StartsWith(TagPrefix, StringComparison.Ordinal)
        && int.TryParse(tag.AsSpan(TagPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int key)
            ? key
            : null;

    /// <summary>
    /// The tooltip's view of a capsule's beast by its tag, or null (host's thread).
    /// </summary>
    public BeastView? View(string tag) => Key(tag) is { } key ? _views.GetValueOrDefault(key) : null;

    /// <summary>
    /// Every bound beast's view by capsule key, as last published (for the view that crosses to other machines).
    /// </summary>
    public IReadOnlyDictionary<int, BeastView> Views => _views;

    /// <summary>
    /// A capsule's beast by its tag in <paramref name="views"/>, or null.
    /// </summary>
    public static BeastView? View(IReadOnlyDictionary<int, BeastView> views, string tag) => Key(tag) is { } key ? views.GetValueOrDefault(key) : null;

    /// <summary>
    /// What a click on a filled capsule does now: nothing within <see cref="SettleTicks"/> of its last use, else a summon while the beast is inside
    /// (once it has rested <see cref="RedeployTicks"/>), a recall while it is out, and an empty capsule when no beast is bound to it.
    /// </summary>
    public static CapsuleAction Decide(BoundBeast? bound, long tick)
    {
        if (bound is null) return CapsuleAction.Empty;
        if (bound.UsedAt != long.MinValue && tick - bound.UsedAt < SettleTicks) return CapsuleAction.Wait;
        if (!bound.Out.IsNone) return CapsuleAction.Recall;

        return RestTicks(bound, tick) > 0 ? CapsuleAction.Resting : CapsuleAction.Summon;
    }

    /// <summary>
    /// The ticks a beast inside its capsule must still rest before it can come out (<see cref="RedeployTicks"/>); 0 when it may.
    /// </summary>
    public static long RestTicks(BoundBeast bound, long tick) =>
        bound.InAt == long.MinValue ? 0 : Math.Max(0, bound.InAt + RedeployTicks - tick);

    /// <summary>
    /// A right click on a capsule in a character's own inventory: a filled one summons or recalls its beast, an empty one catches the nearest
    /// catchable beast beside the character. Always used.
    /// </summary>
    public bool Use(ItemUse use)
    {
        var world = use.World;
        if (!world.Characters.TryResolveNext(use.User, out int slot)) return true;

        if (Full(use.Item)) Click(world, slot, use.Item, use.Inventory);
        else Catch(world, slot, use.Item, use.Inventory);

        Publish();
        return true;
    }

    /// <summary>
    /// A click on a filled capsule (<see cref="Decide"/>).
    /// </summary>
    void Click(World world, int user, ItemInstance capsule, Inventory inventory)
    {
        int? key = Key(capsule.ModTag);
        var bound = key is { } k ? _bound.GetValueOrDefault(k) : null;
        switch (Decide(bound, world.Tick))
        {
            case CapsuleAction.Empty:
                Emptied(world, user, capsule, inventory);
                break;
            case CapsuleAction.Wait:
                AnimalWork.Say(world, user, "Wait a moment");
                break;
            case CapsuleAction.Resting:
                Rests(world, user, bound!);
                break;
            case CapsuleAction.Summon:
                Summon(world, user, key!.Value, bound!);
                break;
            case CapsuleAction.Recall:
                Recall(world, user, key!.Value, bound!);
                break;
        }

        if (_bound.ContainsKey(key ?? 0) && capsule.Record != HusbandryData.FilledCapsule) Refill(world, user, capsule, inventory);
    }

    #region Catching

    /// <summary>
    /// A right click on an empty capsule: puts the nearest catchable beast beside the character in it; with none, says why (an animal in reach that
    /// already has a capsule, or nothing in reach).
    /// </summary>
    void Catch(World world, int user, ItemInstance capsule, Inventory inventory)
    {
        if (!CaptureOn)
        {
            AnimalWork.Say(world, user, CaptureOff);
            return;
        }

        if (Target(world, user) is { } target)
        {
            CatchOrFree(world, user, capsule, inventory, target);
            return;
        }

        if (Nearest(world, user, c => Packed(c) && MayHold(c)) is { } packed)
            AnimalWork.Say(world, user, ModText.Format("Take {1}'s backpack off first", world.Characters.Cold(packed)!.Name));
        else if (Nearest(world, user, c => IsOut(c.LastingId)) is { } bound)
            AnimalWork.Say(world, user, ModText.Format("{1} already has a Beast Capsule", world.Characters.Cold(bound)!.Name));
        else AnimalWork.Say(world, user, "Nothing to catch: stand next to one of your animals, or knock a beast out");
    }

    /// <summary>
    /// Catches the beast a thrown capsule hit (<see cref="CapsuleThrows"/>): as a right click beside it would.
    /// </summary>
    public void CatchThrown(World world, int user, ItemInstance capsule, Inventory inventory, int target)
    {
        CatchOrFree(world, user, capsule, inventory, target);
        Publish();
    }

    /// <summary>
    /// Catches the beast (<see cref="Put"/>), unless it escapes (<see cref="Escapes"/>): then it breaks free (<see cref="Free"/>) and the capsule
    /// is used up all the same.
    /// </summary>
    void CatchOrFree(World world, int user, ItemInstance capsule, Inventory inventory, int target)
    {
        var table = world.Characters;
        if (!Escapes(world, capsule.Record, table.IdOf(target), table.Cold(target)!))
        {
            Put(world, user, capsule, inventory, target);
            return;
        }

        UseOne(capsule, inventory);
        Free(world, user, target);
    }

    /// <summary>
    /// Whether a beast escapes a capsule: one not the player's, at one minus the capsule item's chance (<see cref="Chances"/>), rolled from the
    /// world's seed, the beast and the tick. The player's own never escape.
    /// </summary>
    public bool Escapes(World world, string capsule, CharacterId beast, CharacterCold cold)
    {
        if (cold.IsPlayer) return false;

        ulong entity = ((ulong)(uint)beast.Slot << 32) | (uint)beast.Generation;
        float roll = Rng.Float(Rng.Hash(world.Seed, entity, purpose, EscapeSalt ^ (ulong)world.Tick));
        return roll >= Chances.GetValueOrDefault(capsule, CapsuleData.CaptureChance);
    }

    /// <summary>
    /// The beast breaks free: its knock-out ends, its blood comes up to at least <see cref="FreedBlood"/> and every part is healed to at least half
    /// its maximum (<see cref="HealToHalf"/>).
    /// </summary>
    static void Free(World world, int user, int beast)
    {
        var cold = world.Characters.Cold(beast)!;
        if (cold.Medical is not { } medical) return;

        medical.KoTimer = 0;
        medical.Blood = Math.Max(medical.Blood, FreedBlood);
        foreach (var part in medical.Parts) HealToHalf(part);

        AnimalWork.Say(world, user, ModText.Format("{1} broke free!", cold.Name));
    }

    /// <summary>
    /// Brings a part's health (flesh - stun + rig) up to half its maximum, its stun first, then its flesh; a part already there, a crushed part
    /// (it does not heal) and a stump are left alone.
    /// </summary>
    public static void HealToHalf(HealthPart part)
    {
        if (part.Limb is LimbState.Crushed or LimbState.Stump) return;

        float lack = part.MaxHp / 2 - (part.Flesh - part.Stun + part.Rig);
        if (lack <= 0) return;

        float unstun = Math.Min(part.Stun, lack);
        part.Stun -= unstun;
        part.Flesh += lack - unstun;
    }

    /// <summary>
    /// Binds a beast to a new filled capsule, which drops where it lay, uses up one empty capsule of the stack and takes the beast out of the world.
    /// </summary>
    void Put(World world, int user, ItemInstance capsule, Inventory inventory, int target)
    {
        var table = world.Characters;
        var cold = table.Cold(target)!;
        var at = table.Next[target].Position;
        if (population?.Data.Items.Create(HusbandryData.FilledCapsule) is not { } filled) return;

        int key = _nextKey++;
        _bound[key] = new BoundBeast(StoredBeast.Take(world, table.IdOf(target), cold, sexes.Female(cold))) { InAt = world.Tick };
        filled.ModTag = Tag(key);
        UseOne(capsule, inventory);
        world.GroundItems.Drop(filled, at, 0);

        AnimalWork.Say(world, user, ModText.Format("Caught {1}!", cold.Name));
        log($"husbandry: {table.Cold(user)!.Name} caught {cold.Name} ({cold.RecordId}) in capsule {key}");
        GoIn(world, target);
    }

    /// <summary>
    /// The nearest animal within reach that the user may catch (<see cref="CatchableBy"/>).
    /// </summary>
    int? Target(World world, int user)
    {
        int faction = world.Characters.Cold(user)!.Faction;
        return Nearest(world, user, c => CatchableBy(c, faction));
    }

    /// <summary>
    /// The nearest living character other than the user within <see cref="CatchReach"/> that <paramref name="fits"/>.
    /// </summary>
    static int? Nearest(World world, int user, Func<CharacterCold, bool> fits)
    {
        var table = world.Characters;
        var at = table.Next[user].Position;
        int? best = null;
        float bestDistance = CatchReach;
        for (int s = 0; s < table.HighWater; s++)
        {
            if (s == user || !table.Next[s].Alive || table.Cold(s) is not { Medical.Dead: false } c || !fits(c)) continue;

            float d = Vector3.Distance(table.Next[s].Position, at);
            if (d > bestDistance) continue;

            best = s;
            bestDistance = d;
        }

        return best;
    }

    /// <summary>
    /// Whether an animal may be caught now (never with <see cref="CaptureOn"/> off): one of the player's whose race supports summoning, or a knocked-out one whose race supports taming
    /// (docs/husbandry.md "Supported animals"); never one carried, one wearing a backpack, nor one already out of a capsule (its own capsule calls
    /// it back).
    /// </summary>
    public bool Catchable(CharacterCold c) => CaptureOn && !Packed(c) && MayHold(c);

    /// <summary>
    /// <see cref="Catchable"/> by a character of <paramref name="faction"/>: a played faction's own animal only by its own faction (docs/husbandry.md
    /// "Multiplayer"), so one clan can't take another's.
    /// </summary>
    public bool CatchableBy(CharacterCold c, int faction) => Catchable(c) && (!c.IsPlayer || c.Faction == faction);

    /// <summary>
    /// <see cref="Catchable"/> but for the backpack.
    /// </summary>
    bool MayHold(CharacterCold c)
    {
        if (!c.CarriedBy.IsNone || IsOut(c.LastingId) || Leaving(c)) return false;
        if (c.IsPlayer) return registry.Supports(c, AnimalSupport.Summoning);

        return c.Medical is { Unconscious: true } && registry.Supports(c, AnimalSupport.Taming);
    }

    /// <summary>
    /// Whether an animal wears a backpack: it must come off before the animal goes into a capsule.
    /// </summary>
    static bool Packed(CharacterCold c) => c.Inventory?.Backpack is not null;

    /// <summary>
    /// Whether a body is a capsule's beast that is out.
    /// </summary>
    bool IsOut(LastingId id) => !id.IsNone && _bound.Values.Any(b => b.Out == id);

    /// <summary>
    /// Takes one capsule off a stack, or the capsule itself when it is the last.
    /// </summary>
    static void UseOne(ItemInstance capsule, Inventory inventory)
    {
        if (capsule.Quantity > 1) capsule.Quantity -= 1;
        else inventory.Remove(capsule);
    }

    /// <summary>
    /// A body going into its capsule: what it carries goes with it (an animal wearing no backpack carries only what its body is made with, such
    /// as the leather its race drops when butchered, and a summon makes that again), its sex leaves the table and it leaves the world at the slow
    /// world (<see cref="Leave"/>).
    /// </summary>
    internal void GoIn(World world, int slot)
    {
        var cold = world.Characters.Cold(slot)!;
        if (cold.Inventory is { } inv)
        {
            foreach (var item in inv.All().ToList()) inv.Remove(item);
        }

        if (cold.PortraitSerial is { } serial) sexes.Assigned.Remove(serial);
        Leave(world, slot);
    }

    /// <summary>
    /// Marks a character to leave the world at the slow world (<see cref="Settle"/>); until then it can't be caught again.
    /// </summary>
    internal void Leave(World world, int slot) => _leaving.Add((world.Characters.IdOf(slot), world.Characters.Cold(slot)!));

    /// <summary>
    /// The serial slow-world step: takes the bodies that went into a capsule out of the world, as the engine removes a fed corpse.
    /// </summary>
    public void Settle(World world)
    {
        foreach (var (id, _) in _leaving)
        {
            if (!world.Characters.TryResolveNext(id, out _)) continue;

            world.Uniques.Left(id);
            world.Characters.Remove(id);
        }

        _leaving.Clear();
    }

    /// <summary>
    /// Whether a body went into a capsule this tick and has yet to leave the world.
    /// </summary>
    bool Leaving(CharacterCold c) => _leaving.Exists(l => ReferenceEquals(l.Cold, c));

    #endregion

    #region Summoning and recalling

    /// <summary>
    /// Brings the beast out beside the user as one of the player's, in the user's squad; the capsule stays bound to it.
    /// </summary>
    void Summon(World world, int user, int key, BoundBeast bound)
    {
        var table = world.Characters;
        var beast = bound.Beast;
        var at = table.Next[user].Position;
        var spot = new Vector2(at.X + SummonDistance, at.Z);
        var id = population?.SpawnIntoPlayerSquad(world, table.Cold(user)!.SquadId, beast.Record, spot, beast.Age) ?? CharacterId.None;
        if (id.IsNone || !table.TryResolveNext(id, out int slot))
        {
            AnimalWork.Say(world, user, "It won't come out here (squad full, or no room)");
            return;
        }

        var cold = table.Cold(slot)!;
        beast.Restore(world, id, cold);
        Heal(world, cold, bound);
        if (cold.PortraitSerial is { } serial) sexes.Assigned[serial] = beast.Female;
        bound.Out = world.LastingIds.GetOrGive(id);
        bound.UsedAt = world.Tick;
        AnimalWork.Say(world, slot, ModText.Format("{1}, come out!", beast.Name));
        log($"husbandry: capsule {key} summoned {beast.Name}");
    }

    /// <summary>
    /// Calls the capsule's beast back in when it is within <see cref="RecallReach"/> of the user, keeping its stats, skills, traits and mod tags
    /// as they are now; a beast that died or is gone for good leaves the capsule empty.
    /// </summary>
    void Recall(World world, int user, int key, BoundBeast bound)
    {
        if (!CaptureOn)
        {
            AnimalWork.Say(world, user, CaptureOff);
            return;
        }

        var table = world.Characters;
        var id = world.LastingIds.Find(bound.Out);
        if (!table.TryResolveNext(id, out int slot) || table.Cold(slot) is not { } cold)
        {
            if (!world.LastingIds.KeptIds().Contains(bound.Out)) Lost(world, user, key, bound);
            else AnimalWork.Say(world, user, ModText.Format("{1} is too far away to call back", bound.Beast.Name));
            return;
        }

        // A corpse still lying in the world is kept, so it is told apart here, not by the kept ids.
        if (cold.Medical is { Dead: true })
        {
            Lost(world, user, key, bound);
            return;
        }

        if (Vector3.Distance(table.Next[slot].Position, table.Next[user].Position) > RecallReach)
        {
            AnimalWork.Say(world, user, ModText.Format("{1} is too far away to call back", cold.Name));
            return;
        }

        bound.Beast = StoredBeast.Take(world, id, cold, sexes.Female(cold));
        bound.Out = default;
        bound.UsedAt = world.Tick;
        bound.InAt = world.Tick;

        AnimalWork.Say(world, user, ModText.Format("{1}, come back!", cold.Name));
        log($"husbandry: capsule {key} recalled {cold.Name}");
        GoIn(world, slot);
    }

    /// <summary>
    /// A summon before the beast has rested <see cref="RedeployTicks"/>: says how many seconds are left.
    /// </summary>
    static void Rests(World world, int user, BoundBeast bound)
    {
        long seconds = (RestTicks(bound, world.Tick) + SettleTicks - 1) / SettleTicks;
        AnimalWork.Say(world, user, ModText.Format("{1} is resting in the capsule for {2} more seconds", bound.Beast.Name,
            seconds.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// Gives a summoned body the beast's health as it went in, healed for its time inside (<see cref="StoredHealth.Recover"/>); a beast kept
    /// without its health (an older save's) comes out as the body was made, fully healed.
    /// </summary>
    void Heal(World world, CharacterCold cold, BoundBeast bound)
    {
        if (bound.Beast.Health is not { } health || cold.Medical is not { } medical) return;

        health.Restore(medical);
        if (bound.InAt == long.MinValue || population is null || cold.Race is not { } race) return;

        var bodies = population.Data.Bodies;
        var context = new MedicalContext(bodies.Constants, bodies.Options, race)
        {
            Toughness = cold.Stats?.ScaledToughness ?? 1,
            Strength = cold.Stats?.Strength ?? 50,
            Resting = true,
        };
        StoredHealth.Recover(medical, (world.Tick - bound.InAt) * BodySystem.HoursPerTick, context);
    }

    /// <summary>
    /// The beast died or is gone for good: the capsule is unbound (it becomes empty at its next click).
    /// </summary>
    void Lost(World world, int user, int key, BoundBeast bound)
    {
        _bound.Remove(key);
        AnimalWork.Say(world, user, ModText.Format("{1} is gone; the capsule is empty", bound.Beast.Name));
        log($"husbandry: capsule {key} lost {bound.Beast.Name}");
    }

    /// <summary>
    /// A filled capsule with no beast bound to it becomes an empty capsule in the same inventory (on the ground when it has no room).
    /// </summary>
    void Emptied(World world, int user, ItemInstance capsule, Inventory inventory)
    {
        inventory.Remove(capsule);
        if (population?.Data.Items.Create(HusbandryData.Capsule) is not { } empty) return;

        if (!inventory.Add(empty)) world.GroundItems.Drop(empty, world.Characters.Next[user].Position, 0);
    }

    /// <summary>
    /// An older save's full capsule (the empty record with a key) becomes a filled capsule with the same key, in the same inventory.
    /// </summary>
    void Refill(World world, int user, ItemInstance capsule, Inventory inventory)
    {
        if (population?.Data.Items.Create(HusbandryData.FilledCapsule) is not { } filled) return;

        filled.ModTag = capsule.ModTag;
        UseOne(capsule, inventory);
        if (!inventory.Add(filled)) world.GroundItems.Drop(filled, world.Characters.Next[user].Position, 0);
    }

    /// <summary>
    /// A filled capsule's tag for a key.
    /// </summary>
    static string Tag(int key) => TagPrefix + key.ToString(CultureInfo.InvariantCulture);

    #endregion

    #region Saving, the views and the debug row

    /// <summary>
    /// Publishes the tooltips' views; a serial step calls it after each change, and once a load has read the beasts.
    /// </summary>
    public void Publish() => _views = _bound.ToFrozenDictionary(b => b.Key, b => new BeastView(b.Value.Beast, !b.Value.Out.IsNone));

    /// <summary>
    /// Writes the beasts (sidecar version 9). <paramref name="now"/>: the world's tick. The times a beast went in and its capsule was last used are
    /// written as ticks before it, since a loaded world counts its ticks from 0 again.
    /// </summary>
    public void Write(BinaryWriter w, long now)
    {
        w.Write(_nextKey);
        w.Write(_bound.Count);
        foreach (var (key, bound) in _bound)
        {
            w.Write(key);
            bound.Beast.Write(w);
            w.Write(bound.Out.Value);
            w.Write(Ago(bound.InAt, now));
            w.Write(Ago(bound.UsedAt, now));
        }
    }

    /// <summary>
    /// Reads them back into a world at tick 0 (a load); before version 6 every beast was inside its capsule, and before version 8 none had a time
    /// it went in. A version 8 sidecar kept that time as the tick of the world it was saved from, which a loaded world does not count from: such
    /// a beast is taken to have gone in as the save loaded.
    /// </summary>
    public void Read(BinaryReader r, int version)
    {
        _bound.Clear();
        _nextKey = r.ReadInt32();
        int count = r.ReadInt32();
        for (int k = 0; k < count; k++)
        {
            int key = r.ReadInt32();
            var bound = new BoundBeast(StoredBeast.Read(r, version));
            if (version >= 6) bound.Out = new LastingId(r.ReadUInt64());
            if (version == 8) bound.InAt = r.ReadInt64() == long.MinValue ? long.MinValue : 0;
            if (version >= 9) bound.InAt = Since(r.ReadInt64());
            if (version >= 9) bound.UsedAt = Since(r.ReadInt64());
            _bound[key] = bound;
        }

        Publish();
    }

    /// <summary>
    /// A tick as the ticks before <paramref name="now"/>; long.MinValue (never) stays.
    /// </summary>
    static long Ago(long tick, long now) => tick == long.MinValue ? long.MinValue : now - tick;

    /// <summary>
    /// The tick of a loaded world (it starts at 0) that lies <paramref name="ago"/> ticks back; long.MinValue (never) stays.
    /// </summary>
    static long Since(long ago) => ago == long.MinValue ? long.MinValue : -ago;

    /// <summary>
    /// The beast bound to a capsule key, or null.
    /// </summary>
    internal BoundBeast? Bound(int key) => _bound.GetValueOrDefault(key);

    /// <summary>
    /// Adds them to the state hash.
    /// </summary>
    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(_nextKey);
        hasher.Add(_bound.Count);
        foreach (var (key, bound) in _bound)
        {
            hasher.Add(key);
            hasher.Add(bound.Out.Value);
            hasher.Add(bound.UsedAt);
            hasher.Add(bound.InAt);
            bound.Beast.Hash(ref hasher);
        }
    }

    /// <summary>
    /// The debug view: each bound beast.
    /// </summary>
    public string Describe()
    {
        if (_bound.Count == 0) return "No animals in capsules.";

        var text = new StringBuilder();
        foreach (var (key, bound) in _bound)
        {
            var beast = bound.Beast;
            string sex = beast.Female ? "female" : "male";
            string where = bound.Out.IsNone ? "inside" : "out";
            text.AppendLine($"Capsule {key}: {beast.Name} ({beast.Kind}, {sex}, age {beast.Age:0.00}, {where})");
        }

        return text.ToString();
    }

    #endregion
}
