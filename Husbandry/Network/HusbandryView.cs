using System.Numerics;
using Husbandry.Capsules;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace Husbandry.Network;

/// <summary>
/// Everything Husbandry's interface shows, published with each snapshot (docs/husbandry.md "Multiplayer"): the same on the host and on a joined
/// player's game, where the mod's systems do not run, so the building bars, the Hitching Post window, the throw row, the capsule tooltips, the
/// flights and the mist read it and never a system.
/// </summary>
public sealed record HusbandryView
{
    /// <summary>
    /// The view before a world runs.
    /// </summary>
    public static HusbandryView Empty { get; } = new();

    /// <summary>
    /// The bars under each building's Condition, by site id (<see cref="BuildingStatus"/>).
    /// </summary>
    public IReadOnlyDictionary<string, UiBuildingRow[]> Rows { get; init; } = new Dictionary<string, UiBuildingRow[]>();

    /// <summary>
    /// Each Hitching Post's roster, by site id (<see cref="PostRoster"/>).
    /// </summary>
    public IReadOnlyDictionary<string, PostRosterView> Posts { get; init; } = new Dictionary<string, PostRosterView>();

    /// <summary>
    /// The beasts a capsule may catch, each with its played faction when it is a player's animal (-1 for a wild one).
    /// </summary>
    public IReadOnlyDictionary<CharacterId, int> Catchable { get; init; } = new Dictionary<CharacterId, int>();

    /// <summary>
    /// The capsules in the air.
    /// </summary>
    public IReadOnlyList<CapsuleThrows.Flight> Flights { get; init; } = [];

    /// <summary>
    /// The capsules landed in the last second, for the mist.
    /// </summary>
    public IReadOnlyList<CapsuleThrows.Landing> Landings { get; init; } = [];

    /// <summary>
    /// Every bound beast by capsule key, for the filled capsules' tooltips.
    /// </summary>
    public IReadOnlyDictionary<int, BeastView> Beasts { get; init; } = new Dictionary<int, BeastView>();

    /// <summary>
    /// A post's roster; empty when nothing is hitched there.
    /// </summary>
    public PostRosterView Post(string? site, int capacity) => PostRoster.For(Posts, site, capacity);
}

/// <summary>
/// Writes <see cref="HusbandryView"/> to bytes and reads it back, for a world that crosses from a server to a joined player (docs/husbandry.md
/// "Multiplayer"). Maps are written in key order, so an unchanged view gives the same bytes.
/// </summary>
public sealed class HusbandryViewCodec : ISnapshotExtraCodec<HusbandryView>
{
    public void Write(BinaryWriter writer, HusbandryView view)
    {
        WriteMap(writer, view.Rows, static (w, rows) => WriteList(w, rows, WriteRow));
        WriteMap(writer, view.Posts, WritePost);
        WriteList(writer, view.Catchable.OrderBy(c => c.Key.Slot).ThenBy(c => c.Key.Generation).ToList(), static (w, c) =>
        {
            WriteId(w, c.Key);
            w.Write(c.Value);
        });
        WriteList(writer, view.Flights, WriteFlight);
        WriteList(writer, view.Landings, static (w, l) =>
        {
            WriteVector(w, l.At);
            w.Write(l.Tick);
        });
        WriteList(writer, view.Beasts.OrderBy(b => b.Key).ToList(), static (w, b) =>
        {
            w.Write(b.Key);
            b.Value.Beast.Write(w);
            w.Write(b.Value.Out);
        });
    }

    public HusbandryView Read(BinaryReader reader) => new()
    {
        Rows = ReadMap(reader, static r => ReadList(r, ReadRow).ToArray()),
        Posts = ReadMap(reader, ReadPost),
        Catchable = ReadList(reader, static r => (ReadId(r), r.ReadInt32())).ToDictionary(c => c.Item1, c => c.Item2),
        Flights = ReadList(reader, ReadFlight),
        Landings = ReadList(reader, static r => new CapsuleThrows.Landing(ReadVector(r), r.ReadInt64())),
        Beasts = ReadList(reader, static r => (r.ReadInt32(), new BeastView(StoredBeast.Read(r, HusbandrySystem.SaveVersion), r.ReadBoolean())))
            .ToDictionary(b => b.Item1, b => b.Item2),
    };

    #region Parts

    static void WriteRow(BinaryWriter w, UiBuildingRow row)
    {
        w.Write(row.Name);
        w.Write(row.Fraction);
        w.Write(row.Value);
        WriteMaybe(w, row.Tooltip);
    }

    static UiBuildingRow ReadRow(BinaryReader r) => new(r.ReadString(), r.ReadSingle(), r.ReadString(), ReadMaybe(r));

    static void WritePost(BinaryWriter writer, PostRosterView post)
    {
        writer.Write(post.Capacity);
        WriteList(writer, post.Animals, static (w, a) =>
        {
            w.Write(a.Name);
            w.Write(a.Race);
            w.Write(a.Female);
            w.Write(a.Age);
            w.Write(a.Hunger);
            w.Write(a.Doing);
            w.Write(a.NextLitter.HasValue);
            if (a.NextLitter is { } next) w.Write(next);
        });
    }

    static PostRosterView ReadPost(BinaryReader reader)
    {
        int capacity = reader.ReadInt32();
        var animals = ReadList(reader, static r => new PostAnimal(r.ReadString(), r.ReadString(), r.ReadBoolean(), r.ReadString(), r.ReadSingle(),
            r.ReadString(), r.ReadBoolean() ? r.ReadDouble() : null));
        return new PostRosterView(animals, capacity);
    }

    static void WriteFlight(BinaryWriter w, CapsuleThrows.Flight flight)
    {
        WriteVector(w, flight.From);
        WriteVector(w, flight.To);
        w.Write(flight.Released);
        w.Write(flight.Lands);
    }

    static CapsuleThrows.Flight ReadFlight(BinaryReader r) => new(ReadVector(r), ReadVector(r), r.ReadInt64(), r.ReadInt64());

    #endregion

    #region Values

    /// <summary>
    /// Writes a character id.
    /// </summary>
    public static void WriteId(BinaryWriter w, CharacterId id)
    {
        w.Write(id.Slot);
        w.Write(id.Generation);
    }

    /// <summary>
    /// Reads a character id.
    /// </summary>
    public static CharacterId ReadId(BinaryReader r) => new(r.ReadInt32(), r.ReadInt32());

    static void WriteVector(BinaryWriter w, Vector3 v)
    {
        w.Write(v.X);
        w.Write(v.Y);
        w.Write(v.Z);
    }

    static Vector3 ReadVector(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    static void WriteMaybe(BinaryWriter w, string? text)
    {
        w.Write(text is not null);
        if (text is not null) w.Write(text);
    }

    static string? ReadMaybe(BinaryReader r) => r.ReadBoolean() ? r.ReadString() : null;

    #endregion

    #region Collections

    /// <summary>
    /// Writes a list, each item by <paramref name="item"/>.
    /// </summary>
    public static void WriteList<T>(BinaryWriter w, IReadOnlyCollection<T> items, Action<BinaryWriter, T> item)
    {
        w.Write(items.Count);
        foreach (var x in items) item(w, x);
    }

    /// <summary>
    /// Reads a list written by <see cref="WriteList{T}"/>.
    /// </summary>
    public static List<T> ReadList<T>(BinaryReader r, Func<BinaryReader, T> item)
    {
        int count = Count(r);
        var list = new List<T>(count);
        for (int i = 0; i < count; i++) list.Add(item(r));
        return list;
    }

    /// <summary>
    /// Writes a map with string keys in ordinal key order.
    /// </summary>
    static void WriteMap<T>(BinaryWriter w, IReadOnlyDictionary<string, T> map, Action<BinaryWriter, T> value)
    {
        w.Write(map.Count);
        foreach (var (key, x) in map.OrderBy(m => m.Key, StringComparer.Ordinal))
        {
            w.Write(key);
            value(w, x);
        }
    }

    /// <summary>
    /// Reads a map written by <see cref="WriteMap{T}"/>.
    /// </summary>
    static Dictionary<string, T> ReadMap<T>(BinaryReader r, Func<BinaryReader, T> value)
    {
        int count = Count(r);
        var map = new Dictionary<string, T>(count, StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            string key = r.ReadString();
            map[key] = value(r);
        }

        return map;
    }

    /// <summary>
    /// A count read back, refused when negative or past what any view holds.
    /// </summary>
    static int Count(BinaryReader r)
    {
        int count = r.ReadInt32();
        if (count is < 0 or > MaxCount) throw new InvalidDataException("Husbandry view: a list of " + count + " items.");

        return count;
    }

    /// <summary>
    /// The most items one list of the view may hold.
    /// </summary>
    const int MaxCount = 1 << 20;

    #endregion
}
