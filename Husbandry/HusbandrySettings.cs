using AnimalBehaviors;
using Meitou.Modding;

namespace Husbandry;

/// <summary>
/// The player's settings (docs/husbandry.md "Settings"), shown under the mod's row on the Settings screen. The system copies them at each check.
/// </summary>
public sealed class HusbandrySettings
{
    /// <summary>
    /// Whether hitched pairs breed.
    /// </summary>
    [Setting("Breeding", Hint = "Hitched adult pairs of the same kind try for a pup.")]
    public bool Breeding { get; set; } = true;

    /// <summary>
    /// Game days between one female's tries.
    /// </summary>
    [Setting("Days between tries", Hint = "Each paired female tries this often.", Min = 1, Max = 30, Step = 1)]
    public int DaysBetweenTries { get; set; } = 3;

    /// <summary>
    /// The chance of a pup when both parents are well fed (hunger 2 or more), in percent.
    /// </summary>
    [Setting("Chance well fed (%)", Min = 0, Max = 100, Step = 5)]
    public int ChanceWellFed { get; set; } = 50;

    /// <summary>
    /// The chance when the hungrier parent is hungry (hunger 1 to 2), in percent.
    /// </summary>
    [Setting("Chance hungry (%)", Min = 0, Max = 100, Step = 5)]
    public int ChanceHungry { get; set; } = 25;

    /// <summary>
    /// The chance when the hungrier parent is starving (hunger below 1), in percent.
    /// </summary>
    [Setting("Chance starving (%)", Min = 0, Max = 100, Step = 5)]
    public int ChanceStarving { get; set; } = 10;

    /// <summary>
    /// Whether the Hive Beastmaster sells animals in Mourn's bar.
    /// </summary>
    [Setting("Beastmaster of Mourn", Hint = "A hiver in Mourn's bar sells garru, crabs and bonedogs, a male and a female of each.")]
    public bool Beastmaster { get; set; } = true;

    /// <summary>
    /// Whether Beast Capsules can be crafted: off, the Capsule Bench can't be built and a bench already built stops making them (docs/husbandry.md
    /// "Settings"). Server-wide (<see cref="Network.ServerSettings"/>).
    /// </summary>
    [Setting("Capsule crafting", Hint = "The Capsule Bench can be built and makes Beast Capsules. Off, capsules are rare: the bench can't be built"
        + " and one already built makes nothing.")]
    public bool CapsuleCrafting { get; set; } = true;

    /// <summary>
    /// Whether beasts can be caught in Beast Capsules at all (docs/husbandry.md "Settings"): off, nothing is caught or called back in, no capsule
    /// is crafted or sold, and a beast already in a capsule can still be let out. Server-wide (<see cref="Network.ServerSettings"/>).
    /// </summary>
    [Setting("Beast capture", Hint = "Beasts can be caught in Beast Capsules. Off, nothing can be caught or called back into a capsule, and no"
        + " capsule is crafted or sold. Beasts already in a capsule can still be let out.")]
    public bool Capture { get; set; } = true;

    /// <summary>
    /// Whether capsules are made: crafting is on and capture is too (a capsule is no use without capture).
    /// </summary>
    public bool CraftsCapsules => CapsuleCrafting && Capture;

    /// <summary>
    /// A copy, for the simulation to read without the settings page changing it mid-check.
    /// </summary>
    public HusbandrySettings Copy() => (HusbandrySettings)MemberwiseClone();

    /// <summary>
    /// The mod version whose What's new window the player closed ("" for none; GutenStructure docs/whats-new.md). Never shown in the menu.
    /// </summary>
    [Setting("What's new seen at", VisibleWhen = nameof(HideSeenVersion))]
    public string SeenVersion { get; set; } = "";

    /// <summary>
    /// Always false: hides <see cref="SeenVersion"/> from the settings page.
    /// </summary>
    public bool HideSeenVersion => false;
}
