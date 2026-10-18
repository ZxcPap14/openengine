using System.Numerics;
using OpenEngine.Contracts.Graphics;
using Silk.NET.Core.Native;
using Silk.NET.Direct3D11;
using Silk.NET.DXGI;
using SilkD3D11 = Silk.NET.Direct3D11.D3D11;

namespace OpenEngine.Graphics.D3D11;

/// <summary>
/// Direct3D 11 backend. Creates a flip-model swap chain for a native window and clears it;
/// the sprite pipeline is layered on top of the same device.
/// </summary>
public sealed unsafe class D3D11GraphicsDevice : IGraphicsDevice
{
    private const uint SdkVersion = 7;

    private readonly SilkD3D11 _d3d11 = SilkD3D11.GetApi();
    private readonly DXGI _dxgi = DXGI.GetApi();

    private ID3D11Device* _device;
    private ID3D11DeviceContext* _context;
    private IDXGISwapChain1* _swapChain;
    private ID3D11RenderTargetView* _renderTargetView;
    private nint _windowHandle;

    /// <summary>Creates a device for the given window handle.</summary>
    public D3D11GraphicsDevice(nint windowHandle, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        _windowHandle = windowHandle;
        Width = width;
        Height = height;

        CreateDevice();
        CreateSwapChain();
        CreateRenderTarget();
    }

    /// <inheritdoc />
    public int Width { get; private set; }

    /// <inheritdoc />
    public int Height { get; private set; }

    /// <summary>True when the device fell back to the WARP software rasterizer.</summary>
    public bool IsSoftware { get; private set; }

    /// <inheritdoc />
    public void Resize(int width, int height)
    {
        if (width == Width && height == Height)
        {
            return;
        }

        Width = width;
        Height = height;

        ReleaseRenderTarget();
        ThrowIfFailed(_swapChain->ResizeBuffers(0, (uint)width, (uint)height, Format.FormatUnknown, 0), "ResizeBuffers");
        CreateRenderTarget();
    }

    /// <inheritdoc />
    public void BeginFrame(Vector4 clearColor)
    {
        var color = stackalloc float[4] { clearColor.X, clearColor.Y, clearColor.Z, clearColor.W };
        var target = _renderTargetView;
        _context->OMSetRenderTargets(1, &target, null);
        _context->ClearRenderTargetView(_renderTargetView, color);
    }

    /// <inheritdoc />
    public void DrawSprites(ReadOnlySpan<SpriteInstance> sprites, Matrix4x4 viewProjection)
    {
        throw new NotSupportedException("The sprite pipeline is not implemented yet.");
    }

    /// <inheritdoc />
    public void EndFrame() => ThrowIfFailed(_swapChain->Present(1, 0), "Present");

    /// <inheritdoc />
    public void Dispose()
    {
        ReleaseRenderTarget();

        if (_swapChain is not null)
        {
            _swapChain->Release();
            _swapChain = null;
        }

        if (_context is not null)
        {
            _context->Release();
            _context = null;
        }

        if (_device is not null)
        {
            _device->Release();
            _device = null;
        }
    }

    private void CreateDevice()
    {
        D3DFeatureLevel* levels = stackalloc D3DFeatureLevel[2];
        levels[0] = D3DFeatureLevel.Level110;
        levels[1] = D3DFeatureLevel.Level100;

        ID3D11Device* device = null;
        ID3D11DeviceContext* context = null;
        D3DFeatureLevel actual;

        var result = CreateDeviceWith(D3DDriverType.Hardware, levels, &device, &actual, &context);
        if (result < 0)
        {
            IsSoftware = true;
            result = CreateDeviceWith(D3DDriverType.Warp, levels, &device, &actual, &context);
        }

        ThrowIfFailed(result, "D3D11CreateDevice");
        _device = device;
        _context = context;
    }

    private int CreateDeviceWith(
        D3DDriverType driverType,
        D3DFeatureLevel* levels,
        ID3D11Device** device,
        D3DFeatureLevel* actual,
        ID3D11DeviceContext** context) =>
        _d3d11.CreateDevice(null, driverType, 0, 0, levels, 2, SdkVersion, device, actual, context);

    private void CreateSwapChain()
    {
        IDXGIFactory2* factory = null;
        var factoryId = typeof(IDXGIFactory2).GUID;
        ThrowIfFailed(_dxgi.CreateDXGIFactory2(0, ref factoryId, (void**)&factory), "CreateDXGIFactory2");

        var description = new SwapChainDesc1
        {
            Width = (uint)Width,
            Height = (uint)Height,
            Format = Format.FormatB8G8R8A8Unorm,
            Stereo = default,
            SampleDesc = new SampleDesc { Count = 1, Quality = 0 },
            BufferUsage = DXGI.UsageRenderTargetOutput,
            BufferCount = 2,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipDiscard,
            AlphaMode = AlphaMode.Ignore,
            Flags = 0,
        };

        IDXGISwapChain1* swapChain = null;
        try
        {
            ThrowIfFailed(
                factory->CreateSwapChainForHwnd(
                    (IUnknown*)(void*)_device,
                    _windowHandle,
                    &description,
                    null,
                    null,
                    &swapChain),
                "CreateSwapChainForHwnd");

            _swapChain = swapChain;
        }
        finally
        {
            factory->Release();
        }
    }

    private void CreateRenderTarget()
    {
        ID3D11Texture2D* backBuffer = null;
        var textureId = typeof(ID3D11Texture2D).GUID;
        ThrowIfFailed(_swapChain->GetBuffer(0, ref textureId, (void**)&backBuffer), "GetBuffer");

        try
        {
            ID3D11RenderTargetView* view = null;
            ThrowIfFailed(
                _device->CreateRenderTargetView((ID3D11Resource*)(void*)backBuffer, null, &view),
                "CreateRenderTargetView");

            _renderTargetView = view;
        }
        finally
        {
            backBuffer->Release();
        }
    }

    private void ReleaseRenderTarget()
    {
        if (_renderTargetView is not null)
        {
            _renderTargetView->Release();
            _renderTargetView = null;
        }
    }

    private static void ThrowIfFailed(int result, string operation)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"{operation} failed with HRESULT 0x{result:X8}.");
        }
    }
}
