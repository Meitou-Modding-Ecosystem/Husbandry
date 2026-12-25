using AnimalBehaviors;
using Husbandry.Capsules;
using Meitou.Simulation;

namespace Husbandry.Tests;

/// <summary>
/// docs/husbandry.md "Save data": a loaded world counts its ticks from 0 again, so a capsule's times (when its beast went in, when it was last
/// used) are saved as ticks before the save. Catches a beast that, after a load, rests in its capsule for as long as the game had run before the
/// save, and is healed for a negative time when it comes out.
/// </summary>
public sealed class CapsuleLoadTimesTests
{
    /// <summary>
    /// The tick the save is written at: an hour of play.
    /// </summary>
    const long SavedAt = 108_000;

    [Fact]
    public void A_beast_rests_and_its_capsule_settles_as_long_after_a_load_as_was_left_at_the_save()
    {
        var saved = Capsules();
        Bind(saved, long.MinValue);
        saved.Bound(1)!.InAt = SavedAt - 300;
        saved.Bound(1)!.UsedAt = SavedAt - 10;

        var loaded = Capsules();
        RoundTrip(saved, loaded);
        var bound = loaded.Bound(1)!;

        Assert.Equal(CapsuleSystem.RedeployTicks - 300, CapsuleSystem.RestTicks(bound, 0));
        Assert.Equal(CapsuleAction.Wait, CapsuleSystem.Decide(bound, 0));
        Assert.Equal(CapsuleAction.Resting, CapsuleSystem.Decide(bound, CapsuleSystem.SettleTicks - 10));
        Assert.Equal(CapsuleAction.Summon, CapsuleSystem.Decide(bound, CapsuleSystem.RedeployTicks - 300));
        Assert.Equal(-300, bound.InAt);
    }

    [Fact]
    public void A_never_used_capsule_stays_never_used_through_a_load()
    {
        var saved = Capsules();
        Bind(saved, long.MinValue);

        var loaded = Capsules();
        RoundTrip(saved, loaded);

        Assert.Equal(long.MinValue, loaded.Bound(1)!.InAt);
        Assert.Equal(long.MinValue, loaded.Bound(1)!.UsedAt);
        Assert.Equal(CapsuleAction.Summon, CapsuleSystem.Decide(loaded.Bound(1), 0));
    }

    /// <summary>
    /// A version 8 sidecar kept the tick of the world it came from; its beast is taken to have gone in as the save loaded.
    /// </summary>
    [Fact]
    public void A_version_8_beast_rests_no_longer_than_a_fresh_one_after_a_load()
    {
        var loaded = Capsules();
        Bind(loaded, 5_000_000);

        var bound = loaded.Bound(1)!;
        Assert.Equal(CapsuleAction.Resting, CapsuleSystem.Decide(bound, 0));
        Assert.Equal(CapsuleAction.Summon, CapsuleSystem.Decide(bound, CapsuleSystem.RedeployTicks));
    }

    static CapsuleSystem Capsules() => new(null, new Sexes(), new AnimalRegistry(_ => (AnimalSupport)~0), _ => { });

    /// <summary>
    /// Writes <paramref name="saved"/> at <see cref="SavedAt"/> and reads it into <paramref name="loaded"/>.
    /// </summary>
    static void RoundTrip(CapsuleSystem saved, CapsuleSystem loaded)
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) saved.Write(w, SavedAt);

        stream.Position = 0;
        using var r = new BinaryReader(stream);
        loaded.Read(r, HusbandrySystem.SaveVersion);
    }

    /// <summary>
    /// Binds capsule 1 to a beast inside it that went in at <paramref name="inAt"/>, as a version 8 sidecar holds it.
    /// </summary>
    static void Bind(CapsuleSystem capsules, long inAt)
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(2);
            w.Write(1);
            w.Write(1);
            new StoredBeast("12-gamedata.base", "Gorillo", 0.8f, "Grumble", true, [], [], [], []).Write(w);
            w.Write(LastingId.None.Value);
            w.Write(inAt);
        }

        stream.Position = 0;
        using var r = new BinaryReader(stream);
        capsules.Read(r, 8);
    }
}
