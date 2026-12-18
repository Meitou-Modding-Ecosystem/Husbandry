using System.Numerics;
using System.Reflection;
using AnimalBehaviors;
using Husbandry.Capsules;
using Husbandry.Network;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Network;
using Meitou.Simulation.Player;

namespace Husbandry.Tests;

/// <summary>
/// Husbandry in a shared game (docs/husbandry.md "Multiplayer", Husbandry #242): the throw command and the view cross between machines, a server
/// takes a joined player's throw only for their own characters, and a clan's animals work only at the clan's buildings and are caught only by
/// the clan. Catches a joined player's empty windows, a dropped throw, or one clan using or taking another's animals and buildings.
/// </summary>
public sealed class NetworkTests
{
    /// <summary>
    /// The host's faction, a clan's and one nobody plays.
    /// </summary>
    const int Host = 2, Clan = 5, Nobody = 7;

    static readonly CharacterId A = new(3, 1), B = new(7, 2);

    /// <summary>
    /// The debug rows' commands, which stay on the host.
    /// </summary>
    static readonly HashSet<Type> HostOnly = [typeof(BreedNowCommand), typeof(SettlementTraderCommand)];

    [Fact]
    public void Every_command_the_interface_sends_is_registered_once_by_a_valid_name()
    {
        var types = Registered();
        var commands = typeof(HusbandryMod).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(SimCommand)) && !t.IsAbstract && !HostOnly.Contains(t))
            .ToHashSet();

        Assert.Equal(commands.OrderBy(t => t.Name), types.Select(t => t.Type).OrderBy(t => t.Name));
        Assert.Equal(types.Count, types.Select(t => t.Name).Distinct().Count());
        Assert.All(types, t => Assert.Matches("^[a-z][a-z-]{0,63}$", t.Name));
        Assert.All(types, t => Assert.NotNull(t.Allow));
    }

    [Fact]
    public void A_throw_comes_back_as_it_was_written()
    {
        var type = Registered().Single(t => t.Type == typeof(ThrowCapsuleCommand));
        var command = new ThrowCapsuleCommand([A, B], B) { Tick = 9 };
        byte[] bytes = Bytes(type, command);
        var read = (ThrowCapsuleCommand)type.Read(new BinaryReader(new MemoryStream(bytes)), 41);

        Assert.Equal(41, read.Tick);
        Assert.Equal([A, B], read.Throwers);
        Assert.Equal(B, read.Target);
        Assert.Equal(bytes, Bytes(type, read));
    }

    [Fact]
    public void A_joined_player_throws_only_with_their_own_characters()
    {
        using var world = World(out int seat);
        var ours = world.Characters.Spawn(new CharacterHot { Health = 100 }, new CharacterCold { Name = "Ours", Faction = Clan, IsPlayer = true }, 0);
        var hosts = world.Characters.Spawn(new CharacterHot { Health = 100 }, new CharacterCold { Name = "Host's", Faction = Host, IsPlayer = true }, 0);
        var type = Registered().Single(t => t.Type == typeof(ThrowCapsuleCommand));

        Assert.True(type.Allow!(world, new ThrowCapsuleCommand([ours], hosts) { Tick = 1, Seat = seat }));
        Assert.False(type.Allow!(world, new ThrowCapsuleCommand([ours, hosts], ours) { Tick = 1, Seat = seat }));
        Assert.False(type.Allow!(world, new ThrowCapsuleCommand([], ours) { Tick = 1, Seat = seat }));
        Assert.False(type.Allow!(world, new ThrowCapsuleCommand([ours], hosts) { Tick = 1, Seat = 99 }));
    }

    [Fact]
    public void The_view_comes_back_as_it_was_written()
    {
        var view = Sample();
        byte[] bytes = Bytes(new HusbandryViewCodec(), view);
        var read = new HusbandryViewCodec().Read(new BinaryReader(new MemoryStream(bytes)));

        Assert.Equal(bytes, Bytes(new HusbandryViewCodec(), read));
        Assert.Equal(view.Rows["bench"], read.Rows["bench"]);
        Assert.Equal(view.Posts["post"].Animals, read.Posts["post"].Animals);
        Assert.Equal(3, read.Post("post", 0).Capacity);
        Assert.Equal(Clan, read.Catchable[A]);
        Assert.Equal(-1, read.Catchable[B]);
        Assert.Equal(view.Flights, read.Flights);
        Assert.Equal(view.Landings, read.Landings);
        Assert.Equal("Grumble", read.Beasts[4].Beast.Name);
        Assert.True(read.Beasts[4].Out);
        Assert.Equal(30, read.Beasts[4].Beast.Health!.Blood);
    }

    [Fact]
    public void A_view_written_again_unchanged_gives_the_same_bytes()
    {
        var view = Sample();

        Assert.Equal(Bytes(new HusbandryViewCodec(), view), Bytes(new HusbandryViewCodec(), view with { }));
    }

    [Fact]
    public void The_source_keeps_its_view_while_nothing_changes()
    {
        var source = new ViewSource(() => null);
        using var world = World(out _);

        var first = source.Publish(world);
        Assert.Same(first, source.Publish(world));
        Assert.Same(HusbandryView.Empty, first);
    }

    [Fact]
    public void The_feed_reads_the_view_and_the_viewers_faction_of_the_snapshot_shown()
    {
        var feed = new ViewFeed();
        var view = Sample();

        feed.Take(new WorldSnapshot(1, []) { Extras = [new object(), view], Viewer = new SeatView { Faction = Clan } });
        Assert.Same(view, feed.Current);
        Assert.Equal(Clan, feed.Faction);

        feed.Take(null);
        Assert.Same(HusbandryView.Empty, feed.Current);
        Assert.Equal(-1, feed.Faction);
    }

    [Fact]
    public void Every_landing_is_misted_once()
    {
        var landings = new Landings();
        var first = new CapsuleThrows.Landing(Vector3.One, 10);
        var second = new CapsuleThrows.Landing(Vector3.UnitX, 12);

        Assert.Equal([first], landings.New([first]));
        Assert.Empty(landings.New([first]));
        Assert.Equal([second], landings.New([first, second]));
        Assert.Empty(landings.New([second]));
        Assert.Empty(landings.New([]));
    }

    [Fact]
    public void A_clans_animal_works_only_at_a_finished_building_of_its_own_clan()
    {
        using var world = World(out _);
        Site(world, "ours", Clan, complete: true);
        Site(world, "unfinished", Clan, complete: false);
        Site(world, "hosts", Host, complete: true);
        Site(world, "nobodys", Nobody, complete: true);

        Assert.NotNull(Played.Site(world, "ours", Clan));
        Assert.Null(Played.Site(world, "unfinished", Clan));
        Assert.Null(Played.Site(world, "hosts", Clan));
        Assert.NotNull(Played.Site(world, "hosts", Host));
        Assert.Null(Played.Site(world, "nobodys", Nobody));
        Assert.Null(Played.Site(world, "gone", Clan));
        Assert.True(Played.Faction(world, Clan));
        Assert.False(Played.Faction(world, -1));
    }

    [Fact]
    public void A_clans_animal_is_caught_only_by_the_clan_and_a_wild_one_by_anyone()
    {
        using var world = World(out _);
        var capsules = new CapsuleSystem(null, new Sexes(), new AnimalRegistry(_ => (AnimalSupport)~0), _ => { });
        var clans = Cold(world, Beast(world, Clan, player: true, knockedOut: false));
        var wild = Cold(world, Beast(world, Nobody, player: false, knockedOut: true));

        Assert.True(capsules.CatchableBy(clans, Clan));
        Assert.False(capsules.CatchableBy(clans, Host));
        Assert.True(capsules.CatchableBy(wild, Host));
        Assert.True(capsules.CatchableBy(wild, Clan));
        Assert.True(CapsuleThrows.MayThrowAt(-1, Host));
        Assert.True(CapsuleThrows.MayThrowAt(Clan, Clan));
        Assert.False(CapsuleThrows.MayThrowAt(Clan, Host));
    }

    [Fact]
    public void The_throw_rows_view_names_each_beasts_owner()
    {
        using var world = World(out _);
        var capsules = new CapsuleSystem(null, new Sexes(), new AnimalRegistry(_ => (AnimalSupport)~0), _ => { });
        var throws = new CapsuleThrows(capsules, null);
        var clans = Beast(world, Clan, player: true, knockedOut: false);
        var wild = Beast(world, Nobody, player: false, knockedOut: true);

        throws.Run(world);

        Assert.Equal(Clan, throws.CatchableView[clans]);
        Assert.Equal(-1, throws.CatchableView[wild]);
    }

    #region Helpers

    static HusbandryView Sample()
    {
        var health = new StoredHealth(30, 150, 0.5f, true, 12, [new StoredPart("32-t", -20, 5, 0, 3, 0, LimbState.Original)]);
        var beast = new StoredBeast("12-gamedata.base", "Gorillo", 0.8f, "Grumble", true, [(1, 45)], [("husbandry.guard", 12)], [("rare", 2)],
            [("other.mod", "x|1")]) { Health = health };
        return new HusbandryView
        {
            Rows = new Dictionary<string, UiBuildingRow[]>
            {
                ["bench"] = [new UiBuildingRow("Capsule", 0.5f, "50%", "Crafter Rook"), new UiBuildingRow("Crafter", 0.2f)],
                ["pile"] = [],
            },
            Posts = new Dictionary<string, PostRosterView>
            {
                ["post"] = new([new PostAnimal("Grumble", "Gorillo", true, "Adult", 2.1f, "In the pen", 12.5), new("Rex", "Bonedog", false, "Pup", 1, "Down", null)], 3),
            },
            Catchable = new Dictionary<CharacterId, int> { [A] = Clan, [B] = -1 },
            Flights = [new CapsuleThrows.Flight(new Vector3(1, 2, 3), new Vector3(4, 5, 6), 100, 130)],
            Landings = [new CapsuleThrows.Landing(new Vector3(7, 8, 9), 99)],
            Beasts = new Dictionary<int, BeastView> { [4] = new(beast, true) },
        };
    }

    /// <summary>
    /// An animal of <paramref name="faction"/>: the player's when <paramref name="player"/>, knocked out when <paramref name="knockedOut"/>.
    /// </summary>
    static CharacterId Beast(World world, int faction, bool player, bool knockedOut)
    {
        var medical = new MedicalState([]);
        if (knockedOut) medical.KnockOut(60);
        var cold = new CharacterCold
        {
            Name = "Grumble", Faction = faction, IsPlayer = player, Race = new RaceData { StringId = "12-gamedata.base", Name = "Gorillo" },
            Fighter = new Fighter(null) { IsAnimal = true }, Medical = medical,
        };
        return world.Characters.Spawn(new CharacterHot { Position = new Vector3(1000, 0, 1000) }, cold, world.Tick);
    }

    static CharacterCold Cold(World world, CharacterId id)
    {
        Assert.True(world.Characters.TryResolveNext(id, out int slot));
        return world.Characters.Cold(slot)!;
    }

    static void Site(World world, string id, int owner, bool complete) =>
        world.Buildings.Add(new BuildSite
        {
            Id = id, Record = "post", Position = new Vector3(1000, 0, 1000), Rotation = Quaternion.Identity, Owner = owner, Materials = [],
            Complete = complete,
        });

    static byte[] Bytes(ModCommandType type, SimCommand command)
    {
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer)) type.Write(writer, command);
        return buffer.ToArray();
    }

    static byte[] Bytes(HusbandryViewCodec codec, HusbandryView view)
    {
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer)) codec.Write(writer, view);
        return buffer.ToArray();
    }

    /// <summary>
    /// The mod's command types as the game would hold them.
    /// </summary>
    static List<ModCommandType> Registered()
    {
        var sink = new ListSink();
        Commands.Register(sink);
        return sink.Types;
    }

    sealed class ListSink : ICommandSink
    {
        public List<ModCommandType> Types { get; } = [];

        public void Add<T>(string name, ICommandCodec<T> codec, Func<World, T, bool> allow) where T : SimCommand =>
            Types.Add(ModCommandType.Of(HusbandryMod.Id, name, codec, allow));
    }

    /// <summary>
    /// A world the host plays at <see cref="Host"/>, with a clan at <see cref="Clan"/> and a seat of the clan's (the roster's clans and seats are
    /// added by the server only, so the test reaches its internal members).
    /// </summary>
    static World World(out int seat)
    {
        var world = new World(new WorldSettings { Seed = 3, Threads = 1, PublishSnapshots = false }, new OpenGroundWalkability((_, _) => 0));
        world.Player.Faction = Host;
        var roster = typeof(PlayerRoster);
        var add = roster.GetMethod("AddFaction", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(int)])
            ?? throw new InvalidOperationException("PlayerRoster.AddFaction(int) is gone: update the test's clan setup.");
        var clan = (PlayerFaction)add.Invoke(world.Players, [Clan])!;
        var addSeat = roster.GetMethod("AddSeat", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(PlayerFaction)])
            ?? throw new InvalidOperationException("PlayerRoster.AddSeat(PlayerFaction) is gone: update the test's seat setup.");
        seat = ((PlayerSeat)addSeat.Invoke(world.Players, [clan])!).Id;
        return world;
    }

    #endregion
}
