using System.Reflection;

namespace Husbandry.Network;

/// <summary>
/// The settings a server decides for every player (docs/husbandry.md "Settings"): on a server every player's game holds the server's values and
/// only the host and admins change them. The engine's <c>ModSettingsGroup.MakeServerWide</c> (Meitou 0.53.0) is called by reflection, so on an
/// older game nothing changes and the server's own values still rule play, since only the server runs the mod's systems.
/// </summary>
public static class ServerSettings
{
    /// <summary>
    /// The capsule switches: they decide what every player may build and catch.
    /// </summary>
    public static readonly string[] Keys = [nameof(HusbandrySettings.CapsuleCrafting), nameof(HusbandrySettings.Capture)];

    /// <summary>
    /// The engine's method that makes a group's settings server-wide, by property name.
    /// </summary>
    public const string MakeServerWide = "MakeServerWide";

    /// <summary>
    /// Makes <see cref="Keys"/> server-wide in <paramref name="group"/> (the engine's settings group of the mod); false when the running game has
    /// no such method.
    /// </summary>
    public static bool Share(object group)
    {
        if (group.GetType().GetMethod(MakeServerWide, BindingFlags.Public | BindingFlags.Instance, [typeof(string[])]) is not { } method) return false;

        method.Invoke(group, [Keys]);
        return true;
    }
}
