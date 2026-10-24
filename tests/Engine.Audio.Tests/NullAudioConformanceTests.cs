using OpenEngine.Audio.Conformance;
using OpenEngine.Contracts.Audio;
using Xunit;

namespace OpenEngine.Audio.Tests;

/// <summary>Runs the shared audio conformance suite against the null device.</summary>
public sealed class NullAudioConformanceTests : AudioConformanceSuite
{
    /// <inheritdoc />
    protected override IAudioDevice CreateDevice() => new NullAudioDevice();

    /// <inheritdoc />
    protected override void AdvanceTime(IAudioDevice device, float seconds) =>
        ((NullAudioDevice)device).Advance(seconds);
}
