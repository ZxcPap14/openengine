using System.Numerics;
using OpenEngine.Contracts.Audio;

namespace OpenEngine.Audio;

/// <summary>
/// The whole audio logic without a device: voices, buses, panning, resampling and the command
/// queue from the main thread. Both the null device and the WASAPI backend drive the same mixer,
/// so the two implementations cannot drift apart on semantics or validation.
/// </summary>
/// <remarks>
/// <para>
/// Thread protocol: the main thread allocates a voice slot, fills it and publishes it by
/// queueing the play command; the mixing thread owns every slot from that point until it frees
/// the voice by pushing the slot back onto a CAS free list. Commands reach the mixer through a
/// <see cref="CommandRing"/>; <see cref="Mix"/> drains the ring first, which is also the
/// synchronous path tests use. Nothing allocates on the mix path.
/// </para>
/// <para>
/// Sound identifiers are never reused: a destroyed sound leaves its id retired, so a stale
/// sound handle can only fail loudly. Voice slots are reused, protected by generations.
/// </para>
/// </remarks>
internal sealed class Mixer
{
    private const float PanWidth = 240f;
    private const float RefDistance = 240f;

    private readonly int _outputRate;
    private readonly CommandRing _ring = new();
    private readonly float[] _busVolumes = [1f, 1f, 1f, 1f];
    private readonly VoiceState[] _voices = new VoiceState[MaxVoices];
    private readonly int[] _nextFree = new int[MaxVoices];
    private int _freeHead;
    private SoundData[] _sounds = new SoundData[16];
    private int _soundCount;
    private Vector2 _listener;

    private static readonly CommandRing.ActionRef ApplyCommand = Apply;

    /// <summary>Maximum simultaneous voices; a play beyond this fails loudly.</summary>
    internal const int MaxVoices = 256;

    /// <summary>Creates a mixer producing at the output rate.</summary>
    /// <param name="outputRate">Sample rate of the buffers given to <see cref="Mix"/>.</param>
    public Mixer(int outputRate)
    {
        _outputRate = outputRate;
        for (var slot = 0; slot < MaxVoices - 1; slot++)
        {
            _nextFree[slot] = slot + 1;
        }

        _nextFree[MaxVoices - 1] = -1;
    }

    /// <summary>Sample rate of the buffers given to <see cref="Mix"/>.</summary>
    public int SampleRate => _outputRate;

    /// <summary>Commands queued but not yet drained by a mix.</summary>
    public int QueuedCommands => _ring.Count;

    /// <summary>Commands dropped because the queue was full.</summary>
    public long DroppedCommands => _ring.Dropped;

    /// <summary>Sounds created so far; ids are never reused.</summary>
    public int SoundCount => _soundCount;

    /// <summary>Creates a sound from interleaved float PCM.</summary>
    /// <param name="samples">Interleaved data in [-1, 1].</param>
    /// <param name="channels">1 for mono, 2 for stereo.</param>
    /// <param name="sampleRate">Sample rate of the data, in hertz.</param>
    /// <returns>The new handle.</returns>
    public SoundHandle CreateSound(ReadOnlySpan<float> samples, int channels, int sampleRate)
    {
        if (samples.IsEmpty)
        {
            throw new ArgumentException("Sound data must not be empty.", nameof(samples));
        }

        if (channels is not (1 or 2))
        {
            throw new ArgumentException("Sounds are mono or stereo.", nameof(channels));
        }

        if (sampleRate <= 0)
        {
            throw new ArgumentException("The sample rate must be positive.", nameof(sampleRate));
        }

        if (_soundCount == _sounds.Length)
        {
            Array.Resize(ref _sounds, _sounds.Length * 2);
        }

        var index = _soundCount++;
        _sounds[index] = new SoundData(samples.ToArray(), channels, sampleRate);
        return new SoundHandle(index);
    }

    /// <summary>Destroys a sound; voices still playing it end.</summary>
    /// <param name="sound">Handle returned by <see cref="CreateSound"/>.</param>
    public void DestroySound(SoundHandle sound)
    {
        if (!sound.IsValid || sound.Id >= _soundCount || !_sounds[sound.Id].Alive)
        {
            throw new InvalidOperationException($"{sound} is not a sound of this mixer.");
        }

        _sounds[sound.Id].Alive = false;
    }

    /// <summary>Starts a new voice playing the sound.</summary>
    /// <param name="sound">Handle returned by <see cref="CreateSound"/>.</param>
    /// <param name="desc">How the voice plays.</param>
    /// <returns>The new voice handle.</returns>
    public VoiceHandle Play(SoundHandle sound, in PlayDesc desc)
    {
        if (!sound.IsValid || sound.Id >= _soundCount || !_sounds[sound.Id].Alive)
        {
            throw new InvalidOperationException($"{sound} is not a sound of this mixer.");
        }

        Validate(in desc);

        var slot = PopFreeSlot();
        if (slot < 0)
        {
            throw new InvalidOperationException($"No free voice slot: the mixer holds at most {MaxVoices}.");
        }

        ref var voice = ref _voices[slot];
        voice.Sound = sound.Id;
        voice.Bus = desc.Bus;
        voice.Volume = desc.Volume;
        voice.Pitch = desc.Pitch;
        voice.Position = desc.Position ?? Vector2.Zero;
        voice.HasPosition = desc.Position.HasValue;
        voice.Loop = desc.Loop;
        voice.Paused = false;
        voice.Cursor = 0f;
        voice.Active = true;

        // The voice is live the moment Play returns; the queued command is what publishes the
        // slot writes to the mixing thread, not what creates the voice.
        var handle = new VoiceHandle(slot, (int)voice.Generation);
        if (!_ring.TryEnqueue(new Command { Kind = CommandKind.Play, Voice = handle }))
        {
            // The command did not fit; the slot was never seen by the mixing thread, so it can
            // return to the free list unchanged.
            PushFreeSlot(slot);
            throw new InvalidOperationException("The audio command queue is full.");
        }

        return handle;
    }

    /// <summary>Stops a voice; ended and stale handles are ignored.</summary>
    /// <param name="voice">Handle returned by <see cref="Play"/>.</param>
    public void Stop(VoiceHandle voice)
    {
        if (voice.IsValid)
        {
            _ring.TryEnqueue(new Command { Kind = CommandKind.Stop, Voice = voice });
        }
    }

    /// <summary>Pauses or resumes a voice; ended and stale handles are ignored.</summary>
    /// <param name="voice">Handle returned by <see cref="Play"/>.</param>
    /// <param name="paused">True to pause, false to resume.</param>
    public void SetPaused(VoiceHandle voice, bool paused)
    {
        if (voice.IsValid)
        {
            _ring.TryEnqueue(new Command { Kind = CommandKind.Paused, Voice = voice, Flag = paused });
        }
    }

    /// <summary>Sets the voice volume on top of its bus; ended and stale handles are ignored.</summary>
    /// <param name="voice">Handle returned by <see cref="Play"/>.</param>
    /// <param name="volume">New volume.</param>
    public void SetVolume(VoiceHandle voice, float volume)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(volume);
        if (!float.IsFinite(volume))
        {
            throw new ArgumentOutOfRangeException(nameof(volume), volume, "The volume must be finite.");
        }

        if (voice.IsValid)
        {
            _ring.TryEnqueue(new Command { Kind = CommandKind.VoiceVolume, Voice = voice, Amount = volume });
        }
    }

    /// <summary>True while the voice is audible; false once it ended, was stopped or is stale.</summary>
    /// <param name="voice">Handle returned by <see cref="Play"/>.</param>
    /// <returns>Liveness.</returns>
    public bool IsPlaying(VoiceHandle voice)
    {
        if (!voice.IsValid || voice.Id >= MaxVoices)
        {
            return false;
        }

        ref var slot = ref _voices[voice.Id];
        return slot.Active
            && (int)slot.Generation == voice.Generation
            && _sounds[slot.Sound].Alive;
    }

    /// <summary>Sets the volume of a bus.</summary>
    /// <param name="bus">The bus.</param>
    /// <param name="volume">New volume; 1 means untouched.</param>
    public void SetBusVolume(AudioBus bus, float volume)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(volume);
        if (!float.IsFinite(volume))
        {
            throw new ArgumentOutOfRangeException(nameof(volume), volume, "The volume must be finite.");
        }

        _ring.TryEnqueue(new Command { Kind = CommandKind.BusVolume, Bus = bus, Amount = volume });
    }

    /// <summary>
    /// World position sounds are heard from. The direct write is what a synchronous caller (the
    /// null device, tests) reads back; the queued command re-asserts the value on the mixing
    /// thread, which keeps the protocol single-writer there.
    /// </summary>
    public Vector2 ListenerPosition
    {
        get => _listener;
        set
        {
            _listener = value;
            _ring.TryEnqueue(new Command { Kind = CommandKind.Listener, Position = value });
        }
    }

    /// <summary>
    /// Mixes <paramref name="frameCount"/> stereo frames into the buffer after draining the
    /// command queue. Called by the mixing thread of a device; tests call it directly.
    /// </summary>
    /// <param name="buffer">Interleaved float stereo output.</param>
    /// <param name="frameCount">Frames to produce.</param>
    public void Mix(float[] buffer, int frameCount)
    {
        if (buffer.Length < frameCount * 2)
        {
            throw new ArgumentException("The buffer is smaller than the frame count.", nameof(buffer));
        }

        _ring.Drain(ApplyCommand, this);

        Array.Clear(buffer, 0, frameCount * 2);
        var listener = _listener;
        var masterVolume = _busVolumes[(int)AudioBus.Master];
        for (var slot = 0; slot < MaxVoices; slot++)
        {
            ref var voice = ref _voices[slot];
            if (!voice.Active || voice.Paused)
            {
                continue;
            }

            var sounds = Volatile.Read(ref _sounds);
            ref var sound = ref sounds[voice.Sound];
            if (!sound.Alive)
            {
                EndVoice(slot);
                continue;
            }

            var samples = sound.Samples;
            var length = samples.Length;
            var channelCount = sound.Channels;
            var speed = voice.Pitch * sound.SampleRate / _outputRate;

            var gain = voice.Volume * masterVolume * _busVolumes[(int)voice.Bus];
            var leftEar = 1f;
            var rightEar = 1f;
            if (voice.HasPosition)
            {
                var offset = voice.Position - listener;
                var distance = offset.Length();
                gain *= RefDistance / (RefDistance + distance);

                // Equal-power pan from the horizontal offset only; stereo sounds keep their own
                // image and get the distance attenuation without the pan.
                var pan = System.Math.Clamp(offset.X / PanWidth, -1f, 1f);
                var angle = (pan + 1f) * (MathF.PI / 4f);
                leftEar = MathF.Cos(angle);
                rightEar = MathF.Sin(angle);
            }

            var cursor = voice.Cursor;
            var frame = 0;
            while (frame < frameCount)
            {
                var index = (int)cursor;
                if (index >= length)
                {
                    if (voice.Loop)
                    {
                        cursor -= length;
                        index = 0;
                    }
                    else
                    {
                        EndVoice(slot);
                        voice = ref _voices[slot];
                        break;
                    }
                }

                var next = index + 1;
                var fraction = cursor - index;
                if (next >= length)
                {
                    next = voice.Loop ? next - length : length - 1;
                }

                var left = 0f;
                var right = 0f;
                if (channelCount == 1)
                {
                    var value = samples[index] + ((samples[next] - samples[index]) * fraction);
                    left = value * gain * leftEar;
                    right = value * gain * rightEar;
                }
                else
                {
                    var sourceL = index * 2;
                    left = (samples[sourceL] + ((samples[next * 2] - samples[sourceL]) * fraction)) * gain;
                    right = (samples[sourceL + 1] + ((samples[next * 2 + 1] - samples[sourceL + 1]) * fraction)) * gain;
                }

                buffer[frame * 2] += left;
                buffer[(frame * 2) + 1] += right;
                cursor += speed;
                frame++;
            }

            if (voice.Active)
            {
                voice.Cursor = cursor;
            }
        }
    }

    private static void Apply(Mixer mixer, ref Command command)
    {
        switch (command.Kind)
        {
            case CommandKind.Play:
                // The slot was filled by the main thread before this command was published; a
                // generation mismatch means the handle died before its command was drained.
                ref var play = ref mixer._voices[command.Voice.Id];
                if ((int)play.Generation != command.Voice.Generation)
                {
                    play.Active = false;
                    mixer.PushFreeSlot(command.Voice.Id);
                }

                break;

            case CommandKind.Stop:
                EndIfCurrent(mixer, command.Voice);
                break;

            case CommandKind.Paused:
                if (IsCurrent(mixer, command.Voice))
                {
                    mixer._voices[command.Voice.Id].Paused = command.Flag;
                }

                break;

            case CommandKind.VoiceVolume:
                if (IsCurrent(mixer, command.Voice))
                {
                    mixer._voices[command.Voice.Id].Volume = command.Amount;
                }

                break;

            case CommandKind.BusVolume:
                mixer._busVolumes[(int)command.Bus] = command.Amount;
                break;

            case CommandKind.Listener:
                mixer._listener = command.Position;
                break;
        }
    }

    private static bool IsCurrent(Mixer mixer, VoiceHandle voice)
    {
        ref var slot = ref mixer._voices[voice.Id];
        return slot.Active && (int)slot.Generation == voice.Generation;
    }

    private static void EndIfCurrent(Mixer mixer, VoiceHandle voice)
    {
        if (IsCurrent(mixer, voice))
        {
            EndVoice(mixer, voice.Id);
        }
    }

    /// <summary>Deactivates a voice and returns its slot to the free list for reuse.</summary>
    private static void EndVoice(Mixer mixer, int slot)
    {
        mixer._voices[slot].Active = false;
        mixer._voices[slot].Generation++;
        mixer.PushFreeSlot(slot);
    }

    private void EndVoice(int slot) => EndVoice(this, slot);

    private static void Validate(in PlayDesc desc)
    {
        if (desc.Volume < 0f || !float.IsFinite(desc.Volume))
        {
            throw new ArgumentException("The volume must be finite and not negative.", nameof(desc));
        }

        if (desc.Pitch < 0.25f || desc.Pitch > 4f)
        {
            throw new ArgumentException("The pitch must be within [0.25, 4].", nameof(desc));
        }
    }

    private int PopFreeSlot()
    {
        while (true)
        {
            var head = Volatile.Read(ref _freeHead);
            if (head < 0)
            {
                return -1;
            }

            var next = _nextFree[head];
            if (Interlocked.CompareExchange(ref _freeHead, next, head) == head)
            {
                return head;
            }
        }
    }

    private void PushFreeSlot(int slot)
    {
        while (true)
        {
            var head = Volatile.Read(ref _freeHead);
            _nextFree[slot] = head;
            if (Interlocked.CompareExchange(ref _freeHead, slot, head) == head)
            {
                return;
            }
        }
    }

    private struct SoundData
    {
        public readonly float[] Samples;
        public readonly int Channels;
        public readonly int SampleRate;
        public bool Alive;

        public SoundData(float[] samples, int channels, int sampleRate)
        {
            Samples = samples;
            Channels = channels;
            SampleRate = sampleRate;
            Alive = true;
        }
    }

    private struct VoiceState
    {
        public uint Generation;
        public bool Active;
        public bool Paused;
        public bool Loop;
        public bool HasPosition;
        public int Sound;
        public AudioBus Bus;
        public float Volume;
        public float Pitch;
        public float Cursor;
        public Vector2 Position;
    }
}
