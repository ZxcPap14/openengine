namespace OpenEngine.Contracts.Input;

/// <summary>Mouse button. Values fit a byte so a full button set is one field.</summary>
public enum MouseButton : byte
{
    /// <summary>Primary button.</summary>
    Left = 0,

    /// <summary>Secondary button.</summary>
    Right = 1,

    /// <summary>Middle button.</summary>
    Middle = 2,

    /// <summary>First extra button.</summary>
    X1 = 3,

    /// <summary>Second extra button.</summary>
    X2 = 4,
}

/// <summary>Gamepad button flags. Values match the XInput button mask, so the backend casts directly.</summary>
[Flags]
public enum GamepadButton : ushort
{
    /// <summary>No button.</summary>
    None = 0,

    /// <summary>D-pad up.</summary>
    DPadUp = 0x0001,

    /// <summary>D-pad down.</summary>
    DPadDown = 0x0002,

    /// <summary>D-pad left.</summary>
    DPadLeft = 0x0004,

    /// <summary>D-pad right.</summary>
    DPadRight = 0x0008,

    /// <summary>Start / menu.</summary>
    Start = 0x0010,

    /// <summary>Back / view.</summary>
    Back = 0x0020,

    /// <summary>Left stick click.</summary>
    LeftStick = 0x0040,

    /// <summary>Right stick click.</summary>
    RightStick = 0x0080,

    /// <summary>Left shoulder.</summary>
    LeftShoulder = 0x0100,

    /// <summary>Right shoulder.</summary>
    RightShoulder = 0x0200,

    /// <summary>Bottom face button.</summary>
    A = 0x1000,

    /// <summary>Right face button.</summary>
    B = 0x2000,

    /// <summary>Left face button.</summary>
    X = 0x4000,

    /// <summary>Top face button.</summary>
    Y = 0x8000,
}
