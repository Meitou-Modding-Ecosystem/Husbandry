using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace Husbandry.Capsules;

/// <summary>
/// One body part as a beast went into its capsule: its string id (LOCATIONAL_DAMAGE, the save's <c>sid</c>), flesh, treated damage, extra
/// buffer, stun, wear and whether it is a stump or crushed.
/// </summary>
public sealed record StoredPart(string Sid, float Flesh, float Bandage, float Rig, float Stun, float Wear, LimbState Limb);

/// <summary>
/// A beast's health as it went into its capsule (docs/husbandry.md "Beast Capsules"), so a summon brings it back as hurt as it was, healed for its
/// time inside (<see cref="Recover"/>): blood, hunger, food in the stomach, the knock-out and every part. Wounds are not kept: the beast is
/// tended inside, so nothing bleeds.
/// </summary>
public sealed record StoredHealth(float Blood, float Hunger, float Fed, bool Unconscious, float KoTimer, IReadOnlyList<StoredPart> Parts)
{
    /// <summary>
    /// How much faster a beast heals inside its capsule than out of it: as in a bed of four times the healing.
    /// </summary>
    public const float HealRate = 4;

    /// <summary>
    /// A body's health now.
    /// </summary>
    public static StoredHealth Of(MedicalState medical) =>
        new(medical.Blood, medical.Hunger, medical.Fed, medical.Unconscious, medical.KoTimer, [.. medical.Parts.Select(PartOf)]);

    /// <summary>
    /// One part's state; a replaced limb (a beast has none) is kept as a stump.
    /// </summary>
    static StoredPart PartOf(HealthPart p)
    {
        var limb = p.Limb is LimbState.Crushed ? LimbState.Crushed : p.Limb is LimbState.Original ? LimbState.Original : LimbState.Stump;
        return new StoredPart(p.Template.StringId, p.Flesh, p.Bandage, p.Rig, p.Stun, p.Wear, limb);
    }

    /// <summary>
    /// Gives a new body this health: each part by its string id (a part the new body has but this lacks stays as it was made), then the knock-out.
    /// </summary>
    public void Restore(MedicalState medical)
    {
        medical.Blood = Blood;
        medical.Hunger = Hunger;
        medical.Fed = Fed;
        foreach (var part in medical.Parts)
        {
            if (Parts.FirstOrDefault(s => s.Sid == part.Template.StringId) is { } kept) RestorePart(part, kept);
        }

        if (Unconscious) medical.KnockOut(KoTimer);
    }

    /// <summary>
    /// Gives a part its kept state.
    /// </summary>
    static void RestorePart(HealthPart part, StoredPart kept)
    {
        part.Flesh = kept.Flesh;
        part.Bandage = kept.Bandage;
        part.Rig = kept.Rig;
        part.Stun = kept.Stun;
        part.Wear = kept.Wear;
        part.Limb = kept.Limb;
    }

    /// <summary>
    /// Heals a body for <paramref name="hours"/> game hours inside the capsule, <see cref="HealRate"/> times as fast as the game's own healing of a
    /// tended body (<see cref="MedicalState.Recover"/>: every wound treated and healing, stun gone, blood back at the resting rate, the knock-out
    /// counting down, and the beast waking once its vital parts and blood allow). Hunger stands still inside.
    /// </summary>
    public static void Recover(MedicalState medical, float hours, in MedicalContext context) => medical.Recover(hours * HealRate, context);

    #region Saving

    /// <summary>
    /// Writes it (sidecar version 8).
    /// </summary>
    public void Write(BinaryWriter w)
    {
        w.Write(Blood);
        w.Write(Hunger);
        w.Write(Fed);
        w.Write(Unconscious);
        w.Write(KoTimer);
        w.Write(Parts.Count);
        foreach (var p in Parts)
        {
            w.Write(p.Sid);
            w.Write(p.Flesh);
            w.Write(p.Bandage);
            w.Write(p.Rig);
            w.Write(p.Stun);
            w.Write(p.Wear);
            w.Write((byte)p.Limb);
        }
    }

    /// <summary>
    /// Reads one back.
    /// </summary>
    public static StoredHealth Read(BinaryReader r)
    {
        float blood = r.ReadSingle();
        float hunger = r.ReadSingle();
        float fed = r.ReadSingle();
        bool unconscious = r.ReadBoolean();
        float koTimer = r.ReadSingle();
        var parts = Enumerable.Range(0, r.ReadInt32()).Select(_ => ReadPart(r)).ToList();
        return new StoredHealth(blood, hunger, fed, unconscious, koTimer, parts);
    }

    /// <summary>
    /// Reads one part back.
    /// </summary>
    static StoredPart ReadPart(BinaryReader r) =>
        new(r.ReadString(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), (LimbState)r.ReadByte());

    /// <summary>
    /// Adds it to the state hash.
    /// </summary>
    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(Blood);
        hasher.Add(Hunger);
        hasher.Add(Unconscious);
        foreach (var p in Parts)
        {
            hasher.Add(Rng.StableHash(p.Sid));
            hasher.Add(p.Flesh);
            hasher.Add(p.Bandage);
        }
    }

    #endregion
}
