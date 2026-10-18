using System.Text.Json;
using OpenEngine.Contracts.Modules;

namespace OpenEngine.Modules.Loading;

/// <summary>Reads <c>module.json</c> into <see cref="ModuleManifest"/>.</summary>
public static class ModuleManifestReader
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Parses a manifest from a JSON string.</summary>
    public static ModuleManifest Parse(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        try
        {
            return JsonSerializer.Deserialize<ModuleManifest>(json, Options)
                ?? throw new ModuleLoadException("Manifest is empty.");
        }
        catch (JsonException exception)
        {
            throw new ModuleLoadException($"Manifest is not valid JSON: {exception.Message}", exception);
        }
    }

    /// <summary>Reads and parses a manifest file.</summary>
    public static ModuleManifest ReadFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Parse(File.ReadAllText(path));
    }
}
