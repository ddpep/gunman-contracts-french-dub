using System.Security.Cryptography;
using System.Text.Json;
using GcFr.Core;

namespace GcFr.Tests;

public sealed class PatcherTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("gcfr").FullName;
    string Data => Path.Combine(root, "data");
    string Pkg => Path.Combine(root, "pkg");

    public void Dispose() => Directory.Delete(root, recursive: true);

    static string Hex(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    static byte[] Bytes(int n, int seed)
    {
        var b = new byte[n];
        new Random(seed).NextBytes(b);
        return b;
    }

    /// <summary>Writes a game file and a package turning it into its patched version:
    /// each (off, len, data) replaces orig[off..off+len] with data.</summary>
    Dictionary<string, object> MakeFile(string rel, byte[] orig, params (int off, int len, byte[] data)[] edits)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Data, rel))!);
        File.WriteAllBytes(Path.Combine(Data, rel), orig);
        Directory.CreateDirectory(Path.Combine(Pkg, "blobs"));
        var outBytes = new List<byte>();
        var blob = new List<byte>();
        var ops = new List<object>();
        var pos = 0;
        void Game(int from, int to)
        {
            if (to <= from) return;
            ops.Add(new Dictionary<string, object> { ["from"] = "game", ["offset"] = from, ["length"] = to - from });
            outBytes.AddRange(orig[from..to]);
        }
        foreach (var (off, len, data) in edits)
        {
            Game(pos, off);
            ops.Add(new Dictionary<string, object> { ["from"] = "blob", ["offset"] = blob.Count, ["length"] = data.Length });
            blob.AddRange(data);
            outBytes.AddRange(data);
            pos = off + len;
        }
        Game(pos, orig.Length);
        var blobBytes = blob.ToArray();
        var blobPath = $"blobs/{Hex(blobBytes)}.bin";
        File.WriteAllBytes(Path.Combine(Pkg, blobPath), blobBytes);
        var result = outBytes.ToArray();
        return new()
        {
            ["path"] = rel, ["size_in"] = orig.Length, ["sha256_in"] = Hex(orig),
            ["size_out"] = result.Length, ["sha256_out"] = Hex(result),
            ["blob"] = blobPath, ["blob_size"] = blobBytes.Length, ["blob_sha256"] = Hex(blobBytes),
            ["ops"] = ops, ["_expected"] = result,
        };
    }

    Patcher Write(int format = Package.SupportedFormat, params Dictionary<string, object>[] files)
    {
        var json = files.Select(f => f.Where(kv => kv.Key != "_expected").ToDictionary());
        File.WriteAllText(Path.Combine(Pkg, "package.json"), JsonSerializer.Serialize(
            new { format, name = "test", version = "1.0.0", files = json }));
        return new Patcher(Data, Pkg, Package.Load(Pkg));
    }

    (Dictionary<string, object> assets, Dictionary<string, object> res) TwoFiles()
    {
        var assets = MakeFile("resources.assets", Bytes(10_000, 1),
            (8, 4, [1, 2, 3, 4]), (5000, 300, Bytes(1200, 2)), (9000, 8, Bytes(8, 3)));
        var res = MakeFile("resources.resource", Bytes(5000, 4), (5000, 0, Bytes(7000, 5)));
        return (assets, res);
    }

    [Fact]
    public void Apply_produces_the_patched_files_then_is_idempotent()
    {
        var (a, r) = TwoFiles();
        var p = Write(files: [a, r]);

        Assert.Equal(2, p.Apply().Count);
        Assert.Equal((byte[])a["_expected"], File.ReadAllBytes(Path.Combine(Data, "resources.assets")));
        Assert.Equal((byte[])r["_expected"], File.ReadAllBytes(Path.Combine(Data, "resources.resource")));
        Assert.All(p.Status().Values, s => Assert.Equal(FileState.Installed, s));
        Assert.Empty(p.Apply());
    }

    [Fact]
    public void Restore_brings_back_the_originals()
    {
        var (a, r) = TwoFiles();
        var orig = File.ReadAllBytes(Path.Combine(Data, "resources.assets"));
        var p = Write(files: [a, r]);
        p.Apply();

        Assert.Equal(2, p.Restore().Count);
        Assert.Equal(orig, File.ReadAllBytes(Path.Combine(Data, "resources.assets")));
        Assert.All(p.Status().Values, s => Assert.Equal(FileState.Original, s));
    }

    [Fact]
    public void Unknown_game_version_writes_nothing()
    {
        var (a, r) = TwoFiles();
        var p = Write(files: [a, r]);
        var path = Path.Combine(Data, "resources.resource");
        var changed = File.ReadAllBytes(path);
        changed[0] ^= 0xFF;
        File.WriteAllBytes(path, changed);

        var e = Assert.Throws<PatchException>(() => p.Apply());
        Assert.Contains("resources.resource (Unknown)", e.Message);
        Assert.Equal(Hex(File.ReadAllBytes(Path.Combine(Data, "resources.assets"))), (string)a["sha256_in"]);
        Assert.False(Directory.Exists(Path.Combine(Data, Patcher.BackupDir)));
    }

    [Fact]
    public void Corrupted_blob_in_the_second_file_leaves_the_first_untouched()
    {
        var (a, r) = TwoFiles();
        var p = Write(files: [a, r]);
        var blob = Directory.GetFiles(Path.Combine(Pkg, "blobs")).Single(f => new FileInfo(f).Length == 7000);
        var bytes = File.ReadAllBytes(blob);
        bytes[100] ^= 1;
        File.WriteAllBytes(blob, bytes);

        var e = Assert.Throws<PatchException>(() => p.Apply());
        Assert.Contains("corrupted", e.Message);
        Assert.Equal(FileState.Original, p.Status()["resources.assets"]);
        Assert.Empty(Directory.GetFiles(Data, "*.gcfr-tmp"));
    }

    [Fact]
    public void Running_game_blocks_apply_and_restore()
    {
        var (a, r) = TwoFiles();
        Write(files: [a, r]);
        var p = new Patcher(Data, Pkg, Package.Load(Pkg), gameRunning: () => true);

        Assert.Contains("running", Assert.Throws<PatchException>(() => p.Apply()).Message);
        Assert.Throws<PatchException>(() => p.Restore());
        Assert.Equal(FileState.Original, p.Status()["resources.assets"]);
    }

    [Fact]
    public void Package_with_a_newer_format_is_refused()
    {
        var (a, _) = TwoFiles();
        var e = Assert.Throws<PatchException>(() => Write(format: 3, files: [a]));
        Assert.Contains("update the installer", e.Message);
    }

    [Fact]
    public void Paths_escaping_the_game_folder_are_refused()
    {
        var (a, _) = TwoFiles();
        a["path"] = "../evil.dll";
        Assert.Throws<PatchException>(() => Write(files: [a]));
    }

    [Fact]
    public void Declared_size_inconsistent_with_ops_is_refused()
    {
        var (a, _) = TwoFiles();
        a["size_out"] = (int)a["size_out"] + 1;
        var e = Assert.Throws<PatchException>(() => Write(files: [a]));
        Assert.Contains("declares", e.Message);
    }

    [Fact]
    public void Op_reading_outside_the_blob_is_refused()
    {
        var (a, _) = TwoFiles();
        var ops = (List<object>)a["ops"];
        ((Dictionary<string, object>)ops.First(o => (string)((Dictionary<string, object>)o)["from"] == "blob"))["offset"] = (int)a["blob_size"];
        Assert.Contains("out of range", Assert.Throws<PatchException>(() => Write(files: [a])).Message);
    }

    [Fact]
    public void Unknown_op_source_is_refused()
    {
        var (a, _) = TwoFiles();
        ((Dictionary<string, object>)((List<object>)a["ops"])[0])["from"] = "disk";
        Assert.Contains("unknown op source", Assert.Throws<PatchException>(() => Write(files: [a])).Message);
    }

    [Fact]
    public void Moved_original_bytes_are_copied_from_the_players_file()
    {
        var orig = Bytes(4000, 9);
        var a = MakeFile("moved.assets", orig, (0, 0, [7, 7]));
        var ops = (List<object>)a["ops"];
        ops.Add(new Dictionary<string, object> { ["from"] = "game", ["offset"] = 100, ["length"] = 500 });
        var expected = ((byte[])a["_expected"]).Concat(orig[100..600]).ToArray();
        a["size_out"] = expected.Length;
        a["sha256_out"] = Hex(expected);
        var p = Write(files: [a]);

        p.Apply();
        Assert.Equal(expected, File.ReadAllBytes(Path.Combine(Data, "moved.assets")));
        Assert.Equal(2, new FileInfo(Path.Combine(Pkg, (string)a["blob"])).Length);
    }
}
