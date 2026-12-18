using Husbandry.Capsules;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace Husbandry.Tests;

/// <summary>
/// A beast keeps its health in its capsule (docs/husbandry.md "Beast Capsules"): a beast recalled in a coma comes back out hurt, healed only
/// for its time inside at four times the game's rate, and can't come out again until it has rested 20 seconds. Catches a capsule trip that
/// heals a beast fully, or a summon spammed straight after a recall.
/// </summary>
public sealed class CapsuleHealthTests
{
    /// <summary>
    /// A head that knocks the beast out below 0.
    /// </summary>
    static readonly BodyPartTemplate Head = new()
    {
        StringId = "32-t", Name = "Head", Type = BodyPartType.Head, Collapses = true, Vital = true, CollapsePart = 1, KoMult = 2,
    };

    /// <summary>
    /// A leg.
    /// </summary>
    static readonly BodyPartTemplate Leg = new()
    {
        StringId = "30-t", Name = "Left Leg", Type = BodyPartType.Leg, Collapses = true, Severance = true, CollapsePart = 32, KoMult = 0.5f,
    };

    /// <summary>
    /// A beast's race: a head of 100 and a leg of 80.
    /// </summary>
    static readonly RaceData Beast = new()
    {
        StringId = "1-t",
        Name = "Gorillo",
        Anatomy = [new AnatomyEntry(Head, 80, 100), new AnatomyEntry(Leg, 80, 80)],
    };

    /// <summary>
    /// The medical context of a healing step, with the base game's healing constants.
    /// </summary>
    static MedicalContext Context() =>
        new(GameConstants.Default with { HealRateMult = 0.25f, BloodRecoveryRate = 0.04f, RestingHealRateMult = 2 }, BodyOptions.Default, Beast)
        {
            Toughness = 20,
            Strength = 50,
            Resting = true,
        };

    /// <summary>
    /// A beast down in a coma: its head well under 0, its leg a stump, low on blood and hungry, knocked out for 30 s.
    /// </summary>
    static MedicalState Hurt()
    {
        var medical = MedicalState.Create(Beast, 50);
        medical.Parts[0].Flesh = -40;
        medical.Parts[0].Stun = 10;
        medical.Parts[1].Limb = LimbState.Stump;
        medical.Parts[1].Flesh = 5;
        medical.Blood = 30;
        medical.Hunger = 120;
        medical.KnockOut(30);
        return medical;
    }

    [Fact]
    public void A_new_body_takes_the_health_the_beast_went_in_with()
    {
        var kept = StoredHealth.Of(Hurt());
        var body = MedicalState.Create(Beast, 50);

        kept.Restore(body);

        Assert.True(body.Unconscious);
        Assert.Equal(30, body.KoTimer);
        Assert.Equal(-40, body.Parts[0].Flesh);
        Assert.Equal(10, body.Parts[0].Stun);
        Assert.Equal(LimbState.Stump, body.Parts[1].Limb);
        Assert.Equal(5, body.Parts[1].Flesh);
        Assert.Equal(30, body.Blood);
        Assert.Equal(120, body.Hunger);
    }

    [Fact]
    public void Inside_a_beast_heals_four_times_as_fast_as_the_game_heals_a_tended_body()
    {
        var context = Context();
        var inside = Hurt();
        var outside = Hurt();

        StoredHealth.Recover(inside, 2, context);
        outside.Recover(2 * StoredHealth.HealRate, context);

        Assert.Equal(4, StoredHealth.HealRate);
        Assert.True(inside.Parts[0].Flesh > -40);
        Assert.Equal(outside.Parts[0].Flesh, inside.Parts[0].Flesh);
        Assert.Equal(outside.Blood, inside.Blood);
        Assert.Equal(outside.Unconscious, inside.Unconscious);
        Assert.Equal(120, inside.Hunger);
    }

    [Fact]
    public void A_beast_heals_for_its_time_inside_only()
    {
        var context = Context();
        var shortStay = Hurt();
        var longStay = Hurt();

        StoredHealth.Recover(shortStay, 0.01f, context);
        StoredHealth.Recover(longStay, 24, context);

        Assert.True(shortStay.Parts[0].Flesh < 0);
        Assert.True(longStay.Parts[0].Flesh > shortStay.Parts[0].Flesh);
    }

    [Fact]
    public void Health_is_kept_through_a_save_and_an_older_beast_has_none()
    {
        var beast = new StoredBeast("12-gamedata.base", "Gorillo", 0.8f, "Grumble", true, [], [], [], []) { Health = StoredHealth.Of(Hurt()) };
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) beast.Write(w);

        stream.Position = 0;
        using var r = new BinaryReader(stream);
        var read = StoredBeast.Read(r, HusbandrySystem.SaveVersion);

        Assert.Equal(stream.Length, stream.Position);
        Assert.NotNull(read.Health);
        Assert.Equal(beast.Health!.Parts, read.Health!.Parts);
        Assert.True(read.Health.Unconscious);
        Assert.Equal(30, read.Health.KoTimer);
        Assert.Equal(30, read.Health.Blood);

        using var older = new BinaryReader(new MemoryStream(Older()));
        Assert.Null(StoredBeast.Read(older, 7).Health);
    }

    /// <summary>
    /// A version 7 beast's bytes (no health).
    /// </summary>
    static byte[] Older()
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            new StoredBeast("12-gamedata.base", "Gorillo", 0.8f, "Grumble", true, [], [], [], []).Write(w);

        return stream.ToArray()[..^1];
    }

    [Fact]
    public void A_beast_that_went_in_rests_20_seconds_before_it_comes_out_again()
    {
        var bound = new BoundBeast(new StoredBeast("12-gamedata.base", "Gorillo", 0.8f, "Grumble", true, [], [], [], []))
        {
            UsedAt = 100,
            InAt = 100,
        };

        Assert.Equal(600, CapsuleSystem.RedeployTicks);
        Assert.Equal(CapsuleAction.Wait, CapsuleSystem.Decide(bound, 100));
        Assert.Equal(CapsuleAction.Resting, CapsuleSystem.Decide(bound, 100 + CapsuleSystem.SettleTicks));
        Assert.Equal(CapsuleAction.Resting, CapsuleSystem.Decide(bound, 100 + CapsuleSystem.RedeployTicks - 1));
        Assert.Equal(1, CapsuleSystem.RestTicks(bound, 100 + CapsuleSystem.RedeployTicks - 1));
        Assert.Equal(CapsuleAction.Summon, CapsuleSystem.Decide(bound, 100 + CapsuleSystem.RedeployTicks));

        bound.InAt = long.MinValue;
        Assert.Equal(CapsuleAction.Summon, CapsuleSystem.Decide(bound, 200));
    }
}
