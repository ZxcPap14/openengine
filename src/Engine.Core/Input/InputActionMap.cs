using OpenEngine.Contracts.Input;

namespace OpenEngine.Core.Input;

/// <summary>Stick or trigger axis read as an analog source for an action.</summary>
public enum StickAxis : byte
{
    /// <summary>No stick source.</summary>
    None = 0,

    /// <summary>Left stick, horizontal.</summary>
    LeftStickX,

    /// <summary>Left stick, vertical.</summary>
    LeftStickY,

    /// <summary>Right stick, horizontal.</summary>
    RightStickX,

    /// <summary>Right stick, vertical.</summary>
    RightStickY,

    /// <summary>Left trigger, <c>0..1</c>.</summary>
    LeftTrigger,

    /// <summary>Right trigger, <c>0..1</c>.</summary>
    RightTrigger,
}

/// <summary>
/// Named input actions bound to raw sources: the game asks for <c>"Jump"</c> and <c>"Move"</c>
/// instead of reading keys, and the binding is data that can change at any time.
/// </summary>
/// <remarks>
/// A digital action is down when any of its sources is down. An axis action sums its digital
/// pairs (<c>-1/+1</c> per pair) with its analog stick or trigger and clamps to <c>[-1, 1]</c>.
/// Gamepad sources match any connected pad; a stick is read from the first connected pad.
/// Bindings are built in code and can be rebound at any time; the change applies from the next
/// <see cref="InputActions.Update"/>.
/// </remarks>
public sealed class InputActionMap
{
    internal sealed class Definition
    {
        internal string Name = string.Empty;
        internal readonly List<Key> Keys = new();
        internal readonly List<MouseButton> MouseButtons = new();
        internal readonly List<GamepadButton> GamepadButtons = new();
        internal readonly List<(Key Negative, Key Positive)> KeyPairs = new();
        internal StickAxis Stick = StickAxis.None;

        internal bool HasAxisSources => KeyPairs.Count > 0 || Stick != StickAxis.None;
    }

    private readonly List<Definition> _actions = new();
    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);

    /// <summary>Number of actions in the map.</summary>
    public int Count => _actions.Count;

    /// <summary>Adds a digital or axis action with no sources yet; bind them on the returned handle.</summary>
    /// <param name="name">Action name, unique in the map and matched exactly.</param>
    public ActionBinding Add(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (_index.ContainsKey(name))
        {
            throw new ArgumentException($"Action '{name}' is already bound.", nameof(name));
        }

        var definition = new Definition { Name = name };
        _index.Add(name, _actions.Count);
        _actions.Add(definition);
        return new ActionBinding(this, _actions.Count - 1);
    }

    /// <summary>Clears the sources of an existing action and returns a handle to bind new ones.</summary>
    /// <remarks>Rebinding is the remapping story for now: it is a method call, not a data file.</remarks>
    public ActionBinding Rebind(string name)
    {
        var definition = _actions[IndexOf(name)];
        definition.Keys.Clear();
        definition.MouseButtons.Clear();
        definition.GamepadButtons.Clear();
        definition.KeyPairs.Clear();
        definition.Stick = StickAxis.None;
        return new ActionBinding(this, _index[name]);
    }

    /// <summary>Index of the named action; throws when the name was never added.</summary>
    public int IndexOf(string name)
    {
        if (!_index.TryGetValue(name, out var index))
        {
            throw new ArgumentException($"Unknown input action '{name}'.", nameof(name));
        }

        return index;
    }

    internal Definition At(int index) => _actions[index];
}

/// <summary>Fluent handle for binding raw sources to one action of an <see cref="InputActionMap"/>.</summary>
public sealed class ActionBinding
{
    private readonly InputActionMap _map;
    private readonly int _index;

    internal ActionBinding(InputActionMap map, int index)
    {
        _map = map;
        _index = index;
    }

    /// <summary>Binds a keyboard key as a digital source.</summary>
    public ActionBinding Bind(Key key)
    {
        _map.At(_index).Keys.Add(key);
        return this;
    }

    /// <summary>Binds a mouse button as a digital source.</summary>
    public ActionBinding Bind(MouseButton button)
    {
        _map.At(_index).MouseButtons.Add(button);
        return this;
    }

    /// <summary>Binds a gamepad button as a digital source; any connected pad can trigger it.</summary>
    public ActionBinding Bind(GamepadButton button)
    {
        _map.At(_index).GamepadButtons.Add(button);
        return this;
    }

    /// <summary>Binds a pair of keys as an axis source: negative while the first is down, positive while the second is.</summary>
    public ActionBinding BindAxis(Key negative, Key positive)
    {
        if (negative == positive)
        {
            throw new ArgumentException("Axis keys must be different.");
        }

        _map.At(_index).KeyPairs.Add((negative, positive));
        return this;
    }

    /// <summary>Binds a stick or trigger as an analog axis source.</summary>
    public ActionBinding BindStick(StickAxis axis)
    {
        if (axis == StickAxis.None)
        {
            throw new ArgumentException("Stick axis must not be None.", nameof(axis));
        }

        _map.At(_index).Stick = axis;
        return this;
    }
}
