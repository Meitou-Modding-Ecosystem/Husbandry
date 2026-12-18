using Meitou.Simulation;

namespace Husbandry.Network;

/// <summary>
/// Publishes <see cref="HusbandryView"/> with each snapshot from what Husbandry's system published last (docs/husbandry.md "Multiplayer"). The
/// system replaces each part whole when it changes, so the view itself is kept while every part is the same object as last time.
/// </summary>
public sealed class ViewSource(Func<HusbandrySystem?> system) : ISnapshotSource
{
    /// <summary>
    /// The view published last.
    /// </summary>
    HusbandryView _last = HusbandryView.Empty;

    public object? Publish(World world)
    {
        var next = Build();
        if (!Same(next, _last)) _last = next;
        return _last;
    }

    /// <summary>
    /// The view from the system now (<see cref="HusbandryView.Empty"/>'s parts before it runs).
    /// </summary>
    HusbandryView Build()
    {
        if (system() is not { } s) return HusbandryView.Empty;

        return new HusbandryView
        {
            Rows = s.Status.All,
            Posts = s.Roster.All,
            Catchable = s.Throws.CatchableView,
            Flights = s.Throws.Flights,
            Landings = s.Throws.Landings,
            Beasts = s.Capsules.Views,
        };
    }

    /// <summary>
    /// Whether every part of <paramref name="a"/> is the same object as in <paramref name="b"/>.
    /// </summary>
    public static bool Same(HusbandryView a, HusbandryView b) =>
        ReferenceEquals(a.Rows, b.Rows) && ReferenceEquals(a.Posts, b.Posts) && ReferenceEquals(a.Catchable, b.Catchable)
        && ReferenceEquals(a.Flights, b.Flights) && ReferenceEquals(a.Landings, b.Landings) && ReferenceEquals(a.Beasts, b.Beasts);
}

/// <summary>
/// The view the interface reads (docs/husbandry.md "Multiplayer"): taken from the shown snapshot once a frame, on the host and on a joined
/// player's game alike, with the faction whose game it is.
/// </summary>
public sealed class ViewFeed
{
    /// <summary>
    /// The view of the snapshot shown now (<see cref="HusbandryView.Empty"/> before a world runs).
    /// </summary>
    public HusbandryView Current { get; private set; } = HusbandryView.Empty;

    /// <summary>
    /// The faction of the player whose game shows the snapshot (-1 before a game starts).
    /// </summary>
    public int Faction { get; private set; } = -1;

    /// <summary>
    /// Takes the view and the viewer's faction out of <paramref name="snapshot"/>.
    /// </summary>
    public void Take(WorldSnapshot? snapshot)
    {
        Current = snapshot?.Extra<HusbandryView>() ?? HusbandryView.Empty;
        Faction = snapshot?.Viewer.Faction ?? -1;
    }
}
