namespace OpenEngine.Core.Assets;

/// <summary>FNV-1a 64 over bytes — the same hash the contracts surface and component layouts use.</summary>
/// <remarks>
/// One hash function across the engine keeps reasoning simple: it is not cryptographic, it only
/// needs to detect change, and it is deterministic across processes unlike string hashing.
/// </remarks>
public static class AssetHash
{
    private const ulong OffsetBasis = 14695981039346656037UL;
    private const ulong Prime = 1099511628211UL;

    /// <summary>Hashes the whole span.</summary>
    public static ulong Compute(ReadOnlySpan<byte> bytes)
    {
        var hash = OffsetBasis;
        foreach (var b in bytes)
        {
            hash ^= b;
            hash *= Prime;
        }

        return hash;
    }

    /// <summary>Hashes a file; the caller handles missing files.</summary>
    public static ulong ComputeFile(string path)
    {
        using var stream = File.OpenRead(path);
        var hash = OffsetBasis;
        var buffer = new byte[81920];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            hash = Compute(buffer.AsSpan(0, read), hash);
        }

        return hash;
    }

    private static ulong Compute(ReadOnlySpan<byte> bytes, ulong seed)
    {
        var hash = seed;
        foreach (var b in bytes)
        {
            hash ^= b;
            hash *= Prime;
        }

        return hash;
    }
}
