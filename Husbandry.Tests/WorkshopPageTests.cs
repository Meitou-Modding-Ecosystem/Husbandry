using System.Buffers.Binary;
using System.Text.RegularExpressions;

namespace Husbandry.Tests;

/// <summary>
/// The Steam Workshop page's files in <c>docs/workshop/</c> (docs/steam-workshop.md "This mod's page"): steamcmd copies the description into a
/// VDF value as is and takes the preview only as a small image.
/// </summary>
public sealed class WorkshopPageTests
{
    #region Checks

    /// <summary>
    /// Largest preview Steam takes, in bytes.
    /// </summary>
    const long MaxPreviewBytes = 1024 * 1024;

    [Fact]
    public void The_description_fits_in_a_VDF_value()
    {
        string text = File.ReadAllText(Path.Combine(WorkshopDir(), "description.txt"));

        Assert.False(string.IsNullOrWhiteSpace(text), "The Workshop description is empty.");
        Assert.DoesNotContain('"', text);
        Assert.DoesNotContain('\\', text);
        Assert.True(text.All(c => c < 128), "The Workshop description is not ASCII.");
    }

    [Fact]
    public void The_preview_is_a_square_png_under_1_MB()
    {
        var file = new FileInfo(Path.Combine(WorkshopDir(), "preview.png"));
        byte[] head = new byte[24];
        using (var stream = file.OpenRead()) stream.ReadExactly(head);

        Assert.True(file.Length < MaxPreviewBytes, $"preview.png is {file.Length} bytes.");
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], head[..4]);

        int width = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(16, 4));
        int height = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(20, 4));
        Assert.True(width == height && width >= 512, $"preview.png is {width} x {height}.");
    }

    /// <summary>
    /// Where the description's pictures live: this repo's <c>docs/workshop/images/</c> on <c>beta</c>, which Steam loads by URL, so each must be committed there.
    /// </summary>
    const string ImageRoot = "https://raw.githubusercontent.com/Meitou-Modding-Ecosystem/Husbandry/beta/docs/workshop/images/";

    [Fact]
    public void The_descriptions_pictures_are_the_repos_screenshots()
    {
        string text = File.ReadAllText(Path.Combine(WorkshopDir(), "description.txt"));

        string[] images = [.. Regex.Matches(text, @"\[img\](.*?)\[/img\]").Select(m => m.Groups[1].Value)];

        Assert.Equal(5, images.Length);
        Assert.All(images, url => Assert.StartsWith(ImageRoot, url));
        Assert.All(images, url => Assert.True(File.Exists(Path.Combine(WorkshopDir(), "images", url[ImageRoot.Length..])), $"{url} is not in the repo"));
    }

    #endregion

    #region Files

    /// <summary>
    /// The repo's <c>docs/workshop</c> folder: the first found walking up from the test's output folder.
    /// </summary>
    static string WorkshopDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, "docs", "workshop");
            if (Directory.Exists(path)) return path;
        }

        throw new DirectoryNotFoundException("No docs/workshop above " + AppContext.BaseDirectory);
    }

    #endregion
}
