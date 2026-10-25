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
        // Names and scene ids ride in the scene file since format v3; only document identity
        // (Guids) is regenerated on load.
        Assert.Equal(
            document.Entities.Select(id => (document.GetName(id), document.GetSceneId(id))).ToArray(),
            loaded.Entities.Select(id => (loaded.GetName(id), loaded.GetSceneId(id))).ToArray());
        Assert.Equal("Player", loaded.GetName(loaded.Entities[0]));
        Assert.Equal("Trigger", loaded.GetName(loaded.Entities[1]));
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

    [Fact]
    public void SetParent_Moves_The_Subtree_As_The_Last_Child()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var a = document.CreateEntity("A");
        var b = document.CreateEntity("B");
        var c = document.CreateEntity("C");
        var a1 = document.CreateEntity("A1");
        document.SetParent(a1, a);

        document.SetParent(b, a);

        Assert.Equal([a, a1, b, c], document.Entities);
        Assert.Equal(a, document.GetParent(b));
        Assert.Null(document.GetParent(c));
    }

    [Fact]
    public void SetParent_Rejects_Self_And_Own_Descendant()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var a = document.CreateEntity("A");
        var b = document.CreateEntity("B");
        document.SetParent(b, a);

        Assert.Throws<InvalidOperationException>(() => document.SetParent(a, a));
        Assert.Throws<InvalidOperationException>(() => document.SetParent(a, b));
    }

    [Fact]
    public void MoveBefore_Places_The_Subtree_As_A_Sibling()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var r1 = document.CreateEntity("R1");
        var r2 = document.CreateEntity("R2");
        var r2c = document.CreateEntity("R2C");
        var r3 = document.CreateEntity("R3");
        document.SetParent(r2c, r2);

        document.MoveBefore(r2, r1);

        Assert.Equal([r2, r2c, r1, r3], document.Entities);
        Assert.Null(document.GetParent(r2));
    }

    [Fact]
    public void MoveBefore_Rejects_Its_Own_Subtree()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var a = document.CreateEntity("A");
        var b = document.CreateEntity("B");
        document.SetParent(b, a);

        Assert.Throws<InvalidOperationException>(() => document.MoveBefore(a, b));
        Assert.Throws<InvalidOperationException>(() => document.MoveBefore(a, a));
    }

    [Fact]
    public void Delete_Removes_The_Whole_Subtree()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var a = document.CreateEntity("A");
        var a1 = document.CreateEntity("A1");
        document.SetParent(document.CreateEntity("A1X"), a1);
        document.SetParent(a1, a);
        var b = document.CreateEntity("B");

        document.DeleteEntity(a);

        Assert.Equal([b], document.Entities);
    }

    [Fact]
    public void Delete_Undo_Restores_The_Subtree_At_Its_Place()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var history = new DocumentHistory(document);
        var a = document.CreateEntity("A");
        document.Add(a, new DemoPosition { X = 1f, Y = 2f });
        var a1 = document.CreateEntity("A1");
        document.SetParent(a1, a);
        document.Add(a1, new DemoSpin { Speed = 2f, Phase = 4 });
        var b = document.CreateEntity("B");
        var before = Serialize(document);

        history.Execute(new DeleteEntityCommand(a));
        Assert.Equal([b], document.Entities);

        Assert.True(history.Undo());
        Assert.Equal(3, document.Count);
        Assert.Equal([a, a1, b], document.Entities);
        Assert.Equal(a, document.GetParent(a1));
        Assert.Equal(before, Serialize(document));
    }

    [Fact]
    public void Delete_Redo_Works_After_Undo()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var history = new DocumentHistory(document);
        var a = document.CreateEntity("A");
        var a1 = document.CreateEntity("A1");
        document.SetParent(a1, a);
        document.CreateEntity("B");

        history.Execute(new DeleteEntityCommand(a));
        Assert.True(history.Undo());
        Assert.Equal(3, document.Count);

        // Redo re-executes the command; it used to throw on a single-use guard.
        Assert.True(history.Redo());
        Assert.Equal(1, document.Count);
    }

    [Fact]
    public void Reparent_Undo_And_Redo_Restore_The_Exact_Order()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var history = new DocumentHistory(document);
        var a = document.CreateEntity("A");
        var a1 = document.CreateEntity("A1");
        document.SetParent(a1, a);
        var b = document.CreateEntity("B");
        var c = document.CreateEntity("C");
        var before = Serialize(document);

        history.Execute(new ReparentCommand(c, a));
        Assert.Equal([a, a1, c, b], document.Entities);
        var reparented = Serialize(document);

        Assert.True(history.Undo());
        Assert.Equal([a, a1, b, c], document.Entities);
        Assert.Equal(before, Serialize(document));

        Assert.True(history.Redo());
        Assert.Equal(reparented, Serialize(document));
    }

    [Fact]
    public void MoveEntity_Undo_Restores_The_Exact_Order()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var history = new DocumentHistory(document);
        var a = document.CreateEntity("A");
        var a1 = document.CreateEntity("A1");
        document.SetParent(a1, a);
        var b = document.CreateEntity("B");
        var c = document.CreateEntity("C");
        var before = Serialize(document);

        history.Execute(new MoveEntityCommand(a, c));
        Assert.Equal([b, a, a1, c], document.Entities);

        Assert.True(history.Undo());
        Assert.Equal([a, a1, b, c], document.Entities);
        Assert.Equal(before, Serialize(document));
    }

    [Fact]
    public void Serializer_Round_Trips_The_Tree()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var a = document.CreateEntity("A");
        var b = document.CreateEntity("B");
        var c = document.CreateEntity("C");
        var d = document.CreateEntity("D");
        document.SetParent(b, a);
        document.SetParent(c, a);
        document.SetParent(d, b);

        using var stream = new MemoryStream();
        DocumentSerializer.Write(document, stream);
        stream.Position = 0;
        var loaded = DocumentSerializer.Read(stream);

        var names = loaded.Entities.Select(loaded.GetName).ToArray();
        Assert.Equal(["A", "B", "D", "C"], names);

        var loadedA = loaded.Entities[0];
        var loadedB = loaded.Entities[1];
        var loadedC = loaded.Entities[3];
        var loadedD = loaded.Entities[2];
        Assert.Null(loaded.GetParent(loadedA));
        Assert.Equal(loadedA, loaded.GetParent(loadedB));
        Assert.Equal(loadedA, loaded.GetParent(loadedC));
        Assert.Equal(loadedB, loaded.GetParent(loadedD));
    }

    [Fact]
    public void Serializer_Loads_Siblings_In_Canonical_Scene_Id_Order()
    {
        DemoComponents.Ensure();
        var document = new SceneDocument();
        var a = document.CreateEntity("A");
        var b = document.CreateEntity("B");
        var c = document.CreateEntity("C");
        document.SetParent(c, a);
        document.SetParent(b, a);
        document.MoveBefore(c, b);

        // The editor moved C before B; the file does not carry sibling order, so loading
        // canonicalizes children by scene id.
        using var stream = new MemoryStream();
        DocumentSerializer.Write(document, stream);
        stream.Position = 0;
        var loaded = DocumentSerializer.Read(stream);

        Assert.Equal(["A", "B", "C"], loaded.Entities.Select(loaded.GetName).ToArray());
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
