using System.Numerics;
using GutenStructure.Localisation;
using Husbandry.Network;
using Meitou.Game.Ui;

namespace Husbandry.Capsules;

/// <summary>
/// The capsules' interface (docs/husbandry.md "Beast Capsules"): the right-click row Throw Beast Capsule on a beast the viewer's characters may
/// catch, the pink mist where a thrown capsule lands and a filled capsule's tooltip lines (<see cref="CapsuleTooltip"/>). All run on the host's
/// thread and read only the snapshot's view (<see cref="HusbandryView"/>), so a joined player's game shows them too; choosing the row queues a
/// <see cref="ThrowCapsuleCommand"/> for the selection.
/// </summary>
/// <param name="faction">
/// The faction of the player whose game it is (<see cref="ViewFeed.Faction"/>).
/// </param>
public sealed class CapsuleUi(Func<HusbandryView> view, Func<int> faction, Action<Vector3> mist) : IUiExtension
{
    /// <summary>
    /// The row's caption.
    /// </summary>
    public const string Caption = "Throw Beast Capsule";

    /// <summary>
    /// The hidden overlay node whose frame plays the mist (<see cref="Mist"/>).
    /// </summary>
    string _mistKey = "";

    /// <summary>
    /// The landings already misted.
    /// </summary>
    readonly Landings _misted = new();

    public string Id => HusbandryMod.Id;

    public void Register(UiRegistration registration)
    {
        registration.AddCharacterMenuVerbs(Rows);
        _mistKey = registration.Key("throw-mist");
        registration.Contribute(UiSlots.Overlay, _ => Mist());
        registration.AddItemTooltipLines(Tooltip);
    }

    /// <summary>
    /// A filled capsule's lines (an older save's full capsule too); none for any other item.
    /// </summary>
    IEnumerable<UiItemTooltipLine> Tooltip(UiItemTooltipContext item)
    {
        bool filled = item.Record == HusbandryData.FilledCapsule
            || item.Record == HusbandryData.Capsule && CapsuleSystem.Key(item.ModTag) is not null;
        return filled ? CapsuleTooltip.Lines(CapsuleSystem.View(view().Beasts, item.ModTag)) : [];
    }

    /// <summary>
    /// The row, when the menu is for a beast the viewer may throw at (a wild one, or one of their own); none otherwise.
    /// </summary>
    IEnumerable<UiMenuVerb> Rows(UiMenuContext context)
    {
        var target = context.Target.Id;
        if (!view().Catchable.TryGetValue(target, out int owner) || !CapsuleThrows.MayThrowAt(owner, faction())) return [];

        var selected = context.Selected.ToArray();
        return [new UiMenuVerb(ModText.Get(Caption), () => context.Enqueue(new ThrowCapsuleCommand(selected, target) { Tick = context.Tick }))];
    }

    /// <summary>
    /// Once a frame (the overlay is arranged each frame): plays the mist at each landing not misted yet; the node itself shows nothing.
    /// </summary>
    UiNode Mist()
    {
        foreach (var landing in _misted.New(view().Landings)) mist(landing.At);

        return new UiNode(_mistKey) { Visible = false };
    }
}

/// <summary>
/// The landings an interface has misted (docs/husbandry.md "Multiplayer"): the view keeps each landing for a second, so every frame sees it again.
/// </summary>
public sealed class Landings
{
    /// <summary>
    /// The landings seen in the last view.
    /// </summary>
    HashSet<CapsuleThrows.Landing> _seen = [];

    /// <summary>
    /// The landings of <paramref name="now"/> not in the last view; remembers <paramref name="now"/>.
    /// </summary>
    public List<CapsuleThrows.Landing> New(IReadOnlyList<CapsuleThrows.Landing> now)
    {
        var fresh = now.Where(l => !_seen.Contains(l)).ToList();
        if (fresh.Count > 0 || _seen.Count != now.Count) _seen = [.. now];
        return fresh;
    }
}
