using System.Numerics;
using AnimalBehaviors;
using Husbandry.Capsules;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;

namespace Husbandry.Tests;

/// <summary>
/// docs/husbandry.md "Beast Capsules": a capsule whose beast died leaves the capsule empty at its next click, also while the body still lies in the
/// world.
/// </summary>
public sealed class CapsuleDeadBeastTests
{
    /// <summary>
    /// The beast that came out of the capsule dies beside its owner; the next click empties the capsule. Catches the capsule saying the beast
    /// is too far away to call back for as long as its corpse lies there.
    /// </summary>
    [Fact]
    public void A_capsule_whose_beast_lies_dead_is_emptied()
    {
        using var world = new World(new WorldSettings { Seed = 5, Threads = 1, PublishSnapshots = false }, new OpenGroundWalkability((_, _) => 0), []);
        var capsules = new CapsuleSystem(null, new Sexes(), new AnimalRegistry(_ => (AnimalSupport)~0), _ => { });
        var owner = Spawn(world, "Beep", animal: false, Vector3.Zero);
        var beast = Spawn(world, "Grumble", animal: true, new Vector3(20, 0, 0));
        Bind(capsules, world.LastingIds.GetOrGive(beast));
        Assert.True(world.Characters.TryResolveNext(beast, out int slot));
        world.Characters.Cold(slot)!.Medical!.Kill();

        var inventory = new Inventory();
        var capsule = new ItemInstance { Record = HusbandryData.FilledCapsule, ModTag = CapsuleSystem.TagPrefix + "1" };
        inventory.Items.Add(capsule);
        capsules.Use(new ItemUse(world, owner, capsule, inventory));

        Assert.Null(capsules.View(capsule.ModTag));
    }

    /// <summary>
    /// Binds capsule 1 to a beast that is out with lasting id <paramref name="out"/>, as a save holds it.
    /// </summary>
    static void Bind(CapsuleSystem capsules, LastingId @out)
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(2);
            w.Write(1);
            w.Write(1);
            new StoredBeast("12-gamedata.base", "Gorillo", 0.8f, "Grumble", true, [], [], [], []).Write(w);
            w.Write(@out.Value);
            w.Write(long.MinValue);
        }

        stream.Position = 0;
        using var r = new BinaryReader(stream);
        capsules.Read(r, HusbandrySystem.SaveVersion);
    }

    /// <summary>
    /// One of the player's characters, an animal when <paramref name="animal"/>, at <paramref name="at"/>.
    /// </summary>
    static CharacterId Spawn(World world, string name, bool animal, Vector3 at)
    {
        var cold = new CharacterCold
        {
            Name = name, IsPlayer = true, Race = new RaceData { StringId = "12-gamedata.base", Name = "Gorillo" },
            Fighter = animal ? new Fighter(null) { IsAnimal = true } : null, Medical = new MedicalState([]),
        };
        return world.Characters.Spawn(new CharacterHot { Position = at }, cold, world.Tick);
    }
}
