using System.Numerics;
using System.Runtime.InteropServices;
using OpenEngine.Contracts.Graphics;
using OpenEngine.Graphics;
using Silk.NET.Core.Native;
using Silk.NET.Direct3D11;
using Silk.NET.DXGI;
using SilkD3D11 = Silk.NET.Direct3D11.D3D11;

namespace OpenEngine.Graphics.D3D11;

/// <summary>
/// Direct3D 11 backend: flip-model swap chain, sprite pipeline with dynamic buffers and one
/// draw call per texture batch.
/// </summary>
public sealed unsafe class D3D11GraphicsDevice : IGraphicsDevice
{
    private const uint SdkVersion = 7;
    private const int SpriteStride = 32;
    private const int InitialSpriteCapacity = 1024;
    private const int BufferRingSize = 3;

    private static readonly nint PositionSemantic = Marshal.StringToHGlobalAnsi("POSITION");
    private static readonly nint UvSemantic = Marshal.StringToHGlobalAnsi("TEXCOORD");
    private static readonly nint ColorSemantic = Marshal.StringToHGlobalAnsi("COLOR");

    private readonly SilkD3D11 _d3d11 = SilkD3D11.GetApi();
    private readonly DXGI _dxgi = DXGI.GetApi();
    private readonly SpriteBatcher _batcher = new();
    private readonly Dictionary<int, nint> _textures = [];

    private ID3D11Device* _device;
    private ID3D11DeviceContext* _context;
    private IDXGISwapChain1* _swapChain;
    private ID3D11RenderTargetView* _renderTargetView;
    private ID3D11RenderTargetView* _backBufferView;
    private readonly Dictionary<int, nint> _renderTargets = [];
    private ID3D11VertexShader* _vertexShader;
    private ID3D11PixelShader* _pixelShader;
    private ID3D11PixelShader* _textPixelShader;
    private ID3D11InputLayout* _inputLayout;
    private ID3D11Buffer* _cameraBuffer;
    private readonly nint[] _vertexBuffers = new nint[3];
    private readonly nint[] _indexBuffers = new nint[3];
    private int _bufferIndex;
    private ID3D11SamplerState* _samplerLinear;
    private ID3D11SamplerState* _samplerPoint;
    private TextureFilter _filter = TextureFilter.Linear;
    private ID3D11BlendState* _blendState;
    private ID3D11Texture2D* _offscreenTexture;
    private ID3D11Texture2D* _stagingTexture;
    private nint _windowHandle;
    private bool _headless;

    private SpriteVertex[] _vertices = new SpriteVertex[InitialSpriteCapacity * 4];
    private ushort[] _indices = new ushort[InitialSpriteCapacity * 6];
    private int _vertexCapacity;
    private int _indexCapacity;
    private int _nextTextureId = 1;

    /// <summary>Creates a device for the given window handle. A zero handle creates a headless device.</summary>
    public D3D11GraphicsDevice(nint windowHandle, int width, int height, bool forceSoftware = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        _windowHandle = windowHandle;
        _headless = windowHandle == 0;
        Width = width;
        Height = height;

        CreateDevice(forceSoftware);

        if (_headless)
        {
            CreateOffscreenTarget();
        }
        else
        {
            CreateSwapChain();
            CreateRenderTarget();
        }

        CreatePipeline();
        WhiteTexture = CreateTexture(1, 1, new byte[] { 255, 255, 255, 255 });
    }

    /// <inheritdoc />
    public int Width { get; private set; }

    /// <inheritdoc />
    public int Height { get; private set; }

    /// <summary>True when the device fell back to the WARP software rasterizer.</summary>
    public bool IsSoftware { get; private set; }

    /// <summary>Draw calls issued by the latest <see cref="DrawSprites"/> call.</summary>
    public int LastBatchCount { get; private set; }

    /// <summary>Sprites uploaded by the latest <see cref="DrawSprites"/> call.</summary>
    public int LastSpriteCount { get; private set; }

    /// <summary>1x1 white texture used for sprites without a texture.</summary>
    public TextureHandle WhiteTexture { get; }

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
        // Rotate the dynamic buffer ring so Map never touches a buffer the GPU may still read.
        _bufferIndex = (_bufferIndex + 1) % _vertexBuffers.Length;

        var viewport = new Viewport
        {
            TopLeftX = 0,
            TopLeftY = 0,
            Width = Width,
            Height = Height,
            MinDepth = 0,
            MaxDepth = 1,
        };

        _context->RSSetViewports(1, &viewport);

        var target = _renderTargetView;
        _context->OMSetRenderTargets(1, &target, null);

        var color = stackalloc float[4] { clearColor.X, clearColor.Y, clearColor.Z, clearColor.W };
        _context->ClearRenderTargetView(_renderTargetView, color);
    }

    /// <inheritdoc />
    public TextureHandle CreateRenderTarget(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        var description = new Texture2DDesc
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.FormatR8G8B8A8Unorm,
            SampleDesc = new SampleDesc { Count = 1, Quality = 0 },
            Usage = Usage.Default,
            BindFlags = (uint)(BindFlag.RenderTarget | BindFlag.ShaderResource),
            CPUAccessFlags = 0,
            MiscFlags = 0,
        };

        ID3D11Texture2D* texture = null;
        ThrowIfFailed(_device->CreateTexture2D(&description, null, &texture), "CreateTexture2D(target)");

        var id = _nextTextureId++;
        try
        {
            ID3D11RenderTargetView* targetView = null;
            ThrowIfFailed(
                _device->CreateRenderTargetView((ID3D11Resource*)(void*)texture, null, &targetView),
                "CreateRenderTargetView(target)");
            _renderTargets[id] = (nint)targetView;

            ID3D11ShaderResourceView* view = null;
            ThrowIfFailed(
                _device->CreateShaderResourceView((ID3D11Resource*)(void*)texture, null, &view),
                "CreateShaderResourceView(target)");
            _textures[id] = (nint)view;
        }
        finally
        {
            texture->Release();
        }

        return new TextureHandle(id);
    }

    /// <inheritdoc />
    public void SetRenderTarget(TextureHandle? target)
    {
        if (target is { } handle)
        {
            if (!_renderTargets.TryGetValue(handle.Id, out var stored))
            {
                throw new ArgumentException($"Texture {handle.Id} is not a render target.", nameof(target));
            }

            _renderTargetView = (ID3D11RenderTargetView*)stored;
            return;
        }

        // The back-buffer view survives Resize (it is recreated with the swap chain), so
        // returning to it is always valid.
        if (_backBufferView is null)
        {
            throw new InvalidOperationException("The device has no back buffer to return to.");
        }

        _renderTargetView = _backBufferView;
    }

    /// <inheritdoc />
    public void SetSampler(TextureFilter filter) => _filter = filter;

    /// <inheritdoc />
    public TextureHandle CreateTexture(int width, int height, ReadOnlySpan<byte> rgbaPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (rgbaPixels.Length < width * height * 4)
        {
            throw new ArgumentException("Pixel data is smaller than the texture.", nameof(rgbaPixels));
        }

        var description = new Texture2DDesc
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.FormatR8G8B8A8Unorm,
            SampleDesc = new SampleDesc { Count = 1, Quality = 0 },
            Usage = Usage.Immutable,
            BindFlags = (uint)BindFlag.ShaderResource,
            CPUAccessFlags = 0,
            MiscFlags = 0,
        };

        ID3D11Texture2D* texture = null;
        fixed (byte* pixels = rgbaPixels)
        {
            var data = new SubresourceData
            {
                PSysMem = pixels,
                SysMemPitch = (uint)(width * 4),
                SysMemSlicePitch = 0,
            };

            ThrowIfFailed(_device->CreateTexture2D(&description, &data, &texture), "CreateTexture2D");
        }

        ID3D11ShaderResourceView* view = null;
        try
        {
            ThrowIfFailed(
                _device->CreateShaderResourceView((ID3D11Resource*)(void*)texture, null, &view),
                "CreateShaderResourceView");
        }
        finally
        {
            texture->Release();
        }

        var id = _nextTextureId++;
        _textures[id] = (nint)view;
        return new TextureHandle(id);
    }

    /// <inheritdoc />
    public void DrawSprites(ReadOnlySpan<SpriteInstance> sprites, Matrix4x4 viewProjection, SpriteDrawMode mode = SpriteDrawMode.Textured)
    {
        LastBatchCount = 0;
        LastSpriteCount = 0;

        if (sprites.IsEmpty)
        {
            return;
        }

        EnsureCapacity(sprites.Length);

        var batches = _batcher.Build(sprites, _vertices, _indices);
        if (batches.IsEmpty)
        {
            return;
        }

        var spriteCount = 0;
        foreach (var batch in batches)
        {
            spriteCount += batch.IndexCount / 6;
        }

        UploadBuffers(spriteCount);
        BindPipeline(viewProjection, mode);

        foreach (var batch in batches)
        {
            var view = ResolveTexture(batch.Texture);
            _context->PSSetShaderResources(0, 1, &view);
            _context->DrawIndexed((uint)batch.IndexCount, (uint)batch.FirstIndex, batch.FirstVertex);
        }

        LastBatchCount = batches.Length;
        LastSpriteCount = spriteCount;
    }

    /// <inheritdoc />
    public void EndFrame()
    {
        if (_headless)
        {
            return;
        }

        ThrowIfFailed(_swapChain->Present(1, 0), "Present");
    }

    /// <summary>
    /// Copies the offscreen render target into RGBA8. Only valid for a headless device.
    /// </summary>
    public void ReadPixels(Span<byte> rgba)
    {
        if (!_headless)
        {
            throw new InvalidOperationException("ReadPixels is only available for a headless device.");
        }

        var required = Width * Height * 4;
        if (rgba.Length < required)
        {
            throw new ArgumentException("Destination buffer is smaller than the target.", nameof(rgba));
        }

        EnsureStagingTexture();
        _context->CopyResource((ID3D11Resource*)_stagingTexture, (ID3D11Resource*)_offscreenTexture);

        MappedSubresource mapped;
        ThrowIfFailed(_context->Map((ID3D11Resource*)_stagingTexture, 0, Map.Read, 0, &mapped), "Map(staging)");
        try
        {
            var source = (byte*)mapped.PData;
            var pitch = (int)mapped.RowPitch;

            for (var y = 0; y < Height; y++)
            {
                var row = source + (y * pitch);
                var target = rgba.Slice(y * Width * 4, Width * 4);

                for (var x = 0; x < Width; x++)
                {
                    target[(x * 4) + 0] = row[(x * 4) + 2];
                    target[(x * 4) + 1] = row[(x * 4) + 1];
                    target[(x * 4) + 2] = row[(x * 4) + 0];
                    target[(x * 4) + 3] = row[(x * 4) + 3];
                }
            }
        }
        finally
        {
            _context->Unmap((ID3D11Resource*)_stagingTexture, 0);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var texture in _textures.Values)
        {
            ((IUnknown*)texture)->Release();
        }

        _textures.Clear();

        foreach (var target in _renderTargets.Values)
        {
            ((IUnknown*)target)->Release();
        }

        _renderTargets.Clear();

        Release(_blendState);
        Release(_samplerLinear);
        Release(_samplerPoint);

        foreach (var buffer in _vertexBuffers)
        {
            ReleasePointer((ID3D11Buffer*)buffer);
        }

        foreach (var buffer in _indexBuffers)
        {
            ReleasePointer((ID3D11Buffer*)buffer);
        }

        Release(_cameraBuffer);
        Release(_inputLayout);
        Release(_pixelShader);
        Release(_textPixelShader);
        Release(_vertexShader);
        ReleaseRenderTarget();

        Release(_swapChain);
        Release(_context);
        Release(_device);
    }

    private static void ReleasePointer<T>(T* pointer)
        where T : unmanaged
    {
        if (pointer is not null)
        {
            ((IUnknown*)pointer)->Release();
        }
    }

    private static void Release<T>(T* pointer)
        where T : unmanaged
    {
        if (pointer is not null)
        {
            ((IUnknown*)pointer)->Release();
        }
    }

    private ID3D11ShaderResourceView* ResolveTexture(TextureHandle handle) =>
        _textures.TryGetValue(handle.Id, out var view) ? (ID3D11ShaderResourceView*)view : (ID3D11ShaderResourceView*)_textures[WhiteTexture.Id];

    private void CreateDevice(bool forceSoftware)
    {
        D3DFeatureLevel* levels = stackalloc D3DFeatureLevel[2];
        levels[0] = D3DFeatureLevel.Level110;
        levels[1] = D3DFeatureLevel.Level100;

        ID3D11Device* device = null;
        ID3D11DeviceContext* context = null;
        D3DFeatureLevel actual;

        var result = forceSoftware
            ? -1
            : CreateDeviceWith(D3DDriverType.Hardware, levels, &device, &actual, &context);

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
            _backBufferView = view;
        }
        finally
        {
            backBuffer->Release();
        }
    }

    private void CreatePipeline()
    {
        var vertexShaderBytes = ReadShader("sprite_vertex.cso");
        var pixelShaderBytes = ReadShader("sprite_pixel.cso");
        var textPixelShaderBytes = ReadShader("text_pixel.cso");

        ID3D11VertexShader* vertexShader = null;
        ID3D11PixelShader* pixelShader = null;
        ID3D11PixelShader* textPixelShader = null;
        ID3D11InputLayout* inputLayout = null;

        fixed (byte* vs = vertexShaderBytes)
        fixed (byte* ps = pixelShaderBytes)
        fixed (byte* tps = textPixelShaderBytes)
        {
            ThrowIfFailed(
                _device->CreateVertexShader(vs, (nuint)vertexShaderBytes.Length, null, &vertexShader),
                "CreateVertexShader");
            ThrowIfFailed(
                _device->CreatePixelShader(ps, (nuint)pixelShaderBytes.Length, null, &pixelShader),
                "CreatePixelShader");
            ThrowIfFailed(
                _device->CreatePixelShader(tps, (nuint)textPixelShaderBytes.Length, null, &textPixelShader),
                "CreatePixelShader(text)");

            var elements = stackalloc InputElementDesc[3];
            elements[0] = new InputElementDesc
            {
                SemanticName = (byte*)PositionSemantic,
                SemanticIndex = 0,
                Format = Format.FormatR32G32Float,
                InputSlot = 0,
                AlignedByteOffset = 0,
                InputSlotClass = InputClassification.PerVertexData,
                InstanceDataStepRate = 0,
            };
            elements[1] = new InputElementDesc
            {
                SemanticName = (byte*)UvSemantic,
                SemanticIndex = 0,
                Format = Format.FormatR32G32Float,
                InputSlot = 0,
                AlignedByteOffset = 8,
                InputSlotClass = InputClassification.PerVertexData,
                InstanceDataStepRate = 0,
            };
            elements[2] = new InputElementDesc
            {
                SemanticName = (byte*)ColorSemantic,
                SemanticIndex = 0,
                Format = Format.FormatR32G32B32A32Float,
                InputSlot = 0,
                AlignedByteOffset = 16,
                InputSlotClass = InputClassification.PerVertexData,
                InstanceDataStepRate = 0,
            };

            ThrowIfFailed(
                _device->CreateInputLayout(elements, 3, vs, (nuint)vertexShaderBytes.Length, &inputLayout),
                "CreateInputLayout");
        }

        _vertexShader = vertexShader;
        _pixelShader = pixelShader;
        _textPixelShader = textPixelShader;
        _inputLayout = inputLayout;

        _samplerLinear = CreateSampler(Filter.MinMagMipLinear);
        _samplerPoint = CreateSampler(Filter.MinMagMipPoint);

        var blendDescription = new BlendDesc
        {
            AlphaToCoverageEnable = false,
            IndependentBlendEnable = false,
        };

        blendDescription.RenderTarget.Element0 = new RenderTargetBlendDesc
        {
            BlendEnable = true,
            SrcBlend = Blend.SrcAlpha,
            DestBlend = Blend.InvSrcAlpha,
            BlendOp = BlendOp.Add,
            SrcBlendAlpha = Blend.One,
            DestBlendAlpha = Blend.InvSrcAlpha,
            BlendOpAlpha = BlendOp.Add,
            RenderTargetWriteMask = 0x0F,
        };

        ID3D11BlendState* blendState = null;
        ThrowIfFailed(_device->CreateBlendState(&blendDescription, &blendState), "CreateBlendState");
        _blendState = blendState;

        var cameraDescription = new BufferDesc
        {
            ByteWidth = 64,
            Usage = Usage.Dynamic,
            BindFlags = (uint)BindFlag.ConstantBuffer,
            CPUAccessFlags = (uint)CpuAccessFlag.Write,
            MiscFlags = 0,
            StructureByteStride = 0,
        };

        ID3D11Buffer* cameraBuffer = null;
        ThrowIfFailed(_device->CreateBuffer(&cameraDescription, null, &cameraBuffer), "CreateBuffer(camera)");
        _cameraBuffer = cameraBuffer;
    }

    private ID3D11SamplerState* CreateSampler(Filter filter)
    {
        var description = new SamplerDesc
        {
            Filter = filter,
            AddressU = TextureAddressMode.Clamp,
            AddressV = TextureAddressMode.Clamp,
            AddressW = TextureAddressMode.Clamp,
            MipLODBias = 0,
            MaxAnisotropy = 1,
            ComparisonFunc = ComparisonFunc.Never,
            MinLOD = 0,
            MaxLOD = float.MaxValue,
        };

        ID3D11SamplerState* sampler = null;
        ThrowIfFailed(_device->CreateSamplerState(&description, &sampler), "CreateSamplerState");
        return sampler;
    }

    private void EnsureCapacity(int spriteCount)
    {
        var neededVertices = spriteCount * 4;
        var neededIndices = spriteCount * 6;

        if (_vertices.Length < neededVertices)
        {
            _vertices = new SpriteVertex[neededVertices];
            _indices = new ushort[neededIndices];
        }

        if (_vertexCapacity >= neededVertices && _indexCapacity >= neededIndices)
        {
            return;
        }

        for (var i = 0; i < _vertexBuffers.Length; i++)
        {
            ReleasePointer((ID3D11Buffer*)_vertexBuffers[i]);
            ReleasePointer((ID3D11Buffer*)_indexBuffers[i]);
            _vertexBuffers[i] = 0;
            _indexBuffers[i] = 0;
        }

        _vertexCapacity = System.Math.Max(neededVertices, _vertexCapacity * 2);
        _indexCapacity = System.Math.Max(neededIndices, _indexCapacity * 2);

        for (var i = 0; i < _vertexBuffers.Length; i++)
        {
            ID3D11Buffer* vertexBuffer = null;
            ID3D11Buffer* indexBuffer = null;
            CreateDynamicBuffer((uint)(_vertexCapacity * SpriteStride), (uint)BindFlag.VertexBuffer, &vertexBuffer);
            CreateDynamicBuffer((uint)(_indexCapacity * sizeof(ushort)), (uint)BindFlag.IndexBuffer, &indexBuffer);
            _vertexBuffers[i] = (nint)vertexBuffer;
            _indexBuffers[i] = (nint)indexBuffer;
        }
    }

    private void CreateDynamicBuffer(uint byteWidth, uint bindFlags, ID3D11Buffer** buffer)
    {
        var description = new BufferDesc
        {
            ByteWidth = byteWidth,
            Usage = Usage.Dynamic,
            BindFlags = bindFlags,
            CPUAccessFlags = (uint)CpuAccessFlag.Write,
            MiscFlags = 0,
            StructureByteStride = 0,
        };

        ThrowIfFailed(_device->CreateBuffer(&description, null, buffer), "CreateBuffer(dynamic)");
    }

    private void UploadBuffers(int spriteCount)
    {
        MappedSubresource mapped;

        var vertexBuffer = (ID3D11Buffer*)_vertexBuffers[_bufferIndex];
        var indexBuffer = (ID3D11Buffer*)_indexBuffers[_bufferIndex];

        var vertexCount = spriteCount * 4;
        ThrowIfFailed(_context->Map((ID3D11Resource*)vertexBuffer, 0, Map.WriteDiscard, 0, &mapped), "Map(vertices)");
        fixed (SpriteVertex* source = _vertices)
        {
            Buffer.MemoryCopy(source, mapped.PData, _vertexCapacity * SpriteStride, vertexCount * SpriteStride);
        }

        _context->Unmap((ID3D11Resource*)vertexBuffer, 0);

        var indexCount = spriteCount * 6;
        ThrowIfFailed(_context->Map((ID3D11Resource*)indexBuffer, 0, Map.WriteDiscard, 0, &mapped), "Map(indices)");
        fixed (ushort* source = _indices)
        {
            Buffer.MemoryCopy(source, mapped.PData, _indexCapacity * sizeof(ushort), indexCount * sizeof(ushort));
        }

        _context->Unmap((ID3D11Resource*)indexBuffer, 0);
    }

    private void BindPipeline(Matrix4x4 viewProjection, SpriteDrawMode mode)
    {
        _context->IASetInputLayout(_inputLayout);
        _context->IASetPrimitiveTopology(D3DPrimitiveTopology.D3DPrimitiveTopologyTrianglelist);
        _context->VSSetShader(_vertexShader, null, 0);
        _context->PSSetShader(mode == SpriteDrawMode.SignedDistanceField ? _textPixelShader : _pixelShader, null, 0);

        var camera = _cameraBuffer;
        _context->VSSetConstantBuffers(0, 1, &camera);

        var sampler = mode == SpriteDrawMode.SignedDistanceField || _filter == TextureFilter.Linear
            ? _samplerLinear
            : _samplerPoint;
        _context->PSSetSamplers(0, 1, &sampler);
        _context->OMSetBlendState(_blendState, null, 0xFFFFFFFF);

        MappedSubresource mapped;
        ThrowIfFailed(_context->Map((ID3D11Resource*)_cameraBuffer, 0, Map.WriteDiscard, 0, &mapped), "Map(camera)");
        *(Matrix4x4*)mapped.PData = viewProjection;
        _context->Unmap((ID3D11Resource*)_cameraBuffer, 0);

        var vertexBuffer = (ID3D11Buffer*)_vertexBuffers[_bufferIndex];
        uint stride = SpriteStride;
        uint offset = 0;
        _context->IASetVertexBuffers(0, 1, &vertexBuffer, &stride, &offset);

        var indexBuffer = (ID3D11Buffer*)_indexBuffers[_bufferIndex];
        _context->IASetIndexBuffer(indexBuffer, Format.FormatR16Uint, 0);
    }

    private static byte[] ReadShader(string name)
    {
        var assembly = typeof(D3D11GraphicsDevice).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(candidate => candidate.EndsWith(name, StringComparison.OrdinalIgnoreCase));

        using var stream = resourceName is null ? null : assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            throw new InvalidOperationException(
                $"Shader resource '{name}' was not embedded. Resources: {string.Join(", ", assembly.GetManifestResourceNames())}.");
        }
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private void CreateOffscreenTarget()
    {
        var description = new Texture2DDesc
        {
            Width = (uint)Width,
            Height = (uint)Height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.FormatB8G8R8A8Unorm,
            SampleDesc = new SampleDesc { Count = 1, Quality = 0 },
            Usage = Usage.Default,
            BindFlags = (uint)BindFlag.RenderTarget,
            CPUAccessFlags = 0,
            MiscFlags = 0,
        };

        ID3D11Texture2D* texture = null;
        ThrowIfFailed(_device->CreateTexture2D(&description, null, &texture), "CreateTexture2D(offscreen)");
        _offscreenTexture = texture;

        ID3D11RenderTargetView* view = null;
        ThrowIfFailed(
            _device->CreateRenderTargetView((ID3D11Resource*)(void*)texture, null, &view),
            "CreateRenderTargetView(offscreen)");
        _renderTargetView = view;
    }

    private void EnsureStagingTexture()
    {
        if (_stagingTexture is not null)
        {
            return;
        }

        var description = new Texture2DDesc
        {
            Width = (uint)Width,
            Height = (uint)Height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.FormatB8G8R8A8Unorm,
            SampleDesc = new SampleDesc { Count = 1, Quality = 0 },
            Usage = Usage.Staging,
            BindFlags = 0,
            CPUAccessFlags = (uint)CpuAccessFlag.Read,
            MiscFlags = 0,
        };

        ID3D11Texture2D* texture = null;
        ThrowIfFailed(_device->CreateTexture2D(&description, null, &texture), "CreateTexture2D(staging)");
        _stagingTexture = texture;
    }

    private void ReleaseOffscreen()
    {
        if (_stagingTexture is not null)
        {
            _stagingTexture->Release();
            _stagingTexture = null;
        }

        if (_offscreenTexture is not null)
        {
            _offscreenTexture->Release();
            _offscreenTexture = null;
        }
    }

    private void ReleaseRenderTarget()
    {
        // _renderTargetView and _backBufferView may be the same view (no target switch since the
        // last resize): release each distinct pointer exactly once.
        if (_renderTargetView is not null)
        {
            _renderTargetView->Release();
        }

        if (_backBufferView is not null && _backBufferView != _renderTargetView)
        {
            _backBufferView->Release();
        }

        _renderTargetView = null;
        _backBufferView = null;
    }

    private static void ThrowIfFailed(int result, string operation)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"{operation} failed with HRESULT 0x{result:X8}.");
        }
    }
}
