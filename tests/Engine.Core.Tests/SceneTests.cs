using System.Text;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Scenes;
using Xunit;

namespace OpenEngine.Core.Tests;

[Collection(EcsTestSuite.Name)]
public sealed class SceneTests
{
    public SceneTests() => EcsTestComponents.Ensure();

    [Fact]
    public void RoundTripPreservesEntitiesAndComponents()
    {
        var source = new World();
        var first = source.Create();
        source.Add(first, new Position { X = 1.5f, Y = -2.25f });
        source.Add(first, new Velocity { X = 3f, Y = 4f });
        var second = source.Create();
        source.Add(second, new Health { Value = 7 });

        using var stream = new MemoryStream();
        SceneWriter.Write(source, stream);
        stream.Position = 0;

        var target = new World();
        var report = SceneReader.Read(stream, target);

        Assert.Equal(2, report.EntityCount);
        Assert.Equal(3, report.ComponentCount);
        Assert.Empty(report.SkippedComponentIds);
        Assert.Equal(2, target.Count);

        var positions = new List<(float X, float Y)>();
        foreach (var chunk in target.Query<Position, Velocity>().Chunks())
        {
            var position = chunk.Get<Position>();
            for (var i = 0; i < chunk.Count; i++)
            {
                positions.Add((position[i].X, position[i].Y));
            }
        }

        Assert.Equal([(1.5f, -2.25f)], positions);
    }

    [Fact]
    public void EmptyWorldRoundTripsToEmptyWorld()
    {
        var source = new World();

        using var stream = new MemoryStream();
        SceneWriter.Write(source, stream);
        stream.Position = 0;

        var target = new World();
        var report = SceneReader.Read(stream, target);

        Assert.Equal(0, report.EntityCount);
        Assert.Equal(0, target.Count);
    }

    [Fact]
    public void LoadAppendsToExistingWorld()
    {
        var source = new World();
        source.Add(source.Create(), new Health { Value = 1 });

        using var stream = new MemoryStream();
        SceneWriter.Write(source, stream);
        stream.Position = 0;

        var target = new World();
        target.Add(target.Create(), new Health { Value = 99 });

        SceneReader.Read(stream, target);

        Assert.Equal(2, target.Count);
    }

    [Fact]
    public void UnknownComponentIsSkippedAndReported()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(SceneFormat.Magic);
            writer.Write(SceneFormat.CurrentVersion);
            writer.Write(1);
            writer.Write(60);
            writer.Write(4);
            writer.Write(0UL);
            writer.Write("Ghost");
            writer.Write(1);
            writer.Write(1);
            writer.Write(60);
            writer.Write(4);
            writer.Write(new byte[] { 1, 2, 3, 4 });
        }

        stream.Position = 0;
        var world = new World();
        var report = SceneReader.Read(stream, world);

        Assert.Equal([60], report.SkippedComponentIds);
        Assert.Equal(0, report.ComponentCount);
        Assert.Equal(1, world.Count);
    }

    [Fact]
    public void WrongSignatureIsRejected()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("NOPE1234"));

        Assert.Throws<SceneFormatException>(() => SceneReader.Read(stream, new World()));
    }

    [Fact]
    public void UnknownVersionIsRejected()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(SceneFormat.Magic);
            writer.Write(SceneFormat.CurrentVersion + 1);
        }

        stream.Position = 0;

        var error = Assert.Throws<SceneFormatException>(() => SceneReader.Read(stream, new World()));
        Assert.Contains("version", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TruncatedComponentDataIsRejected()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(SceneFormat.Magic);
            writer.Write(SceneFormat.CurrentVersion);
            writer.Write(1);
            writer.Write(2);
            writer.Write(4);
            writer.Write(0UL);
            writer.Write("Health");
            writer.Write(1);
            writer.Write(1);
            writer.Write(2);
            writer.Write(4);
            writer.Write(new byte[] { 1, 2 });
        }

        stream.Position = 0;

        Assert.Throws<SceneFormatException>(() => SceneReader.Read(stream, new World()));
    }

    [Fact]
    public void LayoutMismatchIsRejected()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(SceneFormat.Magic);
            writer.Write(SceneFormat.CurrentVersion);
            writer.Write(1);
            writer.Write(2);
            writer.Write(8);
            writer.Write(0UL);
            writer.Write("Health");
            writer.Write(0);
        }

        stream.Position = 0;

        var error = Assert.Throws<SceneFormatException>(() => SceneReader.Read(stream, new World()));
        Assert.Contains("layout", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void JsonExportNamesComponentsAndValues()
    {
        var world = new World();
        var entity = world.Create();
        world.Add(entity, new Position { X = 2.5f, Y = -1f });
        world.Add(entity, new Health { Value = 42 });

        var json = SceneJsonExporter.Export(world);

        Assert.Contains("Position", json);
        Assert.Contains("Health", json);
        Assert.Contains("2.5", json);
        Assert.Contains("42", json);
        Assert.StartsWith("{\n  \"version\": 1", json);
    }

    [Fact]
    public void JsonExportOfEmptyWorldIsValidShape()
    {
        var json = SceneJsonExporter.Export(new World());

        Assert.Contains("\"entities\": []", json);
    }
}
