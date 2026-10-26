using System.Text.Json;

namespace OpenEngine.Core.Assets;

/// <summary>Window settings of a game, from <c>game.json</c>.</summary>
/// <param name="Title">Window title.</param>
/// <param name="Width">Window width in pixels.</param>
/// <param name="Height">Window height in pixels.</param>
/// <param name="Modules">Module ids the game mounts; v1 keeps them as metadata.</param>
public sealed record GameManifest(string Title, int Width, int Height, IReadOnlyList<string> Modules);

/// <summary>Reads and validates <c>game.json</c> — the game manifest per project-structure §4.</summary>
public static class GameManifestFile
{
    /// <summary>Reads the manifest; a missing field or a negative size is a clear error, not a default.</summary>
    public static GameManifest ReadFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Game manifest '{path}' does not exist.", path);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"Game manifest '{path}' is not valid JSON: {error.Message}", error);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("window", out var window))
            {
                throw new InvalidDataException($"Game manifest '{path}' needs a 'window' object.");
            }

            var title = window.TryGetProperty("title", out var titleElement) ? titleElement.GetString() : null;
            if (string.IsNullOrEmpty(title))
            {
                throw new InvalidDataException($"Game manifest '{path}' needs a non-empty 'window.title'.");
            }

            var width = PositiveInt(path, window, "width");
            var height = PositiveInt(path, window, "height");

            var modules = new List<string>();
            if (root.TryGetProperty("modules", out var modulesElement) && modulesElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var module in modulesElement.EnumerateArray())
                {
                    var id = module.GetString();
                    if (string.IsNullOrEmpty(id))
                    {
                        throw new InvalidDataException($"Game manifest '{path}' has an empty module id.");
                    }

                    modules.Add(id);
                }
            }

            return new GameManifest(title, width, height, modules);
        }
    }

    private static int PositiveInt(string path, JsonElement window, string name)
    {
        if (!window.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Number)
        {
            throw new InvalidDataException($"Game manifest '{path}' needs a numeric 'window.{name}'.");
        }

        var value = element.GetInt32();
        if (value <= 0)
        {
            throw new InvalidDataException($"Game manifest '{path}' has a non-positive 'window.{name}': {value}.");
        }

        return value;
    }
}
