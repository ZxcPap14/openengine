using System.Runtime.InteropServices;

namespace OpenEngine.Benchmarks;

/// <summary>
/// Identifies the hardware a baseline was captured on. The baseline comparison only makes sense
/// within one machine class, and the identifier is stable enough for a game dev box and for a CI
/// runner family.
/// </summary>
internal static class MachineSignature
{
    /// <summary>Signature of the current machine.</summary>
    public static string Current { get; } = Build();

    private static string Build()
    {
        var processor = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
        if (string.IsNullOrWhiteSpace(processor))
        {
            processor = RuntimeInformation.ProcessArchitecture.ToString();
        }

        return $"{processor} | {Environment.ProcessorCount} cores";
    }
}
