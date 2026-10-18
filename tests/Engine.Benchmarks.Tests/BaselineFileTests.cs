using OpenEngine.Benchmarks;
using Xunit;

namespace OpenEngine.Benchmarks.Tests;

public sealed class BaselineFileTests
{
    [Fact]
    public void Round_trips_a_machine_entry()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var baseline = new BaselineFile();
            baseline.Machines["test cpu | 8 cores"] = new MachineBaseline
            {
                CapturedAt = "2026-10-18T00:00:00+00:00",
                Runtime = ".NET 10.0.0",
                OperatingSystem = "Windows",
                Metrics = new SortedDictionary<string, double> { ["ecs.update.10k"] = 0.0435 },
            };

            baseline.Save(path);
            var loaded = BaselineFile.Load(path);
            var machine = loaded.ForMachine("test cpu | 8 cores");

            Assert.NotNull(machine);
            Assert.Equal(".NET 10.0.0", machine.Runtime);
            Assert.Equal(0.0435, machine.Metrics["ecs.update.10k"], 6);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Returns_null_for_an_unknown_machine()
    {
        var baseline = new BaselineFile();

        Assert.Null(baseline.ForMachine("other cpu | 2 cores"));
    }

    [Fact]
    public void Keeps_other_machines_when_adding_an_entry()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var baseline = new BaselineFile();
            baseline.Machines["first"] = new MachineBaseline();
            baseline.Save(path);

            var loaded = BaselineFile.Load(path);
            loaded.Machines["second"] = new MachineBaseline();
            loaded.Save(path);
            var reloaded = BaselineFile.Load(path);

            Assert.Equal(2, reloaded.Machines.Count);
            Assert.NotNull(reloaded.ForMachine("first"));
            Assert.NotNull(reloaded.ForMachine("second"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Compares_against_the_current_machine_signature()
    {
        Assert.False(string.IsNullOrWhiteSpace(MachineSignature.Current));
        Assert.Contains(" cores", MachineSignature.Current, StringComparison.Ordinal);
    }
}
