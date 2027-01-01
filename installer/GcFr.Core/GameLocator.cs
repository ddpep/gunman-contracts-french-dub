using System.Text.RegularExpressions;

namespace GcFr.Core;

/// <summary>Finds the game folder from Steam libraries; registry access is left to the caller.</summary>
public static class GameLocator
{
    public const string GameFolder = "Gunman Contracts - Stand Alone";
    public const string DataFolder = "GunmanContracts_Data";
    public const string ExeName = "GunmanContracts.exe";

    static readonly Regex PathEntry = new("\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"");

    /// <summary>Library roots listed in steamapps/libraryfolders.vdf.</summary>
    public static IEnumerable<string> Libraries(string vdfText) =>
        PathEntry.Matches(vdfText).Cast<Match>().Select(m => Regex.Unescape(m.Groups[1].Value));

    public static bool IsGameDir(string dir) =>
        File.Exists(Path.Combine(dir, ExeName)) && Directory.Exists(Path.Combine(dir, DataFolder));

    /// <summary>First game folder found under the Steam roots, their libraries, then the fallbacks.</summary>
    public static string? Find(IEnumerable<string> steamRoots, IEnumerable<string> fallbacks)
    {
        var libraries = new List<string>();
        foreach (var root in steamRoots)
        {
            libraries.Add(root);
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                libraries.AddRange(Libraries(File.ReadAllText(vdf)));
        }
        var candidates = libraries.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(l => Path.Combine(l, "steamapps", "common", GameFolder))
            .Concat(fallbacks);
        return candidates.FirstOrDefault(IsGameDir);
    }
}
