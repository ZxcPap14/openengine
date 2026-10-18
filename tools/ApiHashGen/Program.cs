using OpenEngine.Contracts.Modules;
using OpenEngine.Modules.Loading;

var hash = ApiSurfaceHash.Compute(typeof(IEngineModule).Assembly);

if (args is ["--check", var baselinePath])
{
    if (!File.Exists(baselinePath))
    {
        Console.Error.WriteLine($"Baseline '{baselinePath}' was not found.");
        return 2;
    }

    var expected = File.ReadAllText(baselinePath).Trim();
    if (!string.Equals(expected, hash, StringComparison.OrdinalIgnoreCase))
    {
        Console.Error.WriteLine($"Contracts surface changed. Expected {expected}, actual {hash}.");
        Console.Error.WriteLine("Update docs/api/contracts.hash in the same commit and reference an ADR.");
        return 1;
    }

    Console.WriteLine($"Contracts surface unchanged: {hash}");
    return 0;
}

Console.WriteLine(hash);
return 0;
