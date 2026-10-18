namespace OpenEngine.Core.Animation;

/// <summary>
/// One animation: tile indices and playback speed.
/// </summary>
/// <remarks>
/// Frames are tile indices, not texture rectangles: the clip knows nothing about the atlas, and
/// the renderer asks the tilemap for the rectangle. That keeps animation data reusable across
/// atlases and makes the clip easy to store in a scene.
/// </remarks>
public sealed class AnimationClip
{
    private readonly int[] _frames;

    /// <summary>Creates a clip.</summary>
    /// <param name="name">Name used by <see cref="SpriteAnimator.Play"/>; unique inside an animator.</param>
    /// <param name="frames">Tile indices in playback order.</param>
    /// <param name="framesPerSecond">Playback speed; must be positive.</param>
    /// <param name="loop">True to repeat, false to stop on the last frame.</param>
    public AnimationClip(string name, int[] frames, float framesPerSecond, bool loop = true)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(frames);

        if (frames.Length == 0)
        {
            throw new ArgumentException("A clip needs at least one frame.", nameof(frames));
        }

        if (framesPerSecond <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(framesPerSecond), framesPerSecond, "Speed must be positive.");
        }

        Name = name;
        _frames = [.. frames];
        FramesPerSecond = framesPerSecond;
        Loop = loop;
    }

    /// <summary>Name used to play the clip.</summary>
    public string Name { get; }

    /// <summary>Tile indices in playback order.</summary>
    public ReadOnlySpan<int> Frames => _frames;

    /// <summary>Playback speed.</summary>
    public float FramesPerSecond { get; }

    /// <summary>True when playback repeats.</summary>
    public bool Loop { get; }

    /// <summary>Length of one pass in seconds.</summary>
    public float Duration => _frames.Length / FramesPerSecond;

    /// <summary>Frame index at a point in time.</summary>
    public int FrameAt(float time)
    {
        if (time <= 0f)
        {
            return _frames[0];
        }

        var step = (int)(time * FramesPerSecond);
        if (step >= _frames.Length)
        {
            return _frames[Loop ? step % _frames.Length : _frames.Length - 1];
        }

        return _frames[step];
    }
}
