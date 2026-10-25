using System.Text.Json;

namespace OpenEngine.Core.Assets;

/// <summary>
/// One asset's identity: a GUID generated once when the `.meta` file is created and the importer
/// that turns the source into runtime data.
/// </summary>
/// <remarks>
/// The `.meta` file sits next to its source (the layout from the design's asset section): it is
/// how an asset keeps its GUID across moves of the whole pair and across machines. The JSON
/// shape follows the module manifest precedent — System.Text.Json, inbox, no packages. Import
/// settings (compression, filtering) will extend this record later without moving existing
/// fields, the same way the scene format grows.
/// </remarks>
public sealed record AssetMeta(Guid Id, string Importer)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Reads a `.meta` file; a file without a GUID is an error, not a new identity.</summary>
    public static AssetMeta ReadFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        try
        {
            var meta = JsonSerializer.Deserialize<AssetMeta>(File.ReadAllText(path), Options);
            if (meta is null || meta.Id == Guid.Empty || string.IsNullOrEmpty(meta.Importer))
            {
                throw new InvalidDataException($"Meta '{path}' is missing a guid or an importer.");
            }

            return meta;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"Meta '{path}' is not valid JSON: {error.Message}", error);
        }
    }

    /// <summary>Writes the `.meta` file next to the source it describes.</summary>
    public void WriteFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
    }
}
