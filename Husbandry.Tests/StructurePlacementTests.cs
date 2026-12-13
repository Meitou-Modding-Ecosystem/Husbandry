using System.Text.Json;

namespace Husbandry.Tests;

/// <summary>
/// Every Husbandry structure can stand inside a building (Husbandry #209): the import makes <c>placement</c> <c>both</c> interior and exterior
/// furniture, and the game opens the player's nearby buildings in build mode only while the ghost is interior furniture.
/// </summary>
public sealed class StructurePlacementTests
{
    /// <summary>
    /// The structures' settings files copied beside the tests.
    /// </summary>
    static string[] Settings() => Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Structures"), "*.json");

    [Fact]
    public void Every_structure_is_found()
    {
        string[] names = [.. Settings().Select(f => Path.GetFileNameWithoutExtension(f)!).Order()];

        Assert.Equal<string>(["bone-pile", "capsule-bench", "hitching-post", "pet-station", "training-post"], names);
    }

    [Fact]
    public void Every_structure_can_be_placed_inside_and_outside()
    {
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

        foreach (string file in Settings())
        {
            using var settings = JsonDocument.Parse(File.ReadAllText(file), options);
            bool set = settings.RootElement.TryGetProperty("placement", out var placement);

            Assert.True(set && placement.GetString() == "both", $"{Path.GetFileName(file)} must set \"placement\": \"both\"");
        }
    }
}
