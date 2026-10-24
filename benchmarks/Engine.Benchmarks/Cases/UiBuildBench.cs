using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.UI;

namespace OpenEngine.Benchmarks.Cases;

/// <summary>
/// Measures one immediate-mode UI frame over 128 widgets — a base panel, 48 buttons,
/// 48 progress bars and 32 sliders — plus the copy into the sprite array: the CPU part a
/// UI-heavy frame owns before the sprite pipeline takes over.
/// </summary>
internal sealed class UiBuildBench : BenchCase
{
    private const int Widgets = 128;

    private UiContext _ui = null!;
    private SpriteInstance[] _sprites = null!;
    private string[] _buttonIds = null!;
    private string[] _sliderIds = null!;

    /// <inheritdoc />
    public override string Name => $"ui.build.{Widgets}";

    /// <inheritdoc />
    public override void Setup()
    {
        _ui = new UiContext(new TextureHandle(0), maxQuads: 512);
        _sprites = new SpriteInstance[512];

        // Widget ids are stored by reference, so real games pass constants; building them
        // here would measure string interpolation, not the UI.
        _buttonIds = new string[48];
        _sliderIds = new string[32];
        for (var i = 0; i < 48; i++)
        {
            _buttonIds[i] = $"button{i}";
        }

        for (var i = 0; i < 32; i++)
        {
            _sliderIds[i] = $"slider{i}";
        }
    }

    /// <inheritdoc />
    public override void Iterate()
    {
        var mouse = new MouseState(new Vector2(64, 64), Vector2.Zero, 0f, 0, 0, 0);
        _ui.Begin(mouse, 1280, 720);

        _ui.Rect(new UiRect(0, 0, 1280, 720), Vector4.One);
        var color = new Vector4(0.9f, 0.55f, 0.2f, 1f);
        for (var i = 0; i < 48; i++)
        {
            _ui.Button(_buttonIds[i], new UiRect((i % 8) * 160, 8 + (i / 8) * 40, 150, 32), color);
        }

        for (var i = 0; i < 48; i++)
        {
            _ui.ProgressBar(new UiRect((i % 8) * 160, 200 + (i / 8) * 24, 150, 16), (i % 10) / 10f, new Vector4(0.3f, 0.75f, 0.35f, 1f));
        }

        for (var i = 0; i < 32; i++)
        {
            var value = (i % 10) / 10f;
            _ui.Slider(_sliderIds[i], new UiRect((i % 8) * 160, 380 + (i / 8) * 32, 150, 20), ref value, 0f, 1f, Vector4.One);
        }

        _ui.End(_sprites);
    }
}
