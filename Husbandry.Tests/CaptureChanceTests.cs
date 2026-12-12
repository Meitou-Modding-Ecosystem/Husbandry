using System.Numerics;
using AnimalBehaviors;
using Husbandry.Capsules;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;

namespace Husbandry.Tests;

/// <summary>
/// Failed captures (docs/husbandry.md "Beast Capsules"): a capsule item's own capture chance decides how often a beast not the player's escapes,
/// and an escaped beast is healed to at least half of each part's maximum.
/// </summary>
public sealed class CaptureChanceTests
{
    /// <summary>
    /// A world with nothing in it.
    /// </summary>
    static World Empty() => new(new WorldSettings { Seed = 5, Threads = 1, PublishSnapshots = false }, new OpenGroundWalkability((_, _) => 0), []);

    /// <summary>
    /// A capsule system whose every race supports everything, with the given capture chances.
    /// </summary>
    static CapsuleSystem Capsules(Dictionary<string, float>? chances = null) =>
        new(null, new Sexes(), new AnimalRegistry(_ => (AnimalSupport)~0), _ => { }, chances, Sexes.Purpose);

    /// <summary>
    /// A part of 400 maximum health with the given flesh and stun.
    /// </summary>
    static HealthPart Part(float flesh, float stun = 0, LimbState limb = LimbState.Original) =>
        new(new BodyPartTemplate { StringId = "head", Vital = true }, 1, 400) { Flesh = flesh, Stun = stun, Limb = limb };

    /// <summary>
    /// A head of 400 at -80 comes back at 200, half its maximum. Catches a freed beast left just able to stand, or healed in full.
    /// </summary>
    [Fact]
    public void A_part_far_below_half_is_healed_to_half()
    {
        var head = Part(-80);

        CapsuleSystem.HealToHalf(head);

        Assert.Equal(200, head.Flesh - head.Stun + head.Rig);
    }

    /// <summary>
    /// Stun goes first, then flesh: a part at 100 flesh and 150 stun loses all its stun and gains 100 flesh. Catches stun left on a part that
    /// counts as healed.
    /// </summary>
    [Fact]
    public void Stun_is_removed_before_flesh_is_added()
    {
        var part = Part(100, 150);

        CapsuleSystem.HealToHalf(part);

        Assert.Equal(0, part.Stun);
        Assert.Equal(200, part.Flesh);
    }

    /// <summary>
    /// A part above half, a crushed part and a stump are left alone. Catches the heal lowering a healthy part or regrowing what can't heal.
    /// </summary>
    [Theory]
    [InlineData(300f, LimbState.Original)]
    [InlineData(-500f, LimbState.Crushed)]
    [InlineData(-10f, LimbState.Stump)]
    public void A_part_above_half_crushed_or_cut_off_is_untouched(float flesh, LimbState limb)
    {
        var part = Part(flesh, limb: limb);

        CapsuleSystem.HealToHalf(part);

        Assert.Equal(flesh, part.Flesh);
    }

    /// <summary>
    /// The Beast Capsule fails about 40% of the time on beasts not the player's, a capsule at chance 1 never fails, one at 0 always does, and
    /// the player's own animals are always caught. Catches the old 20% throw-only roll, or a chance not read from the capsule's item.
    /// </summary>
    [Fact]
    public void A_capsule_fails_at_one_minus_its_items_chance()
    {
        using var world = Empty();
        var capsules = Capsules(new() { [HusbandryData.Capsule] = CapsuleData.CaptureChance, ["sure"] = 1, ["dud"] = 0 });
        var wild = new CharacterCold { IsPlayer = false };
        var own = new CharacterCold { IsPlayer = true };
        var beasts = Enumerable.Range(1, 2000).Select(i => new CharacterId(i, 0)).ToList();

        int escaped = beasts.Count(b => capsules.Escapes(world, HusbandryData.Capsule, b, wild));

        Assert.InRange(escaped / (float)beasts.Count, 0.35f, 0.45f);
        Assert.DoesNotContain(beasts, b => capsules.Escapes(world, "sure", b, wild));
        Assert.All(beasts, b => Assert.True(capsules.Escapes(world, "dud", b, wild)));
        Assert.DoesNotContain(beasts, b => capsules.Escapes(world, "dud", b, own));
    }

    /// <summary>
    /// Without chances given, the Beast Capsule alone is a capsule, at 60%. Catches a system that treats every item as a capsule or none.
    /// </summary>
    [Fact]
    public void The_beast_capsule_is_the_default_capsule()
    {
        var capsules = Capsules();

        Assert.Equal(CapsuleData.CaptureChance, capsules.Chances[HusbandryData.Capsule]);
        Assert.Single(capsules.Chances);
        Assert.True(capsules.Empty(new ItemInstance { Record = HusbandryData.Capsule }));
        Assert.False(capsules.Empty(new ItemInstance { Record = HusbandryData.FilledCapsule }));
    }

    /// <summary>
    /// Any mod's ITEM with the capture field is a capsule at its own chance (clamped to 0..1), and the Beast Capsule keeps 60% when the data lacks
    /// it. Catches new spheres that can't catch, or that catch at the Beast Capsule's rate.
    /// </summary>
    [Fact]
    public void Items_with_the_capture_field_are_capsules_at_their_own_chance()
    {
        var game = new GameDatabase();
        var file = new FcsFile();
        file.Records.Add(Item("1-spheres.mod", 0.9f));
        file.Records.Add(Item("2-spheres.mod", 3f));
        file.Records.Add(Item("3-spheres.mod", null));
        game.Apply(file, "spheres.mod");

        var chances = CapsuleData.Chances(game);

        Assert.Equal(0.9f, chances["1-spheres.mod"]);
        Assert.Equal(1f, chances["2-spheres.mod"]);
        Assert.False(chances.ContainsKey("3-spheres.mod"));
        Assert.Equal(CapsuleData.CaptureChance, chances[HusbandryData.Capsule]);
    }

    /// <summary>
    /// A capsule that fails is used up all the same, and the beast stays in the world, awake. Catches a failed capture that keeps the capsule.
    /// </summary>
    [Fact]
    public void A_failed_capture_uses_up_the_capsule()
    {
        using var world = Empty();
        var capsules = Capsules(new() { ["dud"] = 0 });
        var user = Spawn(world, "Beep", animal: false, player: true);
        var beast = Spawn(world, "Grumble", animal: true, player: false);
        var inventory = new Inventory();
        var capsule = new ItemInstance { Record = "dud", Quantity = 2 };
        inventory.Items.Add(capsule);

        world.Characters.TryResolveNext(user, out int userSlot);
        world.Characters.TryResolveNext(beast, out int beastSlot);
        capsules.CatchThrown(world, userSlot, capsule, inventory, beastSlot);

        Assert.Equal(1, capsule.Quantity);
        Assert.True(world.Characters.IsAlive(beast));
    }

    /// <summary>
    /// A character at the middle of the map: an animal when <paramref name="animal"/>, the player's when <paramref name="player"/>.
    /// </summary>
    static CharacterId Spawn(World world, string name, bool animal, bool player)
    {
        var cold = new CharacterCold
        {
            Name = name,
            IsPlayer = player,
            Race = new RaceData { StringId = "12-gamedata.base", Name = "Gorillo" },
            Fighter = animal ? new Fighter(null) { IsAnimal = true } : null,
            Medical = new MedicalState([]),
        };
        return world.Characters.Spawn(new CharacterHot { Position = new Vector3(1000, 0, 1000) }, cold, world.Tick);
    }

    /// <summary>
    /// An ITEM, with the capture field when <paramref name="chance"/> is given.
    /// </summary>
    static FcsRecord Item(string id, float? chance)
    {
        var record = new FcsRecord { StringId = id, Flags = 0x10, Name = id, RecordType = FcsRecordType.Item };
        if (chance is { } c) record.Floats[CapsuleData.CaptureField] = c;
        return record;
    }
}
