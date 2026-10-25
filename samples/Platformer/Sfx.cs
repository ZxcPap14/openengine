using OpenEngine.Contracts.Audio;

namespace Platformer;

/// <summary>
/// Procedural sound effects: every sound is synthesised into a float buffer once at startup and
/// played on the Sfx bus. No audio files exist yet, and none are needed for a beep vocabulary.
/// </summary>
internal sealed class Sfx
{
    private readonly IAudioDevice _audio;
    private readonly SoundHandle _jump;
    private readonly SoundHandle _coin;
    private readonly SoundHandle _death;
    private readonly SoundHandle _victory;

    public Sfx(IAudioDevice audio)
    {
        _audio = audio;
        var rate = audio.SampleRate;
        _jump = audio.CreateSound(Sweep(rate, 220f, 660f, 0.18f, 0.5f), 1, rate);
        _coin = audio.CreateSound(DoubleTone(rate, 880f, 1318f, 0.08f, 0.4f), 1, rate);
        _death = audio.CreateSound(NoiseDecay(rate, 0.4f, 0.5f), 1, rate);
        _victory = audio.CreateSound(Arpeggio(rate, [523f, 659f, 784f, 1046f], 0.12f, 0.4f), 1, rate);
    }

    public void Jump() => _audio.Play(_jump, new PlayDesc { Bus = AudioBus.Sfx, Volume = 0.7f });

    public void Coin() => _audio.Play(_coin, new PlayDesc { Bus = AudioBus.Sfx, Volume = 0.7f });

    public void Death() => _audio.Play(_death, new PlayDesc { Bus = AudioBus.Sfx, Volume = 0.8f });

    public void Victory() => _audio.Play(_victory, new PlayDesc { Bus = AudioBus.Sfx, Volume = 0.8f });

    private static float[] Sweep(int rate, float from, float to, float seconds, float volume)
    {
        var samples = new float[(int)(rate * seconds)];
        var phase = 0f;
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / (float)samples.Length;
            phase += 2f * System.MathF.PI * (from + ((to - from) * t)) / rate;
            samples[i] = System.MathF.Sin(phase) * volume * (1f - t);
        }

        return samples;
    }

    private static float[] DoubleTone(int rate, float first, float second, float noteSeconds, float volume)
    {
        var samples = new float[(int)(rate * noteSeconds * 2)];
        WriteNote(samples, 0, (int)(rate * noteSeconds), rate, first, volume);
        WriteNote(samples, (int)(rate * noteSeconds), (int)(rate * noteSeconds), rate, second, volume);
        return samples;
    }

    private static float[] Arpeggio(int rate, float[] notes, float noteSeconds, float volume)
    {
        var noteLength = (int)(rate * noteSeconds);
        var samples = new float[noteLength * notes.Length];
        for (var i = 0; i < notes.Length; i++)
        {
            WriteNote(samples, i * noteLength, noteLength, rate, notes[i], volume);
        }

        return samples;
    }

    private static void WriteNote(float[] samples, int offset, int length, int rate, float hertz, float volume)
    {
        for (var i = 0; i < length; i++)
        {
            var t = i / (float)length;
            samples[offset + i] = System.MathF.Sin(2f * System.MathF.PI * hertz * i / rate) * volume * (1f - (t * t));
        }
    }

    private static float[] NoiseDecay(int rate, float seconds, float volume)
    {
        var samples = new float[(int)(rate * seconds)];
        var state = 0x9E3779B9u;
        for (var i = 0; i < samples.Length; i++)
        {
            var t = i / (float)samples.Length;
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            var noise = ((state & 0xFFFF) / 32768f) - 1f;
            samples[i] = noise * volume * ((1f - t) * (1f - t));
        }

        return samples;
    }
}
