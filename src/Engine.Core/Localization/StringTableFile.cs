using System.Text;

namespace OpenEngine.Core.Localization;

/// <summary>
/// Reads a string table from a plain text file: `[locale N]` switches the locale, `key=text`
/// adds a pair, `#` comments and empty lines are ignored.
/// </summary>
/// <remarks>
/// The format is deliberately the simplest thing a translator can edit in notepad. Binary scenes
/// stay canonical; this is source data the way the design describes assets: source files in,
/// <see cref="StringTable.Add"/> calls out. The table's fallback rules are unchanged — a hole in
/// one locale falls back to the default locale, and a missing key still returns its own text.
/// </remarks>
public static class StringTableFile
{
    /// <summary>Loads every locale of the file into the table.</summary>
    /// <param name="stream">UTF-8 text stream; left open.</param>
    /// <param name="table">The table to fill through <see cref="StringTable.Add(int, int, string)"/>.</param>
    public static void Load(Stream stream, StringTable table)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(table);

        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        var locale = -1;
        while (reader.ReadLine() is { } line)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed[0] == '#')
            {
                continue;
            }

            if (trimmed[0] == '[' && trimmed.EndsWith(']'))
            {
                var inner = trimmed[1..^1].Trim();
                if (!inner.StartsWith("locale", StringComparison.OrdinalIgnoreCase)
                    || !int.TryParse(inner["locale".Length..].Trim(), out locale)
                    || locale < 0)
                {
                    throw new InvalidDataException($"Bad locale header: '{trimmed}'.");
                }

                continue;
            }

            if (locale < 0)
            {
                throw new InvalidDataException($"Line '{trimmed}' appears before any [locale N] header.");
            }

            var separator = trimmed.IndexOf('=');
            if (separator <= 0)
            {
                throw new InvalidDataException($"Line '{trimmed}' is not key=text.");
            }

            var key = trimmed[..separator].Trim();
            var value = trimmed[(separator + 1)..].Trim();
            if (!int.TryParse(key, out var keyId) || keyId < 0)
            {
                throw new InvalidDataException($"Key '{key}' is not a non-negative integer.");
            }

            table.Add(locale, keyId, value);
        }
    }

    /// <summary>Loads a string table from a file.</summary>
    public static StringTable Load(string path, int defaultLocale)
    {
        using var stream = File.OpenRead(path);
        var table = new StringTable(defaultLocale);
        Load(stream, table);
        return table;
    }
}
