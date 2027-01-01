using GcFr.Core;

if (args.Length != 3 || args[0] is not ("status" or "apply" or "restore"))
{
    Console.Error.WriteLine("usage: gcfr status|apply|restore <game folder> <package dir>");
    return 2;
}

var (action, dataDir, packageDir) = (args[0], args[1], args[2]);
try
{
    var package = Package.Load(packageDir);
    var patcher = new Patcher(dataDir, packageDir, package);
    Console.WriteLine($"{package.Name} {package.Version}");
    switch (action)
    {
        case "status":
            foreach (var (path, state) in patcher.Status())
                Console.WriteLine($"  {path}: {state}");
            break;
        case "apply":
            var done = patcher.Apply(m => Console.WriteLine("  " + m));
            Console.WriteLine(done.Count == 0 ? "already installed" : $"installed {done.Count} file(s)");
            break;
        case "restore":
            Console.WriteLine($"restored {patcher.Restore().Count} file(s)");
            break;
    }
    return 0;
}
catch (PatchException e)
{
    Console.Error.WriteLine("REFUSED: " + e.Message);
    return 1;
}
