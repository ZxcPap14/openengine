using System.Runtime.Versioning;
using Xunit;

namespace OpenEngine.Audio.Tests;

/// <summary>
/// The WASAPI backend must fail gracefully on a machine without a usable endpoint — CI has none.
/// Everything beyond creation is verified on real hardware by the HelloAudio sample.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WasapiTests
{
    [Fact]
    public void Creation_never_throws_and_disposes_cleanly()
    {
        // No assertion on the outcome: a desktop has an endpoint, a CI runner does not, and both
        // are correct here.
        if (!WasapiAudioDevice.TryCreate(out var device, out var error))
        {
            return;
        }

        Assert.Null(error);
        Assert.True(device!.SampleRate > 0);
        device.Dispose();
    }
}
