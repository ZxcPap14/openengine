using System.Numerics;
using OpenEngine.Editor;
using OpenEngine.Editor.Document;
using OpenEngine.UI;
using Xunit;

namespace OpenEngine.Editor.Tests;

public sealed class ComponentFieldsTests
{
    [Fact]
    public void Describes_float_and_int_fields_with_offsets_and_values()
    {
        // DemoSpin: Speed (float) at 0, Phase (int) at 4.
        var bytes = new byte[8];
        BitConverter.TryWriteBytes(bytes.AsSpan(0), 2.5f);
        BitConverter.TryWriteBytes(bytes.AsSpan(4), 7);

        var fields = ComponentFields.Describe(62, bytes);

        Assert.Equal(2, fields.Count);
        Assert.Equal(("Speed", 0, FieldKind.Scalar, 2.5), (fields[0].Name, fields[0].Offset, fields[0].Kind, fields[0].Value));
        Assert.Equal(("Phase", 4, FieldKind.Number, 7), (fields[1].Name, fields[1].Offset, fields[1].Kind, fields[1].Value));
    }

    [Fact]
    public void Apply_changes_one_field_and_keeps_the_rest()
    {
        var bytes = new byte[8];
        BitConverter.TryWriteBytes(bytes.AsSpan(0), 1f);
        BitConverter.TryWriteBytes(bytes.AsSpan(4), 2);

        var edited = ComponentFields.Apply(62, bytes, 1, 9);

        Assert.Equal(9, BitConverter.ToInt32(edited, 4));
        Assert.Equal(1f, BitConverter.Int32BitsToSingle(BitConverter.ToInt32(edited, 0)));
        // The source bytes are untouched: the command captures them for undo.
        Assert.Equal(2, BitConverter.ToInt32(bytes, 4));
    }

    [Fact]
    public void Apply_rejects_bad_indices()
    {
        DemoComponents.Ensure();
        var bytes = new byte[8];

        Assert.Throws<ArgumentOutOfRangeException>(() => ComponentFields.Apply(62, bytes, 5, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ComponentFields.Apply(62, bytes, -1, 1));
    }

    [Fact]
    public void Inspector_edit_through_command_undo_restores_bytes()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var id = document.CreateEntity("Player");
        document.Add(id, new DemoPosition { X = 1f, Y = 2f });
        var history = new DocumentHistory(document);

        document.TryGetComponentBytes(id, 61, out var before);
        var edited = ComponentFields.Apply(61, before!, 0, 5f);
        history.Execute(new SetComponentBytesCommand(id, 61, edited));

        document.TryGetComponentBytes(id, 61, out var after);
        Assert.Equal(5f, BitConverter.Int32BitsToSingle(BitConverter.ToInt32(after!, 0)));

        history.Undo();
        document.TryGetComponentBytes(id, 61, out var restored);
        Assert.Equal(before, restored);
    }

    [Fact]
    public void Viewport_mapping_round_trips_and_centers()
    {
        var rect = new UiRect(100, 50, 400, 300);
        var worldCenter = new Vector2(10f, 20f);

        // The widget center is (300, 200): the pointer there lands exactly on the world center.
        Assert.Equal(worldCenter, ViewportMath.ScreenToWorld(new Vector2(300, 200), rect, worldCenter, 2f));

        var world = ViewportMath.ScreenToWorld(new Vector2(400, 275), rect, worldCenter, 2f);
        // Pointer is 100 px right and 75 px down of the widget center → +50, +37.5 world units.
        Assert.Equal(new Vector2(60f, 57.5f), world);

        var screen = ViewportMath.WorldToScreen(world, rect, worldCenter, 2f);
        Assert.Equal(new Vector2(400, 275), screen);

        Assert.Throws<ArgumentOutOfRangeException>(() => ViewportMath.ScreenToWorld(default, rect, worldCenter, 0f));
    }
}
