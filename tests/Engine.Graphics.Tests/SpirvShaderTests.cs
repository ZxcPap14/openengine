using System.Buffers.Binary;
using System.IO;
using Xunit;

namespace OpenEngine.Graphics.Tests;

/// <summary>
/// The SPIR-V modules are produced by scripts\compile-shaders.ps1 and committed, the same way the DXBC bytecode
/// is, so the future Vulkan backend never shells out to a shader compiler. Only the header is checked here: a
/// module that compiles but is wrong still fails on a GPU, and no test machine has one.
/// </summary>
public sealed class SpirvShaderTests
{
    private const uint Magic = 0x07230203;
    private const uint Version10 = 0x00010000;

    [Theory]
    [InlineData("sprite_vsmain.spv")]
    [InlineData("sprite_psmain.spv")]
    [InlineData("text_pixel_psmain.spv")]
    public void Module_is_a_spirv_header_and_an_id_bound(string name)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "spirv", name));

        Assert.Equal(0, bytes.Length % 4);
        Assert.True(bytes.Length > 5 * 4, $"{name}: {bytes.Length} bytes is only a header");

        var header = bytes.AsSpan();
        Assert.Equal(Magic, BinaryPrimitives.ReadUInt32LittleEndian(header));
        Assert.Equal(Version10, BinaryPrimitives.ReadUInt32LittleEndian(header[4..]));
        Assert.NotEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(header[12..])); // id bound
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(header[16..])); // reserved schema
    }
}
