using System.Collections.Frozen;
using Meitou.Game.Ui;
using Meitou.Simulation;

namespace Husbandry.Training;

/// <summary>
/// What each trainer, training animal and Bone Pile hunter is doing, for a line in the character panel (docs/husbandry.md "Character panel"):
/// the HUD's Goal line shows only AI goals, so a job the mod runs reads "Aimless" there. Written at each training check, read on the host's
/// thread.
/// </summary>
public sealed class Doings
{
    /// <summary>
    /// The line's value by character.
    /// </summary>
    volatile FrozenDictionary<CharacterId, string> _doing = FrozenDictionary<CharacterId, string>.Empty;

    /// <summary>
    /// What the character is doing, or null when Husbandry runs nothing for it.
    /// </summary>
    public string? Of(CharacterId id) => _doing.GetValueOrDefault(id);

    /// <summary>
    /// Rebuilds the values from this check's lessons and hunters: a trainer is "Training: (animal)", its animal "Training: (skill)", an animal
    /// without a trainer "Waiting for a trainer", a hunter what its leg is ("Out hunting", "Resting", "Coming back").
    /// </summary>
    public void Publish(World world, IReadOnlyList<Lesson> lessons, IReadOnlyList<Hunting.View> hunters)
    {
        var table = world.Characters;
        var doing = new Dictionary<CharacterId, string>();
        string training = HusbandryText.Get("Training");
        foreach (var lesson in lessons)
        {
            var animal = lesson.Animal;
            if (lesson.Trainer < 0)
            {
                doing[table.IdOf(animal.Slot)] = HusbandryText.Get("Waiting for a trainer");
                continue;
            }

            doing[table.IdOf(animal.Slot)] = HusbandryText.Format("{1}: {2}", training, HusbandryText.Get(lesson.Skill.Short));
            doing[table.IdOf(lesson.Trainer)] = HusbandryText.Format("{1}: {2}", training, animal.Cold.Name);
        }

        foreach (var hunter in hunters)
        {
            if (Slot(table, hunter.Animal) is { } slot) doing[table.IdOf(slot)] = HusbandryText.Get(hunter.Doing);
        }

        _doing = doing.ToFrozenDictionary();
    }

    /// <summary>
    /// The slot of a living character, or null.
    /// </summary>
    static int? Slot(CharacterTable table, CharacterCold cold)
    {
        for (int s = 0; s < table.HighWater; s++)
        {
            if (table.Next[s].Alive && ReferenceEquals(table.Cold(s), cold)) return s;
        }

        return null;
    }
}

/// <summary>
/// Shows <see cref="Doings"/> as a "Doing" line under the selected character's stats.
/// </summary>
public sealed class DoingsUi(Func<Doings?> doings) : IUiExtension
{
    public string Id => HusbandryMod.Id + ".doings";

    public void Register(UiRegistration registration) => registration.AddCharacterPanelLines(Lines);

    /// <summary>
    /// The line for the panel's character, or none.
    /// </summary>
    IEnumerable<UiCharacterLine> Lines(UiCharacterContext context)
    {
        if (doings()?.Of(context.Id) is not { } doing) return [];

        return [new UiCharacterLine(HusbandryText.Get("Doing"), doing)];
    }
}
