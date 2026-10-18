namespace OpenEngine.Contracts;

/// <summary>
/// Version of the public contracts surface. Modules declare the major version they were built
/// against; the loader refuses a mismatch instead of failing later at a cast.
/// </summary>
public static class EngineAbi
{
    /// <summary>Current contracts ABI major version.</summary>
    public const int Version = 1;
}
