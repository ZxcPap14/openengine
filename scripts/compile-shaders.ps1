# Compiles the engine shaders to SPIR-V for the future Vulkan backend.
# Same route as the DXBC bytecode: compiled offline, committed, never built in the pipeline.
# dxc (DirectXShaderCompiler) emits SPIR-V; glslang is not needed.
param(
    [string] $Dxc = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$shaders = Join-Path $root 'src\Engine.Graphics.D3D11\Shaders'
$output = Join-Path $shaders 'spirv'

if (-not $Dxc) {
    $found = Get-Command dxc.exe -ErrorAction SilentlyContinue
    $Dxc = if ($found) { $found.Source } else { Join-Path $env:LOCALAPPDATA 'Programs\dxc\bin\x64\dxc.exe' }
}
if (-not (Test-Path $Dxc)) {
    throw "dxc.exe not found: pass -Dxc <path> (https://github.com/microsoft/DirectXShaderCompiler/releases)"
}

New-Item -ItemType Directory -Force -Path $output | Out-Null

$targets = @(
    @{ File = 'sprite.hlsl'; Entry = 'VSMain'; Profile = 'vs_6_0' },
    @{ File = 'sprite.hlsl'; Entry = 'PSMain'; Profile = 'ps_6_0' },
    @{ File = 'text_pixel.hlsl'; Entry = 'PSMain'; Profile = 'ps_6_0' }
)

foreach ($target in $targets) {
    $name = [IO.Path]::GetFileNameWithoutExtension($target.File) + '_' + $target.Entry.ToLowerInvariant() + '.spv'
    $dest = Join-Path $output $name
    & $Dxc -T $target.Profile -E $target.Entry -spirv (Join-Path $shaders $target.File) -Fo $dest
    if ($LASTEXITCODE -ne 0) { throw "dxc failed: $($target.File) $($target.Entry)" }
    Write-Host ('{0} -> {1} bytes' -f $name, (Get-Item $dest).Length)
}

Write-Host "OK: $($targets.Count) SPIR-V modules in src\Engine.Graphics.D3D11\Shaders\spirv"
