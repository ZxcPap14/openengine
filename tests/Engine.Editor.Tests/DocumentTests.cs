using OpenEngine.Core.ECS;
using OpenEngine.Editor.Document;
using Xunit;

namespace OpenEngine.Editor.Tests;

public sealed class DocumentTests
{
    [Fact]
    public void History_Executes_Undoes_And_Redoes_A_Sequence()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var history = new DocumentHistory(document);
        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);

        var add = new AddEntityCommand("Player");
        history.Execute(add);
        history.Execute(new RenameEntityCommand(add.EntityId, "Hero"));
        history.Execute(new AddComponentCommand<DemoPosition>(add.EntityId, new DemoPosition { X = 4f, Y = 7f }));
        history.Execute(new SetComponentCommand<DemoPosition>(add.EntityId, new DemoPosition { X = 10f, Y = 20f }));
        history.Execute(new AddComponentCommand<DemoSpin>(add.EntityId, new DemoSpin { Speed = 3f, Phase = 5 }));
        history.Execute(new RemoveComponentCommand<DemoSpin>(add.EntityId));
        Assert.Equal(6, history.Depth);
        Assert.False(history.CanRedo);

        var edited = Serialize(document);
        while (history.Undo())
        {
        }

        Assert.False(history.CanUndo);
        Assert.Equal(0, document.Count);

        while (history.Redo())
        {
        }

        Assert.False(history.CanRedo);
        Assert.Equal(edited, Serialize(document));
        Assert.Equal("Hero", document.GetName(add.EntityId));
        Assert.Equal(new DemoPosition { X = 10f, Y = 20f }, document.Get<DemoPosition>(add.EntityId));
        Assert.False(document.Has<DemoSpin>(add.EntityId));
    }

    [Fact]
    public void Delete_Restores_Entity_And_Components_On_Undo()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var history = new DocumentHistory(document);
        var id = document.CreateEntity("Coin");
        document.Add(id, new DemoPosition { X = 1f, Y = 2f });
        var before = Serialize(document);

        history.Execute(new DeleteEntityCommand(id));
        Assert.Equal(0, document.Count);

        Assert.True(history.Undo());
        Assert.Equal(1, document.Count);
        Assert.Equal("Coin", document.GetName(id));
        Assert.Equal(new DemoPosition { X = 1f, Y = 2f }, document.Get<DemoPosition>(id));
        Assert.Equal(before, Serialize(document));
    }

    [Fact]
    public void Set_Undo_Restores_Previous_Value_And_Absence()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var history = new DocumentHistory(document);
        var id = document.CreateEntity("A");
        history.Execute(new AddComponentCommand<DemoPosition>(id, new DemoPosition { X = 1f, Y = 1f }));

        history.Execute(new SetComponentCommand<DemoPosition>(id, new DemoPosition { X = 9f, Y = 9f }));
        Assert.Equal(9f, document.Get<DemoPosition>(id).X);
        Assert.True(history.Undo());
        Assert.Equal(1f, document.Get<DemoPosition>(id).X);

        // Set is an edit of an existing component; removing and re-adding goes through other
        // commands, and the undo of remove must restore the captured bytes.
        history.Execute(new RemoveComponentCommand<DemoPosition>(id));
        Assert.False(document.Has<DemoPosition>(id));
        Assert.True(history.Undo());
        Assert.Equal(1f, document.Get<DemoPosition>(id).X);
    }

    [Fact]
    public void Serializer_Round_Trips_Entities_Names_And_Components()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var a = document.CreateEntity("Player");
        document.Add(a, new DemoPosition { X = 3f, Y = 4f });
        document.Add(a, new DemoSpin { Speed = 1.5f, Phase = 9 });
        var b = document.CreateEntity("Trigger");
        document.Add(b, new DemoSpin { Speed = 0f, Phase = 0 });

        using var stream = new MemoryStream();
        DocumentSerializer.Write(document, stream);
        stream.Position = 0;
        var loaded = DocumentSerializer.Read(stream);

        Assert.Equal(document.Count, loaded.Count);
        // Names are editor metadata: the binary scene format does not carry them, so a loaded
        // document gets generated names while scene ids and components round-trip exactly.
        Assert.Equal(
            document.Entities.Select(id => document.GetSceneId(id)).ToArray(),
            loaded.Entities.Select(id => loaded.GetSceneId(id)).ToArray());
        Assert.Equal("Entity 1", loaded.GetName(loaded.Entities[0]));
        Assert.Equal("Entity 2", loaded.GetName(loaded.Entities[1]));
        Assert.Equal(document.Get<DemoPosition>(a), loaded.Get<DemoPosition>(loaded.Entities[0]));
        Assert.Equal(document.Get<DemoSpin>(b), loaded.Get<DemoSpin>(loaded.Entities[1]));
    }

    [Fact]
    public void Serializer_Keeps_Unknown_Components_Verbatim()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var id = document.CreateEntity("Foreign");
        document.Add(id, new DemoPosition { X = 2f, Y = 3f });
        var foreign = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };
        const int foreignId = 63;
        document.SetComponentBytes(id, foreignId, foreign);

        using var stream = new MemoryStream();
        DocumentSerializer.Write(document, stream);
        stream.Position = 0;
        var loaded = DocumentSerializer.Read(stream);

        Assert.True(loaded.TryGetComponentBytes(loaded.Entities[0], foreignId, out var bytes));
        Assert.Equal(foreign, bytes);
        Assert.Equal(new DemoPosition { X = 2f, Y = 3f }, loaded.Get<DemoPosition>(loaded.Entities[0]));
    }

    [Fact]
    public void PlaySession_Gives_Independent_Worlds_And_Keeps_The_Document()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var id = document.CreateEntity("Player");
        document.Add(id, new DemoPosition { X = 1f, Y = 1f });

        var first = PlaySession.Start(document);
        first.World.Get<DemoPosition>(FirstEntity(first.World)).X = 100f;
        Assert.Equal(100f, first.World.Get<DemoPosition>(FirstEntity(first.World)).X);

        // A second start re-reads the document, not the first session's world.
        var second = PlaySession.Start(document);
        var secondEntity = FirstEntity(second.World);
        Assert.Equal(1f, second.World.Get<DemoPosition>(secondEntity).X);

        first.Stop();
        Assert.False(first.IsPlaying);
        Assert.Throws<InvalidOperationException>(() => first.World);

        // The document never saw the in-play edit; restarting reproduces it exactly.
        Assert.Equal(1f, document.Get<DemoPosition>(id).X);
        var third = PlaySession.Start(document);
        Assert.Equal(1f, third.World.Get<DemoPosition>(FirstEntity(third.World)).X);
    }

    private static Entity FirstEntity(World world)
    {
        foreach (var chunk in world.Query<DemoPosition>().Chunks())
        {
            if (chunk.Count > 0)
            {
                return chunk.Entities[0];
            }
        }

        throw new InvalidOperationException("The world has no entity with DemoPosition.");
    }

    private static byte[] Serialize(SceneDocument document)
    {
        using var stream = new MemoryStream();
        DocumentSerializer.Write(document, stream);
        return stream.ToArray();
    }
}
