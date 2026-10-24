using System.Diagnostics;
using System.Numerics;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Contracts.Input;
using OpenEngine.Graphics;
using OpenEngine.Graphics.D3D11;
using OpenEngine.Platform.Windows;
using OpenEngine.UI;

using var window = new Win32Window("Open Engine — UI", 1280, 720);
using var device = new D3D11GraphicsDevice(window.Handle, window.Width, window.Height);

var ui = new UiContext(device.WhiteTexture);
var uiSprites = new SpriteInstance[256];
var worldSprites = new SpriteInstance[1];

var backgrounds = new Vector4[]
{
    new(0.05f, 0.06f, 0.10f, 1f),
    new(0.04f, 0.10f, 0.06f, 1f),
    new(0.09f, 0.05f, 0.12f, 1f),
};
var backgroundIndex = 0;
var square = new Vector2(640, 360);
var panelWidth = 280f;
var animated = true;
var clock = Stopwatch.StartNew();

Console.WriteLine("Drag the square outside panels; widgets on the right control the scene. Esc: quit");

while (window.IsOpen)
{
    window.PollEvents();
    if (!window.IsOpen)
    {
        break;
    }

    window.Input.Update();
    var mouse = window.Input.Mouse;
    var seconds = (float)clock.Elapsed.TotalSeconds;

    if (window.Width > 0 && window.Height > 0 && (window.Width != device.Width || window.Height != device.Height))
    {
        device.Resize(window.Width, window.Height);
    }

    // UI first: the widgets of this frame decide whether the world sees the mouse at all.
    ui.Begin(mouse, window.Width, window.Height);
    var panel = UiRect.Anchor(UiAnchor.TopRight, window.Width, window.Height, (int)panelWidth, 240, 12);
    ui.Rect(panel, new Vector4(0.12f, 0.14f, 0.20f, 1f));
    if (ui.Button("background", panel.Inset(12) with { Height = 32 }, new Vector4(0.9f, 0.55f, 0.2f, 1f)))
    {
        backgroundIndex = (backgroundIndex + 1) % backgrounds.Length;
    }

    if (ui.Button("quit", NextRow(panel, 52, 32), new Vector4(0.75f, 0.25f, 0.2f, 1f)))
    {
        break;
    }

    ui.Checkbox("animate", NextRow(panel, 92, 24), ref animated, Vector4.One, new Vector4(0.3f, 0.75f, 0.35f, 1f));
    ui.Slider("panel width", NextRow(panel, 128, 20), ref panelWidth, 200f, 460f, new Vector4(0.3f, 0.5f, 0.9f, 1f));

    // The world: a square that follows the mouse while it is held, unless the UI took the click.
    if (!ui.IsMouseOverUi && mouse.IsDown(MouseButton.Left))
    {
        square = mouse.Position;
    }

    worldSprites[0] = new SpriteInstance(
        square - new Vector2(32, 32),
        new Vector2(64, 64),
        new Vector4(0f, 0f, 1f, 1f),
        device.WhiteTexture,
        color: new Vector4(0.95f, 0.85f, 0.3f, 1f));

    var projection = new Camera2D
    {
        Position = new Vector2(window.Width / 2f, window.Height / 2f),
        Zoom = 1f,
        PixelSnap = false,
    }.CreateViewProjection(window.Width, window.Height);

    device.BeginFrame(backgrounds[backgroundIndex]);
    device.DrawSprites(worldSprites, projection);
    var written = ui.End(uiSprites);
    device.DrawSprites(uiSprites.AsSpan(0, written), projection);
    device.EndFrame();
}

static UiRect NextRow(UiRect panel, int y, int height) => new(panel.X + 12, panel.Y + y, panel.Width - 24, height);
