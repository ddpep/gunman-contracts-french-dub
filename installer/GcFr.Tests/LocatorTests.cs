using System.Text.Json;
using GcFr.Core;

namespace GcFr.Tests;

public sealed class LocatorTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("gcfr-loc").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    string MakeGame(string library)
    {
        var dir = Path.Combine(library, "steamapps", "common", GameLocator.GameFolder);
        Directory.CreateDirectory(Path.Combine(dir, GameLocator.DataFolder));
        File.WriteAllText(Path.Combine(dir, GameLocator.ExeName), "");
        return dir;
    }

    [Fact]
    public void Vdf_paths_are_unescaped()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0" { "path"  "C:\\Program Files (x86)\\Steam"  "label" "" }
                "1" { "path"		"D:\\Jeux\\SteamLibrary" }
            }
            """;
        Assert.Equal([@"C:\Program Files (x86)\Steam", @"D:\Jeux\SteamLibrary"], GameLocator.Libraries(vdf));
    }

    [Fact]
    public void Game_in_a_secondary_library_is_found()
    {
        var steam = Path.Combine(root, "Steam");
        var library = Path.Combine(root, "Other Library");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            $"\"libraryfolders\" {{ \"1\" {{ \"path\" \"{library.Replace(@"\", @"\\")}\" }} }}");
        var game = MakeGame(library);

        Assert.Equal(game, GameLocator.Find([steam], []));
    }

    [Fact]
    public void Folder_without_the_exe_is_not_the_game()
    {
        var game = MakeGame(Path.Combine(root, "Steam"));
        File.Delete(Path.Combine(game, GameLocator.ExeName));
        Assert.Null(GameLocator.Find([Path.Combine(root, "Steam")], [game]));
    }

    void MakePackage(string dir, string version, int format = Package.SupportedFormat)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "package.json"), JsonSerializer.Serialize(
            new { format, name = "GC-FR", version, files = Array.Empty<object>() }));
    }

    [Fact]
    public void Highest_version_wins_and_bad_packages_are_reported()
    {
        var packages = Path.Combine(root, "packages");
        MakePackage(Path.Combine(packages, "a"), "1.10.0");
        MakePackage(Path.Combine(packages, "b"), "1.2.0");
        MakePackage(Path.Combine(packages, "c"), "9.0.0", format: 99);
        Directory.CreateDirectory(Path.Combine(packages, "d"));
        File.WriteAllText(Path.Combine(packages, "d", "package.json"), "{ not json");

        var (best, rejected) = PackageLocator.Pick(packages);

        Assert.Equal("1.10.0", best!.Package.Version);
        Assert.Equal(2, rejected.Count);
    }

    [Theory]
    [InlineData("1.10.0", "1.9.9", 1)]
    [InlineData("v1.2", "1.2.0", 0)]
    [InlineData("1.0.0", "1.0.1", -1)]
    [InlineData("0.3.0", "0.3.0-dev", 1)]
    [InlineData("0.3.0-dev", "0.2.9", 1)]
    [InlineData("0.3.0-dev2", "0.3.0-dev1", 1)]
    public void Versions_compare_numerically(string a, string b, int expected) =>
        Assert.Equal(expected, Math.Sign(PackageLocator.CompareVersions(a, b)));
}
