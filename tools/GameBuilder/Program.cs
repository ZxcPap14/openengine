using System.Diagnostics;
using OpenEngine.Core.Assets;

// The one-command game build: game + content -> a runnable folder.
// Usage: dotnet run --project tools/GameBuilder -- <game directory> [--rid <rid>]
// Validates game.json, imports Assets/ into Library/, lays artifacts out in Content/, then
// publishes the game project into dist/ with the content beside the executable.
// A RID publishes a framework-dependent build for that platform: the apphost is the target's.
if (args.Length != 1 && args.Length != 3)
{
    Console.Error.WriteLine("Usage: dotnet run --project tools/GameBuilder -- <game directory> [--rid <rid>]");
    return 2;
}

string? runtime = null;
if (args.Length == 3)
{
    if (args[1] != "--rid")
    {
        Console.Error.WriteLine($"Unknown option '{args[1]}'; only --rid is accepted.");
        return 2;
    }

    runtime = args[2];
}

var gameDirectory = Path.GetFullPath(args[0]);
if (!Directory.Exists(gameDirectory))
{
    Console.Error.WriteLine($"Game directory '{gameDirectory}' does not exist.");
    return 2;
}

var clock = Stopwatch.StartNew();
GameBuildReport content;
try
{
    content = GameContentBuilder.Build(gameDirectory);
}
catch (Exception error)
{
    Console.Error.WriteLine($"build failed: {error.Message}");
    return 1;
}

Console.WriteLine($"content: {content.Imported} imported, {content.CacheHits} cache hits, {content.ContentFiles} files in Content/");
var project = Directory.EnumerateFiles(gameDirectory, "*.csproj", SearchOption.TopDirectoryOnly).ToList();
if (project.Count != 1)
{
    Console.Error.WriteLine($"Expected exactly one .csproj in '{gameDirectory}', found {project.Count}; publish skipped.");
    return 1;
}

var dist = Path.Combine(gameDirectory, "dist");
var publish = Stopwatch.StartNew();
// A RID publish without an explicit self-contained choice is an error in the SDK; the game
// stays framework-dependent so dist carries the target's apphost, not a runtime copy.
var runtimeArgs = runtime is null ? string.Empty : $" -r {runtime} --self-contained false";
var process = Process.Start(new ProcessStartInfo
{
    FileName = "dotnet",
    Arguments = $"publish \"{project[0]}\" -c Release -o \"{dist}\" --nologo -v q{runtimeArgs}",
    UseShellExecute = false,
    RedirectStandardOutput = true,
    RedirectStandardError = true,
});
if (process is null)
{
    Console.Error.WriteLine("Could not start dotnet publish.");
    return 1;
}

process.WaitForExit();
if (process.ExitCode != 0)
{
    // MSBuild reports errors on stdout; printing only stderr left the caller with "failed" and no reason.
    Console.Error.WriteLine(process.StandardOutput.ReadToEnd());
    Console.Error.WriteLine(process.StandardError.ReadToEnd());
    Console.Error.WriteLine("dotnet publish failed.");
    return 1;
}

Console.WriteLine($"publish: {publish.Elapsed.TotalSeconds:F1} s");

// Content and the manifest go beside the executable; the game loads Content/ when it exists.
CopyDirectory(Path.Combine(gameDirectory, "Content"), Path.Combine(dist, "Content"));
File.Copy(Path.Combine(gameDirectory, "game.json"), Path.Combine(dist, "game.json"), overwrite: true);

// Modules deploy as folders: whatever the game keeps in modules/ ships verbatim, each folder a
// module.json plus its assembly. A dev run reads the same layout next to the executable.
var modules = Path.Combine(gameDirectory, "modules");
if (Directory.Exists(modules))
{
    CopyDirectory(modules, Path.Combine(dist, "modules"));
}

clock.Stop();
Console.WriteLine($"build: {dist} in {clock.Elapsed.TotalSeconds:F1} s");
return 0;

static void CopyDirectory(string source, string target)
{
    Directory.CreateDirectory(target);
    foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
        var destination = Path.Combine(target, Path.GetRelativePath(source, file));
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(file, destination, overwrite: true);
    }
}
