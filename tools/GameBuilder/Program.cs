using System.Diagnostics;
using OpenEngine.Core.Assets;

// The one-command game build: game + content -> a runnable folder.
// Usage: dotnet run --project tools/GameBuilder -- <game directory>
// Validates game.json, imports Assets/ into Library/, lays artifacts out in Content/, then
// publishes the game project into dist/ with the content beside the executable.
if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: dotnet run --project tools/GameBuilder -- <game directory>");
    return 2;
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
var process = Process.Start(new ProcessStartInfo
{
    FileName = "dotnet",
    Arguments = $"publish \"{project[0]}\" -c Release -o \"{dist}\" --nologo -v q",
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
