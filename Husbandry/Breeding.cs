using System.Numerics;
using AnimalBehaviors;
using GutenStructure.Localisation;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace Husbandry;

/// <summary>
/// Breeding at the posts (docs/husbandry.md "Breeding"). Hitched adults of one race at one post pair up: a female and a male standing in its pen
/// (Animal Behaviors' pen radius) that are both off cooldown try for a pup, and the try puts both on cooldown for <see cref="HusbandrySettings.DaysBetweenTries"/> game days. The cooldown is
/// each animal's own and keeps running whatever it does: knocked out, unhitched, at another post or fighting. The chance follows the hungrier of
/// the pair. A pup is born beside the mother: her record, aged <see cref="NewbornAge"/>, in her squad, hitched to her post when it has room
/// (Animal Behaviors' hitch capacity), else left unhitched with a warning.
/// </summary>
public sealed class Breeding(RngPurpose purpose, IAnimalState animals, AnimalRegistry registry, Action<string> log)
{
    /// <summary>
    /// A newborn's age (a "Pup" until 0.4).
    /// </summary>
    public const float NewbornAge = 0.05f;

    /// <summary>
    /// How far from the mother the pup is born, in game units.
    /// </summary>
    const float BirthOffset = 12;

    /// <summary>
    /// The counter salt of a try's roll.
    /// </summary>
    const ulong TrySalt = 0xB12D;

    /// <summary>
    /// Each animal on cooldown: the game hour it may try again, by its portrait serial. An animal not listed is off cooldown.
    /// </summary>
    public SortedDictionary<uint, double> ReadyAt { get; } = [];

    /// <summary>
    /// A line for each try since the last call (for the debug row).
    /// </summary>
    public List<string> Recent { get; } = [];

    /// <summary>
    /// One pass over the hitched animals: ended cooldowns dropped, then every ready pair in its post's pen of <paramref name="penRadius"/> tries
    /// (all pairs there, cooldowns or not, when <paramref name="now"/>). Serial step.
    /// </summary>
    public void Run(World world, List<Hitched> hitched, HusbandrySettings settings, PopulationSystem? population, bool now, float penRadius)
    {
        double hours = world.GameHours;
        foreach (uint done in ReadyAt.Where(e => e.Value <= hours).Select(e => e.Key).ToList()) ReadyAt.Remove(done);

        double period = settings.DaysBetweenTries * 24.0;
        foreach (var group in Groups(world, hitched, penRadius))
        {
            var females = Breeders(group, female: true);
            var males = Breeders(group, female: false);
            foreach (var (f, m) in Match(females, males, now ? null : ReadyAt))
            {
                ReadyAt[females[f].Serial] = hours + period;
                ReadyAt[males[m].Serial] = hours + period;
                Try(world, group[females[f].Index], group[males[m].Index], settings, population);
            }
        }
    }

    /// <summary>
    /// The females or the males of a group as <see cref="Match"/> reads them, in group order.
    /// </summary>
    List<Breeder> Breeders(List<Hitched> group, bool female) =>
        Enumerable.Range(0, group.Count)
            .Where(i => animals.Sexes.Female(group[i].Cold) == female)
            .Select(i => new Breeder(i, group[i].Cold.PortraitSerial!.Value, Hitches.Hunger(group[i].Cold)))
            .ToList();

    /// <summary>
    /// The pairs that try, as indexes into <paramref name="females"/> and <paramref name="males"/>: in order, each female off cooldown takes the
    /// best-fed male off cooldown that no earlier female took. With no cooldowns given (try breeding now) every animal counts as off cooldown.
    /// </summary>
    public static List<(int Female, int Male)> Match(List<Breeder> females, List<Breeder> males, IReadOnlyDictionary<uint, double>? readyAt)
    {
        var free = Enumerable.Range(0, males.Count).Where(m => readyAt is null || !readyAt.ContainsKey(males[m].Serial)).ToList();
        var pairs = new List<(int, int)>();
        for (int f = 0; f < females.Count && free.Count > 0; f++)
        {
            if (readyAt is not null && readyAt.ContainsKey(females[f].Serial)) continue;

            int best = free.MaxBy(m => males[m].Hunger);
            free.Remove(best);
            pairs.Add((f, best));
        }

        return pairs;
    }

    /// <summary>
    /// The adults that can breed (of a race that supports it: docs/husbandry.md "Supported animals") standing in their post's pen, grouped by post
    /// and race. A hitched animal away from its post (following its squad on the road) does not breed: its pup would be born far from the post
    /// and walk there alone (Husbandry #175).
    /// </summary>
    IEnumerable<List<Hitched>> Groups(World world, List<Hitched> hitched, float penRadius) =>
        hitched
            .Where(h => CanBreed(h) && InPen(world.Characters.Next[h.Slot].Position, h.Post.Position, penRadius))
            .GroupBy(h => (h.Post.Id, h.Cold.Race!.StringId))
            .Select(g => g.ToList());

    /// <summary>
    /// Whether a hitched animal may try: a supported race, adult, with a portrait serial, and up.
    /// </summary>
    bool CanBreed(Hitched h) =>
        registry.Supports(h.Cold, AnimalSupport.Breeding) && Hitches.Adult(h.Cold) && h.Cold.PortraitSerial is not null && !Hitches.Down(h.Cold);

    /// <summary>
    /// Whether a spot lies in the pen of a post at <paramref name="post"/>: within <paramref name="penRadius"/> on the ground plane, as the pen
    /// measures (Animal Behaviors' <c>Pens</c>).
    /// </summary>
    public static bool InPen(Vector3 at, Vector3 post, float penRadius) =>
        Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(post.X, post.Z)) <= penRadius;

    /// <summary>
    /// The chance in percent for the hungrier parent's hunger.
    /// </summary>
    public static int Chance(float hunger, HusbandrySettings settings) =>
        hunger >= 2 ? settings.ChanceWellFed : hunger >= 1 ? settings.ChanceHungry : settings.ChanceStarving;

    /// <summary>
    /// One try of a pair: the roll, and on success the birth.
    /// </summary>
    void Try(World world, Hitched female, Hitched male, HusbandrySettings settings, PopulationSystem? population)
    {
        float hunger = Math.Min(Hitches.Hunger(female.Cold), Hitches.Hunger(male.Cold));
        int chance = Chance(hunger, settings);
        uint serial = female.Cold.PortraitSerial!.Value;
        float roll = Rng.Float(Rng.Hash(world.Seed, serial, purpose, TrySalt ^ (ulong)world.Tick)) * 100;
        bool success = roll < chance;

        Note($"{female.Cold.Name} and {male.Cold.Name} ({Hitches.Fed(hunger)}, {chance}%): {(success ? "a pup" : "no luck")}");
        if (success) Birth(world, female, population);
    }

    /// <summary>
    /// A pup beside its mother, hitched to her post, and the news.
    /// </summary>
    void Birth(World world, Hitched mother, PopulationSystem? population)
    {
        var at = world.Characters.Next[mother.Slot].Position;
        var spot = new Vector2(at.X + BirthOffset, at.Z);
        var pup = population?.SpawnIntoPlayerSquad(world, mother.Cold.SquadId, mother.Cold.RecordId, spot, NewbornAge) ?? CharacterId.None;
        if (pup.IsNone || !world.Characters.TryResolveNext(pup, out int slot) || world.Characters.Cold(slot) is not { } cold)
        {
            Note($"{mother.Cold.Name} could not give birth: the squad is gone or full, or the faction is full");
            return;
        }

        world.Post(ModText.Format("{1} has given birth to a pup at the hitching post.", mother.Cold.Name));
        if (animals.TryHitch(world, slot, mother.Post)) return;

        int room = animals.Capacity(mother.Post);
        world.Post(ModText.Format("{1}'s pup could not be hitched: the post already holds {2} animals.", mother.Cold.Name, room));
        Note($"{mother.Cold.Name}'s pup left unhitched: the post is full ({room})");
    }

    /// <summary>
    /// Keeps a line for the debug row and the log.
    /// </summary>
    void Note(string line)
    {
        Recent.Add(line);
        if (Recent.Count > 32) Recent.RemoveAt(0);
        log("husbandry: " + line);
    }
}

/// <summary>
/// An animal of one post and race as the pairing reads it: its place in the group, its portrait serial and its hunger.
/// </summary>
public readonly record struct Breeder(int Index, uint Serial, float Hunger);
