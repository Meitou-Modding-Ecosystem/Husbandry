using System.Numerics;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;

namespace Husbandry.Tests;

/// <summary>
/// docs/husbandry.md "Multiplayer": an animal bought from the Beastmaster follows a person of the faction that bought it, never another clan's
/// person who happens to stand nearer the counter.
/// </summary>
public sealed class BeastmasterBuyerTests
{
    /// <summary>
    /// The host's faction and a clan's.
    /// </summary>
    const int Host = 0, Clan = 3;

    /// <summary>
    /// With another clan's person nearer the Beastmaster, the buyer is still the nearest person of the animal's own faction. Catches a bought
    /// animal sent to follow another clan's person.
    /// </summary>
    [Theory]
    [InlineData(Host)]
    [InlineData(Clan)]
    public void The_buyer_is_of_the_animals_faction(int faction)
    {
        using var world = new World(new WorldSettings { Seed = 5, Threads = 1, PublishSnapshots = false }, new OpenGroundWalkability((_, _) => 0), []);
        world.Player.Faction = Host;
        int trader = Spawn(world, "Beastmaster", 99, Vector3.Zero, animal: false, player: false);
        int stranger = Spawn(world, "Near", faction == Host ? Clan : Host, new Vector3(10, 0, 0), animal: false, player: true);
        Spawn(world, "Pet", faction, new Vector3(5, 0, 0), animal: true, player: true);
        int buyer = Spawn(world, "Buyer", faction, new Vector3(60, 0, 0), animal: false, player: true);

        Assert.NotEqual(stranger, Beastmaster.Buyer(world, trader, faction));
        Assert.Equal(buyer, Beastmaster.Buyer(world, trader, faction));
    }

    /// <summary>
    /// A character of <paramref name="faction"/> standing at <paramref name="at"/>.
    /// </summary>
    static int Spawn(World world, string name, int faction, Vector3 at, bool animal, bool player)
    {
        var cold = new CharacterCold
        {
            Name = name, IsPlayer = player, Faction = faction, Race = new RaceData { StringId = name, Name = name },
            Fighter = new Fighter(null) { IsAnimal = animal }, Medical = new MedicalState([]), Stats = new CharacterStats(),
        };
        var id = world.Characters.Spawn(new CharacterHot { Position = at }, cold, world.Tick);
        Assert.True(world.Characters.TryResolveNext(id, out int slot));
        return slot;
    }
}
