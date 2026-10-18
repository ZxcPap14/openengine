using System.Text.Json;

namespace OpenEngine.Benchmarks;

/// <summary>Serializer settings shared by the runner, so no per-call options object is allocated.</summary>
internal static class BenchJson
{
    /// <summary>Options for reading <c>budgets.json</c> and <c>baseline.json</c>.</summary>
    public static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Options for writing the baseline and the JSON report.</summary>
    public static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
}
