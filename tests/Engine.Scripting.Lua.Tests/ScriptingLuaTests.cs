namespace OpenEngine.Scripting.Lua.Tests;

using System.Runtime.InteropServices;
using MoonSharp.Interpreter;
using OpenEngine.Core.ECS;
using OpenEngine.Core.Systems;
using Xunit;

public class ScriptingLuaTests
{
    private const int TestPosId = 62;

    [StructLayout(LayoutKind.Sequential)]
    internal struct TestPos
    {
        public float X;
        public float Y;
    }

    // ---------- sandbox ----------

    [Fact]
    public void SandboxBlocksDangerousModules()
    {
        var sandbox = new LuaSandbox();
        var value = sandbox.Eval("return io == nil and os == nil and debug == nil and load == nil and require == nil and dofile == nil");
        Assert.True(value.Boolean);
    }

    [Fact]
    public void SandboxKeepsTheWhitelist()
    {
        var sandbox = new LuaSandbox();
        var value = sandbox.Eval("return math.floor(1.7) == 1 and string.upper('ab') == 'AB' and #table.pack(1, 2) == 2 and pcall(function() error('x') end) == false");
        Assert.True(value.Boolean);
    }

    [Fact]
    public void SandboxHasNoClrAccess()
    {
        var sandbox = new LuaSandbox();
        var value = sandbox.Eval("return System == nil and print ~= nil");
        Assert.True(value.Boolean);
    }

    [Fact]
    public void LoadThrowsOnSyntaxError()
    {
        var sandbox = new LuaSandbox();
        Assert.Throws<SyntaxErrorException>(() => sandbox.Load("function broken(", "bad"));
    }

    // ---------- handlers ----------

    [Fact]
    public void HandlerReceivesDeltaAndElapsed()
    {
        var sandbox = new LuaSandbox();
        sandbox.Load("function on_update(dt, t) last_dt = dt; last_t = t end", "game");
        var world = new World();
        var buffer = new CommandBuffer(world);
        var host = new ScriptHost(sandbox);
        host.RegisterHandler("on_update");

        host.Update(new FrameContext(world, buffer, 0.016f, 1.5));

        Assert.Equal(0.016, sandbox.Eval("return last_dt").Number, precision: 5);
        Assert.Equal(1.5, sandbox.Eval("return last_t").Number, precision: 5);
        Assert.Empty(host.Errors);
    }

    [Fact]
    public void RegisterHandlerRejectsUnknownNamesAndDuplicates()
    {
        var sandbox = new LuaSandbox();
        sandbox.Load("function a() end", "game");
        var host = new ScriptHost(sandbox);
        host.RegisterHandler("a");
        Assert.Throws<InvalidOperationException>(() => host.RegisterHandler("a"));
        Assert.Throws<InvalidOperationException>(() => host.RegisterHandler("missing"));
    }

    [Fact]
    public void ScriptErrorDoesNotStopOtherHandlers()
    {
        var sandbox = new LuaSandbox();
        sandbox.Load(
            "function boom() error('boom') end\r\n" +
            "function marker() done = true end",
            "game");
        var world = new World();
        var buffer = new CommandBuffer(world);
        var host = new ScriptHost(sandbox);
        host.RegisterHandler("boom");
        host.RegisterHandler("marker");

        host.Update(new FrameContext(world, buffer, 0.016f, 0.0));

        Assert.True(sandbox.Eval("return done").Boolean);
        var error = Assert.Single(host.Errors);
        Assert.Equal("boom", error.Handler);
        Assert.Contains("boom", error.Message);
    }

    // ---------- snapshots and command-buffer writes ----------

    [Fact]
    public void SnapshotFeedsReadsAndDestroyGoesThroughTheCommandBuffer()
    {
        ComponentRegistry.Register<TestPos>(TestPosId);
        var sandbox = new LuaSandbox();
        sandbox.Load(
            "function on_update(dt, t)\r\n" +
            "  local best, bd = nil, 1e18\r\n" +
            "  for i = 1, 3 do\r\n" +
            "    local x = snapshot.enemies['x' .. i]\r\n" +
            "    if x < bd then bd = x; best = snapshot.enemies['h' .. i] end\r\n" +
            "  end\r\n" +
            "  api.destroy(best)\r\n" +
            "end",
            "game");
        var world = new World();
        var a = world.Create();
        world.Add(a, new TestPos { X = 10f, Y = 0f });
        var b = world.Create();
        world.Add(b, new TestPos { X = 2f, Y = 0f });
        var c = world.Create();
        world.Add(c, new TestPos { X = 7f, Y = 0f });
        var buffer = new CommandBuffer(world);
        var host = new ScriptHost(sandbox);
        host.DefineSnapshot("enemies", context =>
        {
            var index = 1;
            foreach (var chunk in context.World.Query<TestPos>().Chunks())
            {
                var positions = chunk.Get<TestPos>();
                for (var row = 0; row < chunk.Count; row++)
                {
                    context.PutNumber($"x{index}", positions[row].X);
                    context.PutEntity($"h{index}", chunk.Entities[row]);
                    index++;
                }
            }
        });
        host.RegisterHandler("on_update");

        host.Update(new FrameContext(world, buffer, 0.016f, 0.0));

        // Writes are queued: nothing changed until the phase boundary plays the buffer back.
        Assert.Equal(3, world.Count);
        Assert.Empty(host.Errors);

        buffer.Playback();

        Assert.Equal(2, world.Count);
        Assert.False(world.IsAlive(b));
        Assert.True(world.IsAlive(a));
        Assert.True(world.IsAlive(c));
    }

    [Fact]
    public void SnapshotValuesRefreshEveryFrame()
    {
        ComponentRegistry.Register<TestPos>(TestPosId);
        var sandbox = new LuaSandbox();
        sandbox.Load("function on_update(dt, t) seen = snapshot.enemy.x end", "game");
        var world = new World();
        var entity = world.Create();
        world.Add(entity, new TestPos { X = 1f, Y = 0f });
        var buffer = new CommandBuffer(world);
        var host = new ScriptHost(sandbox);
        host.DefineSnapshot("enemy", context =>
        {
            foreach (var chunk in context.World.Query<TestPos>().Chunks())
            {
                var positions = chunk.Get<TestPos>();
                for (var row = 0; row < chunk.Count; row++)
                {
                    context.PutNumber("x", positions[row].X);
                    context.PutEntity("handle", chunk.Entities[row]);
                }
            }
        });
        host.RegisterHandler("on_update");

        host.Update(new FrameContext(world, buffer, 0.016f, 0.0));
        Assert.Equal(1f, sandbox.Eval("return seen").Number, precision: 5);

        world.Set(entity, new TestPos { X = 9f, Y = 0f });
        host.Update(new FrameContext(world, buffer, 0.016f, 0.0));
        Assert.Equal(9f, sandbox.Eval("return seen").Number, precision: 5);
    }

    [Fact]
    public void DestroyingAStaleHandleIsACapturedError()
    {
        ComponentRegistry.Register<TestPos>(TestPosId);
        var sandbox = new LuaSandbox();
        sandbox.Load("function on_update(dt, t) api.destroy(snapshot.enemy.dead) end", "game");
        var world = new World();
        var dead = world.Create();
        world.Destroy(dead);
        var alive = world.Create();
        world.Add(alive, new TestPos { X = 1f, Y = 0f });
        var buffer = new CommandBuffer(world);
        var host = new ScriptHost(sandbox);
        host.DefineSnapshot("enemy", context =>
        {
            context.PutEntity("dead", dead);
            foreach (var chunk in context.World.Query<TestPos>().Chunks())
            {
                context.PutEntity("handle", chunk.Entities[0]);
            }
        });
        host.RegisterHandler("on_update");

        host.Update(new FrameContext(world, buffer, 0.016f, 0.0));

        var error = Assert.Single(host.Errors);
        Assert.Equal("on_update", error.Handler);
        Assert.Contains("not alive", error.Message);
        buffer.Playback();
        Assert.Equal(1, world.Count);
        Assert.True(world.IsAlive(alive));
    }

    // ---------- budget ----------

    [Fact]
    public void RunawayScriptCannotHangTheGame()
    {
        var sandbox = new LuaSandbox();
        sandbox.Load("function runaway() while true do end end", "game");
        var world = new World();
        var buffer = new CommandBuffer(world);
        var host = new ScriptHost(sandbox);
        host.RegisterHandler("runaway");

        // Returns instead of hanging; the fault is captured with the budget message.
        host.Update(new FrameContext(world, buffer, 0.016f, 0.0));

        var error = Assert.Single(host.Errors);
        Assert.Equal("runaway", error.Handler);
        Assert.Contains("instruction budget", error.Message);

        // The game keeps running: a healthy handler on the same host still executes.
        sandbox.Load("function healthy() ran = true end", "game2");
        host.RegisterHandler("healthy");
        host.Update(new FrameContext(world, buffer, 0.016f, 0.0));
        Assert.True(sandbox.Eval("return ran").Boolean);
        Assert.Single(host.Errors);
    }

    [Fact]
    public void BudgetIsConfigurable()
    {
        var sandbox = new LuaSandbox(instructionBudget: 100);
        Assert.Equal(100, sandbox.InstructionBudget);
        sandbox.Load("function spin() local s = 0; for i = 1, 10000 do s = s + i end end", "game");
        var world = new World();
        var buffer = new CommandBuffer(world);
        var host = new ScriptHost(sandbox);
        host.RegisterHandler("spin");

        host.Update(new FrameContext(world, buffer, 0.016f, 0.0));

        Assert.Single(host.Errors);
        Assert.Contains("instruction budget", host.Errors[0].Message);
    }

    // ---------- hot reload ----------

    [Fact]
    public void ReloadPicksUpNewBehavior()
    {
        var path = Path.Combine(Path.GetTempPath(), $"openengine-rules-{Guid.NewGuid():N}.lua");
        try
        {
            File.WriteAllText(path, "function on_update(dt, t) value = 1 end");
            var sandbox = new LuaSandbox();
            var world = new World();
            var buffer = new CommandBuffer(world);
            var host = new ScriptHost(sandbox);
            host.LoadWatched(path);
            host.RegisterHandler("on_update");

            host.Update(new FrameContext(world, buffer, 0.016f, 0.0));
            Assert.Equal(1, sandbox.Eval("return value").Number);
            Assert.Equal(0, host.ReloadCount);
            Assert.Empty(host.Errors);

            File.WriteAllText(path, "function on_update(dt, t) value = 2 end");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(2));

            host.Update(new FrameContext(world, buffer, 0.016f, 0.0));

            Assert.Equal(2, sandbox.Eval("return value").Number);
            Assert.Equal(1, host.ReloadCount);
            Assert.Empty(host.Errors);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TouchedButUnchangedFileDoesNotReload()
    {
        var path = Path.Combine(Path.GetTempPath(), $"openengine-rules-{Guid.NewGuid():N}.lua");
        try
        {
            const string source = "function on_update(dt, t) value = 1 end";
            File.WriteAllText(path, source);
            var sandbox = new LuaSandbox();
            var world = new World();
            var buffer = new CommandBuffer(world);
            var host = new ScriptHost(sandbox);
            host.LoadWatched(path);
            host.RegisterHandler("on_update");

            File.WriteAllText(path, source);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(2));

            host.Update(new FrameContext(world, buffer, 0.016f, 0.0));

            Assert.Equal(0, host.ReloadCount);
            Assert.Empty(host.Errors);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void BrokenReloadKeepsOldChunkRunning()
    {
        var path = Path.Combine(Path.GetTempPath(), $"openengine-rules-{Guid.NewGuid():N}.lua");
        try
        {
            File.WriteAllText(path, "function on_update(dt, t) value = 1 end");
            var sandbox = new LuaSandbox();
            var world = new World();
            var buffer = new CommandBuffer(world);
            var host = new ScriptHost(sandbox);
            host.LoadWatched(path);
            host.RegisterHandler("on_update");
            host.Update(new FrameContext(world, buffer, 0.016f, 0.0));

            File.WriteAllText(path, "function on_update( broken");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(2));

            host.Update(new FrameContext(world, buffer, 0.016f, 0.0));

            // The fault is captured and the old chunk still served the frame.
            var error = Assert.Single(host.Errors);
            Assert.Equal("reload", error.Handler);
            Assert.Equal(1, sandbox.Eval("return value").Number);
            Assert.Equal(0, host.ReloadCount);

            File.WriteAllText(path, "function on_update(dt, t) value = 2 end");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(3));

            host.Update(new FrameContext(world, buffer, 0.016f, 0.0));

            Assert.Equal(2, sandbox.Eval("return value").Number);
            Assert.Equal(1, host.ReloadCount);
            Assert.Empty(host.Errors);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---------- system integration ----------

    [Fact]
    public void ScriptHostIsAnOrderedSystem()
    {
        var sandbox = new LuaSandbox();
        sandbox.Load("function on_update(dt, t) ran = true end", "game");
        var world = new World();
        var buffer = new CommandBuffer(world);
        var host = new ScriptHost(sandbox);
        host.RegisterHandler("on_update");

        var scheduler = new SystemScheduler();
        scheduler.Add(host, after: []);
        scheduler.Run(new FrameContext(world, buffer, 0.016f, 0.0));

        Assert.True(sandbox.Eval("return ran").Boolean);
        Assert.Equal("scripts", Assert.Single(scheduler.Systems).Name);
        Assert.Equal("scripting", Assert.Single(scheduler.Modules));
    }
}
