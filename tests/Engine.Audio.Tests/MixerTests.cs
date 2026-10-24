using System.Numerics;
using OpenEngine.Contracts.Audio;
using Xunit;

namespace OpenEngine.Audio.Tests;

/// <summary>Mixer specifics beyond the shared suite: panning, buses, pitch, the command ring.</summary>
public sealed class MixerTests
{
    private const int Rate = 48000;

    [Fact]
    public void A_centred_source_is_equal_on_both_ears()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Constant(0.5f), 1, Rate);
        mixer.Play(sound, new PlayDesc { Position = Vector2.Zero });

        var buffer = MixOneBlock(mixer, 480);

        // Equal-power pan: the centre shares the signal at cos(45°) on each ear.
        Assert.Equal(buffer[0], buffer[1], 4);
        AssertInRange(buffer[0], 0.33f, 0.38f);
    }

    [Fact]
    public void A_source_to_the_right_is_louder_on_the_right_ear()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Constant(0.5f), 1, Rate);
        mixer.Play(sound, new PlayDesc { Position = new Vector2(240f, 0f) });

        var buffer = MixOneBlock(mixer, 480);

        // At pan width the source sits fully on the right ear and half as loud by distance.
        AssertInRange(buffer[0], -0.01f, 0.01f);
        AssertInRange(buffer[1], 0.2f, 0.3f);
    }

    [Fact]
    public void A_distant_source_is_quieter()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Constant(0.5f), 1, Rate);
        mixer.Play(sound, new PlayDesc { Position = new Vector2(720f, 0f) });

        var buffer = MixOneBlock(mixer, 480);

        // 720 px away: a quarter of the authored amplitude, still panned fully right.
        AssertInRange(buffer[0], -0.01f, 0.01f);
        AssertInRange(buffer[1], 0.1f, 0.16f);
    }

    [Fact]
    public void Bus_volumes_multiply_into_the_mix()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Constant(0.5f), 1, Rate);
        mixer.Play(sound, new PlayDesc { Bus = AudioBus.Music });
        mixer.SetBusVolume(AudioBus.Music, 0.5f);

        var buffer = MixOneBlock(mixer, 480);

        AssertInRange(buffer[0], 0.2f, 0.3f);
    }

    [Fact]
    public void Master_scales_every_bus()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Constant(0.5f), 1, Rate);
        mixer.Play(sound, new PlayDesc());
        mixer.SetBusVolume(AudioBus.Master, 0.25f);

        var buffer = MixOneBlock(mixer, 480);

        AssertInRange(buffer[0], 0.1f, 0.15f);
    }

    [Fact]
    public void Pitch_two_plays_twice_as_fast()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Tone(0.1f), 1, Rate);
        var voice = mixer.Play(sound, new PlayDesc { Pitch = 2f });

        mixer.Mix(new float[2 * Rate], Rate); // one full second of output

        Assert.False(mixer.IsPlaying(voice), "a 0.1 s tone at pitch 2 ends within a second");
    }

    [Fact]
    public void A_loop_never_runs_out()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Tone(0.1f), 1, Rate);
        var voice = mixer.Play(sound, new PlayDesc { Loop = true });

        mixer.Mix(new float[2 * Rate], Rate);

        Assert.True(mixer.IsPlaying(voice));
    }

    [Fact]
    public void Mixing_allocates_nothing()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Tone(1f), 1, Rate);
        for (var i = 0; i < 64; i++)
        {
            mixer.Play(sound, new PlayDesc { Position = new Vector2(i * 8f, 0f) });
        }

        var buffer = new float[1920];
        mixer.Mix(buffer, 960); // warm up

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10; i++)
        {
            mixer.Mix(buffer, 960);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Fact]
    public void The_command_ring_drops_on_overflow_and_counts_it()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Constant(0.5f), 1, Rate);
        var voice = mixer.Play(sound, new PlayDesc());
        mixer.Mix(new float[1920], 960); // drain the play command, like the render thread would

        // Fill the queue with commands nobody drains; the ring takes a bounded number of them
        // and then drops instead of blocking or growing.
        long before = mixer.DroppedCommands;
        var queued = 0;
        while (mixer.DroppedCommands == before)
        {
            mixer.SetBusVolume(AudioBus.Sfx, 0.5f);
            queued++;
            Assert.True(queued < 10_000, "the ring must overflow eventually");
        }

        // Still full: the next command drops as well, and the counter keeps up.
        mixer.SetBusVolume(AudioBus.Sfx, 0.5f);
        Assert.Equal(before + 2, mixer.DroppedCommands);

        // The queue itself still works: the commands that fit drain and apply.
        var buffer = MixOneBlock(mixer, 480);
        Assert.True(mixer.IsPlaying(voice));
        AssertInRange(buffer[0], 0.2f, 0.3f); // the queued 0.5 sfx bus volume applied
    }

    [Fact]
    public void Voice_slots_are_reused_with_new_generations()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Tone(0.01f), 1, Rate);

        var first = mixer.Play(sound, new PlayDesc());
        mixer.Mix(new float[1920], 960);
        mixer.Mix(new float[1920], 960); // the 10 ms voice ends within 20 ms of output
        Assert.False(mixer.IsPlaying(first));

        var second = mixer.Play(sound, new PlayDesc());
        Assert.NotEqual(first, second);
        Assert.Equal(first.Id, second.Id);
        Assert.True(second.Generation > first.Generation);
    }

    [Fact]
    public void Stale_commands_are_ignored()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Tone(0.5f), 1, Rate);
        var first = mixer.Play(sound, new PlayDesc());
        mixer.Stop(first);
        mixer.Mix(new float[1920], 960);

        // Commands for the ended voice, and for the slot it will hand to the next play, must
        // not disturb whoever owns the slot now.
        mixer.SetVolume(first, 0f);
        mixer.SetPaused(first, true);
        mixer.Stop(first);

        var second = mixer.Play(sound, new PlayDesc());
        mixer.Mix(new float[1920], 960);
        Assert.True(mixer.IsPlaying(second));
    }

    [Fact]
    public void Exhausted_voice_slots_fail_loudly()
    {
        var mixer = new Mixer(Rate);
        var sound = mixer.CreateSound(Tone(10f), 1, Rate);
        for (var i = 0; i < Mixer.MaxVoices; i++)
        {
            mixer.Play(sound, new PlayDesc());
            mixer.Mix(new float[128], 64); // the render thread drains as the game plays
        }

        Assert.Throws<InvalidOperationException>(() => mixer.Play(sound, new PlayDesc()));
    }

    private static float[] MixOneBlock(Mixer mixer, int frames)
    {
        var buffer = new float[frames * 2];
        mixer.Mix(buffer, frames);
        return buffer;
    }

    private static float[] Constant(float value)
    {
        var samples = new float[Rate / 10];
        Array.Fill(samples, value);
        return samples;
    }

    private static float[] Tone(float seconds)
    {
        var samples = new float[(int)(seconds * Rate)];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = MathF.Sin(i * MathF.PI * 2f * 440f / Rate) * 0.25f;
        }

        return samples;
    }

    private static void AssertInRange(float value, float low, float high) =>
        Assert.True(value >= low && value <= high, $"expected {value} within [{low}, {high}]");
}
