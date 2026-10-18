namespace OpenEngine.Core.Animation;

/// <summary>
/// Plays one <see cref="AnimationClip"/> at a time and exposes the current tile index.
/// </summary>
/// <remarks>
/// The animator owns time, not drawing: it returns a tile index and the renderer asks the atlas
/// for the rectangle. Advancing by zero keeps the state, which makes pausing and fixed steps
/// behave the same as a normal frame.
/// </remarks>
public sealed class SpriteAnimator
{
    private readonly Dictionary<string, AnimationClip> _clips = new(StringComparer.Ordinal);

    private AnimationClip? _clip;
    private float _time;

    /// <summary>Registers a clip by name.</summary>
    /// <param name="clip">Clip to register.</param>
    public SpriteAnimator Add(AnimationClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);

        if (!_clips.TryAdd(clip.Name, clip))
        {
            throw new InvalidOperationException($"A clip named '{clip.Name}' is already registered.");
        }

        return this;
    }

    /// <summary>Name of the current clip, or null when nothing was played yet.</summary>
    public string? CurrentClip => _clip?.Name;

    /// <summary>True while playback has not stopped.</summary>
    public bool IsPlaying { get; private set; }

    /// <summary>Current tile index, or -1 when no clip is playing.</summary>
    public int CurrentTile => _clip is null ? -1 : _clip.FrameAt(_time);

    /// <summary>Seconds spent in the current clip.</summary>
    public float Time => _time;

    /// <summary>Starts a clip from its first frame.</summary>
    /// <param name="name">Registered clip name.</param>
    /// <param name="restart">True to restart the clip if it is already current and playing.</param>
    public void Play(string name, bool restart = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        if (!_clips.TryGetValue(name, out var clip))
        {
            throw new InvalidOperationException($"No clip named '{name}'. Registered: {string.Join(", ", _clips.Keys)}.");
        }

        if (!restart && ReferenceEquals(clip, _clip) && IsPlaying)
        {
            return;
        }

        _clip = clip;
        _time = 0f;
        IsPlaying = true;
    }

    /// <summary>Stops playback and keeps the current frame.</summary>
    public void Stop() => IsPlaying = false;

    /// <summary>Advances the current clip by a delta in seconds.</summary>
    public void Advance(float delta)
    {
        if (delta < 0f || float.IsNaN(delta) || float.IsInfinity(delta))
        {
            throw new ArgumentOutOfRangeException(nameof(delta), delta, "Delta must be finite and non-negative.");
        }

        if (_clip is null || !IsPlaying)
        {
            return;
        }

        _time += delta;

        if (!_clip.Loop && _time >= _clip.Duration)
        {
            _time = _clip.Duration;
            IsPlaying = false;
        }
    }
}
