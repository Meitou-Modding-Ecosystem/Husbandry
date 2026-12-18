using Husbandry.Capsules;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace Husbandry.Network;

/// <summary>
/// Husbandry's commands across machines (docs/husbandry.md "Multiplayer"): each command type the interface sends, its codec and the check a server
/// runs on one a joined player sends. A player may order only their own faction's characters. The debug rows' commands are not registered: they
/// stay on the host.
/// </summary>
public static class Commands
{
    /// <summary>
    /// The most characters one command may name: more than any squad.
    /// </summary>
    public const int MaxCharacters = 256;

    /// <summary>
    /// Registers every command type the interface sends.
    /// </summary>
    public static void Register(ModContext context) => Register(new ContextSink(context));

    /// <summary>
    /// Hands every command type the interface sends to <paramref name="sink"/>.
    /// </summary>
    public static void Register(ICommandSink sink) =>
        sink.Add("throw-capsule", Codec<ThrowCapsuleCommand>.Of(WriteThrow, ReadThrow), static (world, c) => OrdersAll(world, c, c.Throwers));

    static void WriteThrow(BinaryWriter w, ThrowCapsuleCommand c)
    {
        HusbandryViewCodec.WriteList(w, c.Throwers, HusbandryViewCodec.WriteId);
        HusbandryViewCodec.WriteId(w, c.Target);
    }

    static ThrowCapsuleCommand ReadThrow(BinaryReader r, long tick)
    {
        int count = r.ReadInt32();
        if (count is < 0 or > MaxCharacters) throw new InvalidDataException("Husbandry: a throw by " + count + " characters.");

        var throwers = Enumerable.Range(0, count).Select(_ => HusbandryViewCodec.ReadId(r)).ToList();
        return new ThrowCapsuleCommand(throwers, HusbandryViewCodec.ReadId(r)) { Tick = tick };
    }

    #region Checks

    /// <summary>
    /// The faction of the seat <paramref name="command"/> came from, or -1.
    /// </summary>
    public static int SeatFaction(World world, SimCommand command) =>
        world.Players.SeatOf(command) is { Faction.Index: >= 0 and var faction } ? faction : -1;

    /// <summary>
    /// Whether <paramref name="character"/> is of the sender's faction.
    /// </summary>
    public static bool Orders(World world, SimCommand command, CharacterId character) =>
        SeatFaction(world, command) is >= 0 and var faction && world.Characters.TryResolveNext(character, out int slot)
        && world.Characters.Cold(slot) is { } cold && cold.Faction == faction;

    /// <summary>
    /// Whether every one of <paramref name="characters"/> is of the sender's faction (and there is one, and not more than
    /// <see cref="MaxCharacters"/>).
    /// </summary>
    public static bool OrdersAll(World world, SimCommand command, IReadOnlyList<CharacterId> characters) =>
        characters.Count is > 0 and <= MaxCharacters && characters.All(c => Orders(world, command, c));

    #endregion
}

/// <summary>
/// Where the mod's command types go: the mod's context in the game, a list in the tests.
/// </summary>
public interface ICommandSink
{
    /// <summary>
    /// Takes the command type <typeparamref name="T"/> by <paramref name="name"/>, with its codec and its check.
    /// </summary>
    void Add<T>(string name, ICommandCodec<T> codec, Func<World, T, bool> allow) where T : SimCommand;
}

/// <summary>
/// Registers command types with the mod's context.
/// </summary>
sealed class ContextSink(ModContext context) : ICommandSink
{
    public void Add<T>(string name, ICommandCodec<T> codec, Func<World, T, bool> allow) where T : SimCommand =>
        context.RegisterCommand(name, codec, allow);
}

/// <summary>
/// A command codec from a writer and a reader.
/// </summary>
public sealed class Codec<T>(Action<BinaryWriter, T> write, Func<BinaryReader, long, T> read) : ICommandCodec<T> where T : SimCommand
{
    /// <summary>
    /// The codec of <paramref name="write"/> and <paramref name="read"/>.
    /// </summary>
    public static Codec<T> Of(Action<BinaryWriter, T> write, Func<BinaryReader, long, T> read) => new(write, read);

    public void Write(BinaryWriter writer, T command) => write(writer, command);

    public T Read(BinaryReader reader, long tick) => read(reader, tick);
}
