using System.Text.RegularExpressions;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests;

/// <summary>
/// What the marketplace shows for the plugin: the tags in <c>plugin.json</c> and the images in the
/// <c>screenshots</c> folder that ships in the package, the cover included. The marketplace refuses a package whose
/// tags or images break its rules, so these tests fail first, in this repository, instead of at publish time.
/// </summary>
public sealed partial class PluginListingTests
{
    /// <summary>The most tags a manifest may list.</summary>
    private const int MaxTags = 10;

    /// <summary>The largest screenshot the marketplace accepts, in bytes (2 MiB).</summary>
    private const int MaxImageBytes = 2 * 1024 * 1024;

    /// <summary>The largest side of a screenshot the marketplace accepts, in pixels.</summary>
    private const int MaxSidePixels = 8000;

    /// <summary>The width every listing image has, in pixels.</summary>
    private const int ImageWidth = 1600;

    /// <summary>The height every listing image has, in pixels.</summary>
    private const int ImageHeight = 1000;

    /// <summary>The most screenshots a listing may carry.</summary>
    private const int MaxScreenshots = 10;

    /// <summary>The fewest images the listing needs: the cover and one screenshot.</summary>
    private const int MinScreenshots = 2;

    /// <summary>The cover file name.</summary>
    private const string CoverFile = "2checkout-cover.webp";

    /// <summary>A tag: 2 to 30 lowercase letters, digits or hyphens.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("^[a-z0-9-]{2,30}$", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    /// <summary>
    /// Asserts that an image is a real WebP inside the marketplace limits and has exactly the size every
    /// listing image has.
    /// </summary>
    /// <param name="file">The image file.</param>
    private static void AssertListingImage(string file)
    {
        var bytes = File.ReadAllBytes(file);
        var size = PluginFiles.ReadWebpSize(bytes);

        Assert.InRange(bytes.Length, 1, MaxImageBytes);
        Assert.NotNull(size);
        Assert.InRange(size.Value.Width, 1, MaxSidePixels);
        Assert.InRange(size.Value.Height, 1, MaxSidePixels);
        Assert.Equal((ImageWidth, ImageHeight), size.Value);
    }

    /// <summary>The manifest lists one to ten tags, each well formed, none twice.</summary>
    [Fact]
    public void Manifest_ListsWellFormedTags()
    {
        using var manifest = PluginFiles.ReadManifest();
        var tags = manifest.RootElement.GetProperty("tags")
            .EnumerateArray()
            .Select(tag => tag.GetString() ?? string.Empty)
            .ToList();

        Assert.NotEmpty(tags);
        Assert.True(tags.Count <= MaxTags, "A manifest lists at most 10 tags.");
        Assert.Equal(tags.Count, tags.Distinct().Count());
        Assert.All(tags, tag => Assert.Matches(TagPattern(), tag));
    }

    /// <summary>The cover is among the images that ship in the package.</summary>
    [Fact]
    public void Screenshots_ContainTheCover()
    {
        Assert.True(File.Exists(Path.Combine(PluginFiles.RepositoryRoot(), "screenshots", CoverFile)));
    }

    /// <summary>
    /// Every image in the screenshots folder, the cover included, is a real WebP inside the marketplace limits at the
    /// listing size, there are at most ten, and each has its editable SVG source in the design folder.
    /// </summary>
    [Fact]
    public void Screenshots_AreWithinTheMarketplaceLimitsAndHaveSources()
    {
        var root = PluginFiles.RepositoryRoot();
        var files = Directory.GetFiles(Path.Combine(root, "screenshots"), "*.webp");

        Assert.InRange(files.Length, MinScreenshots, MaxScreenshots);
        foreach (var file in files)
        {
            AssertListingImage(file);
            var source = Path.Combine(root, "design", Path.GetFileNameWithoutExtension(file) + ".svg");
            Assert.True(File.Exists(source), file + " needs its SVG source");
        }
    }

    /// <summary>
    /// The editable source of the cover stays in the repository, so the picture can be changed without redrawing it.
    /// </summary>
    [Fact]
    public void Cover_HasItsSvgSource()
    {
        var path = Path.Combine(PluginFiles.RepositoryRoot(), "design", "2checkout-cover.svg");

        Assert.True(File.Exists(path));
        Assert.Contains("<svg", File.ReadAllText(path), StringComparison.Ordinal);
    }
}
