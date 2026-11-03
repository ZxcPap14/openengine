using System.Text;
using OpenEngine.Core.Assets;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Scenes;
using Xunit;

namespace OpenEngine.Core.Tests;

[Collection(EcsTestSuite.Name)]
public sealed class SceneTests
{
    public SceneTests() => EcsTestComponents.Ensure();

    [Fact]
    public void ComponentsWithTailBytesRoundTrip()
    {
        // The writer emits the packed size; the reader used to compare it against the marshal
        // size, which differs whenever a struct ends in byte-sized fields. The guard used to
        // reject every scene holding such a component.
        var source = new World();
        var entity = source.Create();
        source.Add(entity, new Tagged { Value = 42, Flag = 7 });

        using var stream = new MemoryStream();
        SceneWriter.Write(source, stream);
        stream.Position = 0;

        var target = new World();
        SceneReader.Read(stream, target);

        var found = false;
        foreach (var chunk in target.Query<Tagged>().Chunks())
        {
            var items = chunk.Get<Tagged>();
            for (var i = 0; i < chunk.Count; i++)
            {
                Assert.Equal(42, items[i].Value);
                Assert.Equal(7, items[i].Flag);
                found = true;
            }
        }

        Assert.True(found);
    }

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
        var result = SceneReader.Read(stream, target);

        Assert.Equal(2, result.Report.EntityCount);
        Assert.Equal(3, result.Report.ComponentCount);
        Assert.Empty(result.Report.SkippedComponentIds);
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
        using var stream = new MemoryStream();
        SceneWriter.Write(new World(), stream);
        stream.Position = 0;

        var target = new World();
        var result = SceneReader.Read(stream, target);

        Assert.Equal(0, result.Report.EntityCount);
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
    public void EveryEntityGetsAStableSceneId()
    {
        var world = new World();
        world.Add(world.Create(), new Health { Value = 1 });
        world.Add(world.Create(), new Health { Value = 2 });

        using var stream = new MemoryStream();
        SceneWriter.Write(world, stream);
        stream.Position = 0;

        var result = SceneReader.Read(stream, new World());

        Assert.Equal(2, result.Report.SceneIds.Count);
        Assert.Equal([1, 2], result.Report.SceneIds.Values.Order());
        Assert.Equal([1, 2], result.Entities.Keys.Order());
    }

    [Fact]
    public void UnknownComponentIsSkippedAndReported()
    {
        using var stream = WriteV1(unknownId: 60);

        var world = new World();
        var result = SceneReader.Read(stream, world);

        Assert.Equal([60], result.Report.SkippedComponentIds);
        Assert.Equal(0, result.Report.ComponentCount);
        Assert.Equal(1, world.Count);
        Assert.Single(result.Report.Unknown);
        Assert.Equal([1, 2, 3, 4], result.Report.Unknown[0].Data);
    }

    [Fact]
    public void VersionOneSceneIsMigratedWithSequentialIds()
    {
        using var stream = WriteV1(unknownId: null);

        var result = SceneReader.Read(stream, new World());

        Assert.Equal(2, result.Report.EntityCount);
        Assert.Equal([1, 2], result.Entities.Keys.Order());
        Assert.NotEqual(result.Entities[1], result.Entities[2]);

        // The migration chain (v1 -> v2 -> v3) fills the new fields with defaults.
        Assert.All(result.Report.Names.Values, name => Assert.Equal(string.Empty, name));
        Assert.All(result.Report.ParentSceneIds.Values, parent => Assert.Equal(0, parent));
    }

    [Fact]
    public void VersionTwoSceneIsMigratedToUnnamedRoots()
    {
        using var stream = WriteV2(7, 9);

        var result = SceneReader.Read(stream, new World());

        Assert.Equal(2, result.Report.EntityCount);
        Assert.Equal([7, 9], result.Entities.Keys.Order());
        Assert.All(result.Report.Names.Values, name => Assert.Equal(string.Empty, name));
        Assert.All(result.Report.ParentSceneIds.Values, parent => Assert.Equal(0, parent));
    }

    [Fact]
    public void AssetReferencesAreCollectedIntoTheDependencyTable()
    {
        var sprite = Guid.Parse("6f0c3c1e-1c1c-4c26-9a1d-1a2b3c4d5e6f");
        var sound = Guid.Parse("0b1f2a3c-4d5e-4f60-8712-3456789abcde");
        var source = new World();
        var first = source.Create();
        source.Add(first, new SpriteAsset { Sprite = new AssetRef(sprite), Sound = new AssetRef(sound) });
        var second = source.Create();
        source.Add(second, new SpriteAsset { Sprite = new AssetRef(sprite) });

        using var stream = new MemoryStream();
        SceneWriter.Write(source, stream);
        stream.Position = 0;

        var result = SceneReader.Read(stream, new World());

        // Sorted and deduplicated: the same asset used twice is one dependency.
        Assert.Equal(2, result.Report.Assets.Count);
        Assert.Contains(sprite, result.Report.Assets);
        Assert.Contains(sound, result.Report.Assets);

        // The table is readable without registering a single component type.
        stream.Position = 0;
        var fromTable = SceneReader.ReadAssets(stream);
        Assert.Equal(result.Report.Assets, fromTable);
    }

    [Fact]
    public void AssetReferenceFieldSurvivesRoundTrip()
    {
        var sprite = Guid.NewGuid();
        var source = new World();
        var entity = source.Create();
        source.Add(entity, new SpriteAsset { Sprite = new AssetRef(sprite) });

        using var stream = new MemoryStream();
        SceneWriter.Write(source, stream);
        stream.Position = 0;

        var target = new World();
        SceneReader.Read(stream, target);

        var found = false;
        foreach (var chunk in target.Query<SpriteAsset>().Chunks())
        {
            var items = chunk.Get<SpriteAsset>();
            for (var i = 0; i < chunk.Count; i++)
            {
                Assert.Equal(sprite, items[i].Sprite.Id);
                Assert.True(items[i].Sound.IsEmpty);
                found = true;
            }
        }

        Assert.True(found);
    }

    [Fact]
    public void EmptyAssetReferencesAreNotDependencies()
    {
        var source = new World();
        source.Add(source.Create(), new SpriteAsset());

        using var stream = new MemoryStream();
        SceneWriter.Write(source, stream);
        stream.Position = 0;

        var result = SceneReader.Read(stream, new World());
        Assert.Empty(result.Report.Assets);

        stream.Position = 0;
        Assert.Empty(SceneReader.ReadAssets(stream));
    }

    [Fact]
    public void VersionThreeSceneIsMigratedWithAnEmptyDependencyTable()
    {
        using var stream = WriteV3((1, "A", 0));

        var result = SceneReader.Read(stream, new World());

        Assert.Equal(1, result.Report.EntityCount);
        Assert.Equal("A", result.Report.Names[1]);
        Assert.Empty(result.Report.Assets);
    }

    [Fact]
    public void NamesAndParentsRoundTrip()
    {
        var source = new World();
        var player = source.Create();
        var coin = source.Create();
        var spark = source.Create();
        source.Add(coin, new Health { Value = 3 });

        using var stream = new MemoryStream();
        SceneWriter.Write(
            source,
            stream,
            new Dictionary<Entity, int> { [player] = 1, [coin] = 2, [spark] = 3 },
            extras: null,
            names: new Dictionary<Entity, string> { [player] = "Player", [coin] = "Coin", [spark] = "Spark" },
            parentSceneIds: new Dictionary<Entity, int> { [coin] = 1, [spark] = 2 });
        stream.Position = 0;

        var result = SceneReader.Read(stream, new World());

        Assert.Equal("Player", result.Report.Names[1]);
        Assert.Equal("Coin", result.Report.Names[2]);
        Assert.Equal("Spark", result.Report.Names[3]);
        Assert.Equal(0, result.Report.ParentSceneIds[1]);
        Assert.Equal(1, result.Report.ParentSceneIds[2]);
        Assert.Equal(2, result.Report.ParentSceneIds[3]);
    }

    [Fact]
    public void EntitiesWithoutMetaAreUnnamedRoots()
    {
        var source = new World();
        source.Add(source.Create(), new Health { Value = 1 });
        source.Add(source.Create(), new Health { Value = 2 });

        using var stream = new MemoryStream();
        SceneWriter.Write(source, stream);
        stream.Position = 0;

        var result = SceneReader.Read(stream, new World());

        Assert.Equal(2, result.Report.EntityCount);
        Assert.All(result.Report.Names.Values, name => Assert.Equal(string.Empty, name));
        Assert.All(result.Report.ParentSceneIds.Values, parent => Assert.Equal(0, parent));
    }

    [Fact]
    public void MissingParentSceneIdIsRejected()
    {
        using var stream = WriteV3((1, "A", 5));

        Assert.Throws<SceneFormatException>(() => SceneReader.Read(stream, new World()));
    }

    [Fact]
    public void SelfParentIsRejected()
    {
        using var stream = WriteV3((1, "A", 1));

        Assert.Throws<SceneFormatException>(() => SceneReader.Read(stream, new World()));
    }

    [Fact]
    public void ParentCycleIsRejected()
    {
        using var stream = WriteV3((1, "A", 2), (2, "B", 1));

        Assert.Throws<SceneFormatException>(() => SceneReader.Read(stream, new World()));
    }

    [Fact]
    public void StoreKeepsSceneIdsAcrossSaveAndLoad()
    {
        var source = new World();
        source.Add(source.Create(), new Health { Value = 1 });
        source.Add(source.Create(), new Health { Value = 2 });

        var store = new SceneStore();
        using var first = new MemoryStream();
        store.Save(source, first);

        first.Position = 0;
        var loaded = new World();
        var result = store.Load(first, loaded);
        var originalIds = result.Report.SceneIds.ToDictionary(pair => pair.Value, pair => pair.Key);

        using var second = new MemoryStream();
        store.Save(loaded, second);

        second.Position = 0;
        var again = new SceneStore().Load(second, new World());

        Assert.Equal(2, again.Report.SceneIds.Count);
        Assert.Equal(originalIds.Keys.Order(), again.Report.SceneIds.Values.Order());
    }

    [Fact]
    public void StoreWritesUnknownComponentsBack()
    {
        var store = new SceneStore();
        using var input = WriteV1(unknownId: 60);
        var world = new World();
        var loaded = store.Load(input, world);
        Assert.Equal([60], loaded.Report.SkippedComponentIds);

        using var output = new MemoryStream();
        store.Save(world, output);

        output.Position = 0;
        var again = new SceneStore().Load(output, new World());

        Assert.Equal([60], again.Report.SkippedComponentIds);
        Assert.Equal([1, 2, 3, 4], again.Report.Unknown[0].Data);
        Assert.Equal(1, again.Report.EntityCount);
    }

    [Fact]
    public void SaveToFileAndLoadInFreshStoreKeepsValues()
    {
        var path = Path.Combine(Path.GetTempPath(), $"openengine-scene-{Guid.NewGuid():N}.oesc");
        try
        {
            var source = new World();
            var entity = source.Create();
            source.Add(entity, new Position { X = 8f, Y = 9f });

            var store = new SceneStore();
            using (var file = File.Create(path))
            {
                store.Save(source, file);
            }

            Assert.True(new FileInfo(path).Length > 0);

            var target = new World();
            var fresh = new SceneStore();
            using (var file = File.OpenRead(path))
            {
                var result = fresh.Load(file, target);
                Assert.Equal(1, result.Report.EntityCount);
            }

            foreach (var chunk in target.Query<Position>().Chunks())
            {
                Assert.Equal(8f, chunk.Get<Position>()[0].X);
                Assert.Equal(9f, chunk.Get<Position>()[0].Y);
            }
        }
        finally
        {
            File.Delete(path);
        }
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
            writer.Write(string.Empty);
            writer.Write(0);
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
    public void DuplicateSceneIdIsRejected()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(SceneFormat.Magic);
            writer.Write(SceneFormat.CurrentVersion);
            writer.Write(0);
            writer.Write(2);
            writer.Write(5);
            writer.Write(string.Empty);
            writer.Write(0);
            writer.Write(0);
            writer.Write(5);
            writer.Write(string.Empty);
            writer.Write(0);
            writer.Write(0);
        }

        stream.Position = 0;

        Assert.Throws<SceneFormatException>(() => SceneReader.Read(stream, new World()));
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
        Assert.StartsWith($"{{\n  \"version\": {SceneFormat.CurrentVersion}", json);
    }

    [Fact]
    public void JsonExportOfEmptyWorldIsValidShape()
    {
        var json = SceneJsonExporter.Export(new World());

        Assert.Contains("\"entities\": []", json);
    }

    private static MemoryStream WriteV2(params int[] sceneIds)
    {
        var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(SceneFormat.Magic);
            writer.Write(2);
            writer.Write(0);
            writer.Write(sceneIds.Length);
            foreach (var sceneId in sceneIds)
            {
                writer.Write(sceneId);
                writer.Write(0);
            }
        }

        stream.Position = 0;
        return stream;
    }

    private static MemoryStream WriteV3(params (int SceneId, string Name, int Parent)[] entities)
    {
        var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(SceneFormat.Magic);
            writer.Write(3);
            writer.Write(0);
            writer.Write(entities.Length);
            foreach (var entity in entities)
            {
                writer.Write(entity.SceneId);
                writer.Write(entity.Name);
                writer.Write(entity.Parent);
                writer.Write(0);
            }
        }

        stream.Position = 0;
        return stream;
    }

    private static MemoryStream WriteV1(int? unknownId)
    {
        var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(SceneFormat.Magic);
            writer.Write(1);

            if (unknownId is null)
            {
                writer.Write(0);
                writer.Write(2);
                writer.Write(0);
                writer.Write(0);
            }
            else
            {
                writer.Write(1);
                writer.Write(unknownId.Value);
                writer.Write(4);
                writer.Write(0UL);
                writer.Write("Ghost");
                writer.Write(1);
                writer.Write(1);
                writer.Write(unknownId.Value);
                writer.Write(4);
                writer.Write(new byte[] { 1, 2, 3, 4 });
            }
        }

        stream.Position = 0;
        return stream;
    }
}
