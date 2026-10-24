using System.Numerics;
using OpenEngine.Contracts.Audio;
using Xunit;

namespace OpenEngine.Audio.Tests;

/// <summary>The null device records what it was asked to do and drives its mixer by hand.</summary>
public sealed class NullAudioDeviceTests
{
    [Fact]
    public void Counters_track_the_calls()
    {
        using var device = new NullAudioDevice();
        var sound = device.CreateSound(AudioConformanceTools.Tone(0.1f, device.SampleRate), 1, device.SampleRate);
        var voice = device.Play(sound, new PlayDesc());
        device.Stop(voice);
        device.Advance(0.05f);

        Assert.Equal(1, device.SoundsCreated);
        Assert.Equal(1, device.VoicesStarted);
        Assert.Equal(1, device.StopRequests);
        Assert.Equal((long)(0.05f * device.SampleRate), device.FramesMixed);
    }

    [Fact]
    public void Time_passes_only_when_advanced()
    {
        using var device = new NullAudioDevice();
        var sound = device.CreateSound(AudioConformanceTools.Tone(0.1f, device.SampleRate), 1, device.SampleRate);
        var voice = device.Play(sound, new PlayDesc());

        Assert.True(device.IsPlaying(voice));
        device.Advance(0.05f);
        Assert.True(device.IsPlaying(voice), "half of the sound has played");
        device.Advance(0.1f);
        Assert.False(device.IsPlaying(voice));
    }

    [Fact]
    public void Dropped_commands_surface_through_the_device()
    {
        using var device = new NullAudioDevice();
        Assert.Equal(0, device.DroppedCommands);
    }
}

/// <summary>A shared tone factory for tests that live outside the conformance suite.</summary>
internal static class AudioConformanceTools
{
    /// <summary>A 440 Hz sine at 0.25 amplitude.</summary>
    /// <param name="seconds">Length in seconds.</param>
    /// <param name="rate">Sample rate.</param>
    /// <returns>Samples.</returns>
    public static float[] Tone(float seconds, int rate)
    {
        var samples = new float[(int)(seconds * rate)];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = MathF.Sin(i * MathF.PI * 2f * 440f / rate) * 0.25f;
        }

        return samples;
    }
}
