using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;

namespace OpenEngine.UI;

/// <summary>Measures the width of a text span in pixels; used to place the caret on click.</summary>
public delegate float TextWidthMeasure(ReadOnlySpan<char> text);

/// <summary>A snapshot of the edit keys a text field consumes this frame.</summary>
/// <param name="Backspace">Delete the character before the caret.</param>
/// <param name="Delete">Delete the character at the caret.</param>
/// <param name="Left">Move the caret one character left.</param>
/// <param name="Right">Move the caret one character right.</param>
/// <param name="Home">Move the caret to the start.</param>
/// <param name="End">Move the caret to the end.</param>
/// <param name="Enter">The field reports the edit as submitted.</param>
public readonly record struct TextFieldKeys(
    bool Backspace,
    bool Delete,
    bool Left,
    bool Right,
    bool Home,
    bool End,
    bool Enter);

/// <summary>What a text field did this frame.</summary>
/// <param name="Changed">The text or the caret changed.</param>
/// <param name="Submitted">Enter was pressed while the field was focused.</param>
public readonly record struct TextFieldResult(bool Changed, bool Submitted);

/// <summary>
/// Immediate-mode UI over the sprite renderer: widgets are called every frame between
/// <see cref="Begin"/> and <see cref="End"/>, write quads into a preallocated buffer, and take
/// their state (hover, drag, click) from the mouse snapshot of this frame.
/// </summary>
/// <remarks>
/// The context draws solid fills through one texture the game provides (the device's white
/// 1×1 texture), in screen pixels, Y down. Quads are written in call order and sorted by an
/// increasing depth, so later widgets are in front. <see cref="IsMouseOverUi"/> tells the game
/// to keep world clicks for itself. There is no clipping: widgets that overflow the screen
/// simply draw past it. Widget ids are stored by reference and never copied: pass constants,
/// not interpolated strings, in hot loops.
/// </remarks>
public sealed class UiContext
{
    private const int KnobSize = 14;
    private const int TextPad = 6;
    private const int MaxTextLength = 128;

    private readonly SpriteInstance[] _buffer;
    private readonly TextureHandle _texture;
    private MouseState _mouse;
    private int _count;
    private string? _activeId;
    private string? _focusId;
    private bool _overUi;
    private bool _begun;

    /// <summary>Creates the context; quads are capped to <paramref name="maxQuads"/> per frame.</summary>
    /// <param name="solidTexture">Fully opaque white texture used by every fill.</param>
    /// <param name="maxQuads">Buffer size; a frame that draws more fails loudly in <see cref="End"/>.</param>
    public UiContext(TextureHandle solidTexture, int maxQuads = 1024)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxQuads);
        _texture = solidTexture;
        _buffer = new SpriteInstance[maxQuads];
    }

    /// <summary>True when the cursor is over any widget drawn this frame; the game should not feed these clicks to the world.</summary>
    public bool IsMouseOverUi => _overUi;

    /// <summary>The focused widget id, if any; text fields keep focus until a click elsewhere.</summary>
    public string? FocusedId => _focusId;

    /// <summary>Drops the focus, if the caller owns it (for example after Enter submits the edit).</summary>
    public void ReleaseFocus() => _focusId = null;

    /// <summary>Starts a frame: takes the mouse snapshot and the screen size in pixels.</summary>
    public void Begin(MouseState mouse, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        _mouse = mouse;
        _count = 0;
        _overUi = false;
        _begun = true;
    }

    /// <summary>Writes the quads collected this frame into the destination and returns the count.</summary>
    public int End(Span<SpriteInstance> destination)
    {
        if (!_begun)
        {
            throw new InvalidOperationException("End was called without Begin.");
        }

        if (_count > destination.Length)
        {
            throw new ArgumentException($"UI frame needs {_count} sprite slots, destination holds {destination.Length}.", nameof(destination));
        }

        new Span<SpriteInstance>(_buffer, 0, _count).CopyTo(destination);
        _begun = false;
        return _count;
    }

    /// <summary>A filled rectangle with no interaction; other widgets stack on top of it.</summary>
    public void Rect(UiRect rect, Vector4 color)
    {
        if (rect.Contains(_mouse.Position))
        {
            _overUi = true;
        }

        Draw(rect, color);
    }

    /// <summary>A bar that fills left to right; the ratio is clamped to <c>0..1</c>.</summary>
    public void ProgressBar(UiRect rect, float ratio, Vector4 color)
    {
        if (!float.IsFinite(ratio))
        {
            throw new ArgumentException("Progress ratio must be finite.", nameof(ratio));
        }

        if (rect.Contains(_mouse.Position))
        {
            _overUi = true;
        }

        Draw(rect, Scale(color, 0.3f));
        var fill = (int)(rect.Width * System.Math.Clamp(ratio, 0f, 1f));
        if (fill > 0)
        {
            Draw(new UiRect(rect.X, rect.Y, fill, rect.Height), color);
        }
    }

    /// <summary>A button. Returns true on the frame the press that started inside ended inside.</summary>
    public bool Button(string id, UiRect rect, Vector4 color)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        var hot = rect.Contains(_mouse.Position);
        if (hot)
        {
            _overUi = true;
        }

        if (_mouse.WasPressed(MouseButton.Left) && hot)
        {
            _activeId = id;
        }

        var clicked = false;
        if (_activeId == id && _mouse.WasReleased(MouseButton.Left))
        {
            clicked = hot;
            _activeId = null;
        }

        var tint = color;
        if (hot && _activeId == id && _mouse.IsDown(MouseButton.Left))
        {
            tint = Scale(color, 0.7f);
        }
        else if (hot)
        {
            tint = Lift(color);
        }

        Draw(rect, Scale(tint, 0.5f));
        Draw(rect.Inset(1), tint);
        return clicked;
    }

    /// <summary>A checkbox. Toggles the value on a click; returns true when it toggled this frame.</summary>
    public bool Checkbox(string id, UiRect rect, ref bool value, Vector4 color, Vector4 accent)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        var hot = rect.Contains(_mouse.Position);
        if (hot)
        {
            _overUi = true;
        }

        if (_mouse.WasPressed(MouseButton.Left) && hot)
        {
            _activeId = id;
        }

        var toggled = false;
        if (_activeId == id && _mouse.WasReleased(MouseButton.Left))
        {
            toggled = hot;
            _activeId = null;
            if (toggled)
            {
                value = !value;
            }
        }

        Draw(rect, Scale(color, 0.5f));
        Draw(rect.Inset(1), value ? accent : Scale(color, 0.4f));
        return toggled;
    }

    /// <summary>A horizontal slider. Drags the value while held; returns true when the value changed this frame.</summary>
    public bool Slider(string id, UiRect rect, ref float value, float min, float max, Vector4 color)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(min, max);
        if (rect.Contains(_mouse.Position))
        {
            _overUi = true;
        }

        if (_mouse.WasPressed(MouseButton.Left) && rect.Contains(_mouse.Position))
        {
            _activeId = id;
        }

        var changed = false;
        if (_activeId == id && _mouse.IsDown(MouseButton.Left))
        {
            var travel = rect.Width - KnobSize;
            if (travel > 0)
            {
                var t = System.Math.Clamp((_mouse.Position.X - rect.X - KnobSize / 2f) / travel, 0f, 1f);
                var updated = min + (max - min) * t;
                if (updated != value)
                {
                    value = updated;
                    changed = true;
                }
            }
        }
        else if (_activeId == id && _mouse.WasReleased(MouseButton.Left))
        {
            _activeId = null;
        }

        Draw(rect, Scale(color, 0.3f));
        var ratio = (System.Math.Clamp(value, min, max) - min) / (max - min);
        var knobX = rect.X + (int)((rect.Width - KnobSize) * ratio);
        var knobY = rect.Y + (rect.Height - KnobSize) / 2;
        Draw(new UiRect(knobX, knobY, KnobSize, KnobSize), _activeId == id ? Lift(color) : color);
        return changed;
    }

    /// <summary>
    /// A single-line text field. Click to focus and place the caret, type through
    /// <paramref name="typed"/>, edit through <paramref name="keys"/>; Enter reports a submit.
    /// </summary>
    /// <remarks>
    /// The context stays free of input backends: the caller collects characters and key edges from
    /// its own input source and passes them in. Editing a string allocates by design — strings are
    /// immutable — but an idle focused frame allocates nothing. Without
    /// <paramref name="measure"/> a click focuses but cannot aim the caret; it goes to the end.
    /// </remarks>
    public TextFieldResult TextField(
        string id,
        UiRect rect,
        ref string text,
        ref int caret,
        ReadOnlySpan<char> typed,
        TextFieldKeys keys,
        TextWidthMeasure? measure,
        Vector4 color)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        var hot = rect.Contains(_mouse.Position);
        if (hot)
        {
            _overUi = true;
        }

        if (_mouse.WasPressed(MouseButton.Left))
        {
            if (hot)
            {
                _activeId = id;
                _focusId = id;
                caret = measure is null ? text.Length : CaretAt(text, _mouse.Position.X - rect.X - TextPad, measure);
            }
            else if (_focusId == id)
            {
                _focusId = null;
            }
        }

        caret = System.Math.Clamp(caret, 0, text.Length);
        var changed = false;
        var focused = _focusId == id;
        if (focused)
        {
            if (keys.Left && caret > 0)
            {
                caret--;
                changed = true;
            }

            if (keys.Right && caret < text.Length)
            {
                caret++;
                changed = true;
            }

            if (keys.Home && caret != 0)
            {
                caret = 0;
                changed = true;
            }

            if (keys.End && caret != text.Length)
            {
                caret = text.Length;
                changed = true;
            }

            if (typed.Length > 0 && text.Length + typed.Length <= MaxTextLength)
            {
                var keep = text.AsSpan(0, caret);
                var rest = text.AsSpan(caret);
                var builder = new System.Text.StringBuilder(text.Length + typed.Length);
                builder.Append(keep);
                foreach (var character in typed)
                {
                    if (character >= ' ')
                    {
                        builder.Append(character);
                    }
                }

                builder.Append(rest);
                text = builder.ToString();
                caret = text.Length - rest.Length;
                changed = true;
            }

            if (keys.Backspace && caret > 0)
            {
                text = string.Concat(text.AsSpan(0, caret - 1), text.AsSpan(caret));
                caret--;
                changed = true;
            }

            if (keys.Delete && caret < text.Length)
            {
                text = string.Concat(text.AsSpan(0, caret), text.AsSpan(caret + 1));
                changed = true;
            }
        }

        Draw(rect, Scale(color, 0.5f));
        Draw(rect.Inset(1), focused ? Scale(color, 0.35f) : Scale(color, 0.22f));
        if (focused)
        {
            var width = measure is not null ? measure(text.AsSpan(0, caret)) : caret * 8f;
            var caretX = rect.X + TextPad + (int)width;
            var caretRect = new UiRect(caretX, rect.Y + 3, 2, rect.Height - 6);
            Draw(caretRect, Lift(color));
        }

        return new TextFieldResult(changed, focused && keys.Enter);
    }

    private static int CaretAt(string text, float offset, TextWidthMeasure measure)
    {
        for (var i = 0; i <= text.Length; i++)
        {
            if (measure(text.AsSpan(0, i)) >= offset)
            {
                return i;
            }
        }

        return text.Length;
    }

    private void Draw(UiRect rect, Vector4 color)
    {
        if (_count == _buffer.Length)
        {
            throw new InvalidOperationException($"UI frame exceeded the buffer of {_buffer.Length} quads.");
        }

        _buffer[_count++] = new SpriteInstance(
            new Vector2(rect.X, rect.Y),
            new Vector2(rect.Width, rect.Height),
            new Vector4(0f, 0f, 1f, 1f),
            _texture,
            depth: _count,
            color: color);
    }

    private static Vector4 Lift(Vector4 color) => Clamp(color + new Vector4(0.15f));

    private static Vector4 Scale(Vector4 color, float factor) => Clamp(color * factor);

    private static Vector4 Clamp(Vector4 color) => Vector4.Clamp(color, Vector4.Zero, Vector4.One);
}
