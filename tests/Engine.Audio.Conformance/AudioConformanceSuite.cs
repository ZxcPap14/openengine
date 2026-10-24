using System.Numerics;
using OpenEngine.Contracts.Audio;
using Xunit;

namespace OpenEngine.Audio.Conformance;

/// <summary>
/// Shared behaviour for any audio device: sounds, voices, buses, the listener and the loudness
/// of every refusal. A test that needs virtual time calls <see cref="AdvanceTime"/>, which only
/// the implementations with a manual clock override.
/// </summary>
public abstract class AudioConformanceSuite
{
    /// <summary>Creates the device under test.</summary>
    /// <returns>A fresh device.</returns>
    protected abstract IAudioDevice CreateDevice();

    /// <summary>
    /// Lets <paramref name="seconds"/> of audio time pass. The default does nothing: a real
    /// device mixes in the background, a manual one is driven by its own implementation.
    /// </summary>
    /// <param name="device">The device under test.</param>
    /// <param name="seconds">How much time passes.</param>
    protected virtual void AdvanceTime(IAudioDevice device, float seconds)
    {
    }

    /// <summary>A played voice is immediately live.</summary>
    [Fact]
    public void A_played_voice_is_live()
    {
        using var device = CreateDevice();
        var sound = device.CreateSound(Tone(0.5f, device.SampleRate), 1, device.SampleRate);

        var voice = device.Play(sound, new PlayDesc());

        Assert.True(voice.IsValid);
        Assert.True(device.IsPlaying(voice));
    }

    /// <summary>Stopping a voice ends it after the device has processed the command.</summary>
    [Fact]
    public void Stopping_a_voice_ends_it()
    {
        using var device = CreateDevice();
        var sound = device.CreateSound(Tone(0.5f, device.SampleRate), 1, device.SampleRate);
        var voice = device.Play(sound, new PlayDesc());

        device.Stop(voice);
        AdvanceTime(device, 0.01f);

        Assert.False(device.IsPlaying(voice));
    }

    /// <summary>A non-looping voice ends on its own when the sound has fully played.</summary>
    [Fact]
    public void A_voice_ends_when_its_sound_ends()
    {
        using var device = CreateDevice();
        var sound = device.CreateSound(Tone(0.25f, device.SampleRate), 1, device.SampleRate);
        var voice = device.Play(sound, new PlayDesc());

        AdvanceTime(device, 0.5f);

        Assert.False(device.IsPlaying(voice));
    }

    /// <summary>A looping voice survives past the end of its sound.</summary>
    [Fact]
    public void A_looping_voice_keeps_playing()
    {
        using var device = CreateDevice();
        var sound = device.CreateSound(Tone(0.25f, device.SampleRate), 1, device.SampleRate);
        var voice = device.Play(sound, new PlayDesc { Loop = true });

        AdvanceTime(device, 1f);

        Assert.True(device.IsPlaying(voice));
        device.Stop(voice);
    }

    /// <summary>A paused voice neither plays nor advances while paused.</summary>
    [Fact]
    public void A_paused_voice_waits()
    {
        using var device = CreateDevice();
        var sound = device.CreateSound(Tone(0.25f, device.SampleRate), 1, device.SampleRate);
        var voice = device.Play(sound, new PlayDesc());

        device.SetPaused(voice, true);
        AdvanceTime(device, 0.5f);
        Assert.True(device.IsPlaying(voice), "a paused voice must not end while paused");

        device.SetPaused(voice, false);
        AdvanceTime(device, 0.5f);
        Assert.False(device.IsPlaying(voice));
    }

    /// <summary>Destroying a sound ends every voice that still plays it.</summary>
    [Fact]
    public void Destroying_a_sound_stops_its_voices()
    {
        using var device = CreateDevice();
        var sound = device.CreateSound(Tone(0.5f, device.SampleRate), 1, device.SampleRate);
        var voice = device.Play(sound, new PlayDesc());

        device.DestroySound(sound);
        AdvanceTime(device, 0.01f);

        Assert.False(device.IsPlaying(voice));
        Assert.Throws<InvalidOperationException>(() => device.Play(sound, new PlayDesc()));
    }

    /// <summary>Handles that never were, and ended handles, report not playing.</summary>
    [Fact]
    public void Unknown_and_ended_handles_are_not_playing()
    {
        using var device = CreateDevice();
        var sound = device.CreateSound(Tone(0.25f, device.SampleRate), 1, device.SampleRate);
        var voice = device.Play(sound, new PlayDesc());
        device.Stop(voice);
        AdvanceTime(device, 0.01f);

        Assert.False(device.IsPlaying(VoiceHandle.Invalid));
        Assert.False(device.IsPlaying(new VoiceHandle(9999, 0)));
        Assert.False(device.IsPlaying(voice));
        Assert.False(device.IsPlaying(new VoiceHandle(voice.Id, voice.Generation + 1)));
    }

    /// <summary>The listener position round-trips.</summary>
    [Fact]
    public void The_listener_position_round_trips()
    {
        using var device = CreateDevice();

        device.ListenerPosition = new Vector2(30f, -40f);

        Assert.Equal(new Vector2(30f, -40f), device.ListenerPosition);
    }

    /// <summary>Invalid sound data is rejected loudly.</summary>
    [Fact]
    public void Invalid_sound_data_is_rejected()
    {
        using var device = CreateDevice();

        Assert.Throws<ArgumentException>(() => device.CreateSound([], 1, device.SampleRate));
        Assert.Throws<ArgumentException>(() => device.CreateSound(Tone(0.1f, device.SampleRate), 3, device.SampleRate));
        Assert.Throws<ArgumentException>(() => device.CreateSound(Tone(0.1f, device.SampleRate), 1, 0));
    }

    /// <summary>A destroyed sound handle fails loudly instead of coming back.</summary>
    [Fact]
    public void A_destroyed_sound_fails_loudly()
    {
        using var device = CreateDevice();
        var sound = device.CreateSound(Tone(0.1f, device.SampleRate), 1, device.SampleRate);
        device.DestroySound(sound);

        Assert.Throws<InvalidOperationException>(() => device.DestroySound(sound));
    }

    /// <summary>Invalid play descriptions are rejected.</summary>
    [Fact]
    public void Invalid_play_descriptions_are_rejected()
    {
        using var device = CreateDevice();
        var sound = device.CreateSound(Tone(0.1f, device.SampleRate), 1, device.SampleRate);

        Assert.Throws<ArgumentException>(() => device.Play(sound, new PlayDesc { Pitch = 0f }));
        Assert.Throws<ArgumentException>(() => device.Play(sound, new PlayDesc { Pitch = 8f }));
        Assert.Throws<ArgumentException>(() => device.Play(sound, new PlayDesc { Volume = -1f }));
    }

    /// <summary>Negative or non-finite volumes are rejected everywhere.</summary>
    [Fact]
    public void Negative_volumes_are_rejected()
    {
        using var device = CreateDevice();
        var sound = device.CreateSound(Tone(0.1f, device.SampleRate), 1, device.SampleRate);
        var voice = device.Play(sound, new PlayDesc());

        Assert.Throws<ArgumentOutOfRangeException>(() => device.SetVolume(voice, -0.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => device.SetBusVolume(AudioBus.Sfx, -0.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => device.SetBusVolume(AudioBus.Master, float.NaN));
    }

    /// <summary>
    /// A half-second 440 Hz sine at a modest amplitude, mono or stereo.
    /// </summary>
    /// <param name="seconds">Length of the tone.</param>
    /// <param name="rate">Sample rate.</param>
    /// <returns>Interleaved float samples.</returns>
    protected static float[] Tone(float seconds, int rate)
    {
        var samples = new float[(int)(seconds * rate)];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = MathF.Sin(i * MathF.PI * 2f * 440f / rate) * 0.25f;
        }

        return samples;
    }
}
