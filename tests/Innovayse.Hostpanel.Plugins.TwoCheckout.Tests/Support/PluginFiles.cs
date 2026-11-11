using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>Finds and reads the files of the repository that the release and listing tests check, in one place.</summary>
internal static class PluginFiles
{
    /// <summary>Finds the repository root: the nearest folder above the test output that holds a solution file.</summary>
    /// <returns>The repository root folder.</returns>
    /// <exception cref="InvalidOperationException">No solution file was found above the test output.</exception>
    public static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && folder.GetFiles("*.sln").Length == 0)
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("The repository root was not found above the test output.");
    }

    /// <summary>Reads the text of the manifest as written in the repository.</summary>
    /// <returns>The content of <c>plugin.json</c>.</returns>
    public static string ReadManifestText()
    {
        return File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "Innovayse.Hostpanel.Plugins.TwoCheckout", "plugin.json"));
    }

    /// <summary>Reads the manifest as written in the repository.</summary>
    /// <returns>The parsed manifest; the caller disposes it.</returns>
    public static JsonDocument ReadManifest()
    {
        return JsonDocument.Parse(ReadManifestText());
    }
}
