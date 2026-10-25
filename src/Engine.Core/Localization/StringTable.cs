using System.Runtime.CompilerServices;

namespace OpenEngine.Core.Localization;

/// <summary>
/// Localised strings by integer key: one table holds every locale, the active one is switched at
/// runtime, and a missing translation falls back to the default locale before falling back to the
/// key itself — the game never crashes on a gap in a translation.
/// </summary>
/// <remarks>
/// Plain data by the precedent of the input actions: there is a single implementation and no
/// backend to swap, so this is not a contract. Reads are allocation-free — <see cref="Get(int)"/>
/// returns the stored string; only <see cref="Get(int, object)"/> and friends format a new string
/// and are meant for a HUD redraw, not a hot loop.
/// </remarks>
public sealed class StringTable
{
    private readonly Dictionary<long, string> _strings = [];
    private readonly Dictionary<int, string> _keyTexts = [];

    /// <summary>Creates a table whose fallback locale is <paramref name="defaultLocale"/>.</summary>
    public StringTable(int defaultLocale)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(defaultLocale);
        DefaultLocale = defaultLocale;
        Locale = defaultLocale;
    }

    /// <summary>The locale used as fallback when the active one has no translation for a key.</summary>
    public int DefaultLocale { get; set; }

    /// <summary>The locale the lookups read from; changing it is instant and reversible.</summary>
    public int Locale { get; set; }

    /// <summary>Stores one translation. Adding over an existing entry replaces it.</summary>
    public void Add(int locale, int key, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _strings[Cell(locale, key)] = value;
    }

    /// <summary>Reads the active locale, then the default one, then reports the key itself.</summary>
    public string Get(int key)
    {
        if (_strings.TryGetValue(Cell(Locale, key), out var value)
            || _strings.TryGetValue(Cell(DefaultLocale, key), out value))
        {
            return value;
        }

        // Cache the key's text so repeated misses do not allocate per frame.
        if (!_keyTexts.TryGetValue(key, out value))
        {
            value = key.ToString();
            _keyTexts[key] = value;
        }

        return value;
    }

    /// <summary>True when the active locale (or the default one) has a translation for the key.</summary>
    public bool Has(int key) => _strings.ContainsKey(Cell(Locale, key)) || _strings.ContainsKey(Cell(DefaultLocale, key));

    /// <summary>Reads the string and formats it with one argument; allocates a new string per call.</summary>
    public string Get(int key, object? arg0) => string.Format(Get(key), arg0);

    /// <summary>Reads the string and formats it with two arguments; allocates a new string per call.</summary>
    public string Get(int key, object? arg0, object? arg1) => string.Format(Get(key), arg0, arg1);

    /// <summary>Reads the string and formats it with three arguments; allocates a new string per call.</summary>
    public string Get(int key, object? arg0, object? arg1, object? arg2) => string.Format(Get(key), arg0, arg1, arg2);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Cell(int locale, int key) => ((long)locale << 32) | (uint)key;
}
