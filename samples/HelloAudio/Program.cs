using System.Numerics;
using System.Runtime.Versioning;
using OpenEngine.Audio;
using OpenEngine.Contracts.Audio;

[assembly: SupportedOSPlatform("windows")]


// Plays a short sequence that exercises every corner of the audio contract: a plain tone, the
// same tone with its voice volume lowered, a bus turned down, a positional sound heard through
// the listener, and a pause. Run it with speakers on; without an endpoint it prints why.
if (!WasapiAudioDevice.TryCreate(out var device, out var error))
{
    Console.WriteLine($"no audio endpoint: {error?.GetType().Name}: {error?.Message}");
    return;
}

var audio = device!;
using var _ = audio;
var rate = audio.SampleRate;
Console.WriteLine($"device at {rate} Hz");

// One second of each tone, mono at a gentle amplitude.
static float[] Tone(int rate, float hertz)
{
    var samples = new float[rate];
    for (var i = 0; i < samples.Length; i++)
    {
        samples[i] = MathF.Sin(i * MathF.PI * 2f * hertz / rate) * 0.25f;
    }

    return samples;
}

var low = audio.CreateSound(Tone(rate, 330f), 1, rate);
var high = audio.CreateSound(Tone(rate, 660f), 1, rate);

Console.WriteLine("1. plain tone on the sfx bus");
audio.Play(low, new PlayDesc());
Thread.Sleep(1100);

Console.WriteLine("2. the same tone at voice volume 0.4");
audio.Play(low, new PlayDesc { Volume = 0.4f });
Thread.Sleep(1100);

Console.WriteLine("3. music bus turned down to 0.3");
audio.SetBusVolume(AudioBus.Music, 0.3f);
audio.Play(high, new PlayDesc { Bus = AudioBus.Music });
Thread.Sleep(1100);

Console.WriteLine("4. positional tone sliding right, heard through the listener");
audio.ListenerPosition = Vector2.Zero;
var slide = audio.Play(low, new PlayDesc { Position = new Vector2(-240f, 0f) });
for (var step = 0; step < 10; step++)
{
    audio.SetVolume(slide, 1f - step * 0.05f);
    Thread.Sleep(100);
}

Thread.Sleep(200);

Console.WriteLine("5. a paused voice waits, then finishes");
var paused = audio.Play(high, new PlayDesc());
audio.SetPaused(paused, true);
Thread.Sleep(500);
Console.WriteLine($"   while paused IsPlaying = {audio.IsPlaying(paused)}");
audio.SetPaused(paused, false);
Thread.Sleep(1100);
Console.WriteLine($"   after the sound ended IsPlaying = {audio.IsPlaying(paused)}");

Console.WriteLine("done");
