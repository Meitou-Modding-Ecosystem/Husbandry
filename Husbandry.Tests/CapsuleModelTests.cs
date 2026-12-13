using System.Text.Json;

namespace Husbandry.Tests;

/// <summary>
/// Every capsule's model is imported at <see cref="Size"/> (docs/husbandry.md "Beast Capsules"): the game draws a dropped item at its mesh's size,
/// and at 0.11 m a capsule on the ground was hard to see.
/// </summary>
public sealed class CapsuleModelTests
{
    /// <summary>
    /// The longest side of each capsule's model, in metres.
    /// </summary>
    const double Size = 0.33;

    [Fact]
    public void Every_capsule_model_is_imported_three_times_hand_size()
    {
        string[] files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "ItemModels"), "*-capsule.json");

        Assert.Equal(3, files.Length);
        foreach (string file in files)
        {
            using var settings = JsonDocument.Parse(File.ReadAllText(file));

            Assert.Equal(Size, settings.RootElement.GetProperty("size").GetDouble(), 3);
        }
    }
}
