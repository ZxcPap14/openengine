using OpenEngine.Core.Localization;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>
/// Measures the localization reads of one HUD frame: 64 plain lookups across two switched
/// locales and four formatted strings (score, time and a two-line screen) — the reads a text
///-heavy frame owns before the font atlas takes over.
/// </summary>
internal sealed class LocalizationGetBench : BenchCase
{
    private const int Lookups = 64;

    private StringTable _table = null!;
    private string _sink = string.Empty;

    /// <inheritdoc />
    public override string Name => $"localization.get.{Lookups}";

    /// <inheritdoc />
    public override void Setup()
    {
        _table = new StringTable(0);
        for (var key = 0; key < 16; key++)
        {
            _table.Add(0, key, $"entry-{key}: {{0}}");
            _table.Add(1, key, $"запись-{key}: {{0}}");
        }
    }

    /// <inheritdoc />
    public override void Iterate()
    {
        var text = _table.Locale;
        for (var i = 0; i < Lookups; i++)
        {
            _sink = _table.Get(i % 16);
        }

        // The four formatted strings of a HUD frame; they allocate by design — formatting
        // produces a new string, the lookup itself stays allocation-free.
        _sink = _table.Get(0, 12);
        _sink = _table.Get(1, 42.7);
        _sink = _table.Get(2, "abc");
        _sink = _table.Get(3, 1, 2, 3);

        // Locale switching is instant: a game toggles language at runtime.
        _table.Locale = text == 0 ? 1 : 0;
    }
}
