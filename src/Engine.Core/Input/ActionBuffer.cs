namespace OpenEngine.Core.Input;

/// <summary>
/// Records action presses with the game time and lets gameplay spend them within a window:
/// a jump pressed slightly before the character lands still fires on landing.
/// </summary>
/// <remarks>
/// Call <see cref="Update"/> once per frame with the same clock the consuming system uses, then
/// <see cref="TryConsume(string, double, float)"/> at the moment the action can actually act. A press is remembered once,
/// one consumption spends it, and a press older than the window is dropped. The buffer never
/// allocates after construction.
/// </remarks>
public sealed class ActionBuffer
{
    private readonly InputActions _actions;
    private readonly double[] _pressTime;
    private readonly bool[] _pending;

    /// <summary>Creates a buffer sized to the evaluator's action set.</summary>
    public ActionBuffer(InputActions actions)
    {
        _actions = actions;
        _pressTime = new double[actions.Count];
        _pending = new bool[actions.Count];
    }

    /// <summary>Records the presses of this frame at the given game time; call once per frame.</summary>
    public void Update(double elapsed)
    {
        for (var i = 0; i < _actions.Count; i++)
        {
            if (_actions.WasPressed(i))
            {
                _pressTime[i] = elapsed;
                _pending[i] = true;
            }
        }
    }

    /// <summary>Spends the named action's buffered press if it is within <paramref name="window"/> seconds old.</summary>
    public bool TryConsume(string action, double elapsed, float window) => TryConsume(_actions.IndexOf(action), elapsed, window);

    /// <summary>Spends the action's buffered press if it is within <paramref name="window"/> seconds old.</summary>
    public bool TryConsume(int index, double elapsed, float window)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(window);
        if (!_pending[index])
        {
            return false;
        }

        _pending[index] = false;
        if (elapsed - _pressTime[index] > window)
        {
            return false;
        }

        return true;
    }
}
