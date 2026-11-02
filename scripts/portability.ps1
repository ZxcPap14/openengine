<#
.SYNOPSIS
    Guards the platform boundary: Windows-only code stays inside the backend assemblies.

.DESCRIPTION
    The engine claims a platform-free core: every subsystem a port must replace sits behind a
    contract, and the assembly that implements it is the only one allowed to talk to the OS.
    Nothing in the build enforces that - the P/Invoke compiles on any RID and only fails at
    runtime on the machine that lacks the DLL - so a stray DllImport in Engine.Core would ship
    silently and break the port later.

    This script fails when interop appears outside the allowed backends, so a stray DllImport
    in Engine.Core cannot ship silently and break the port later.

    Platform annotations are not checked here: CA1416 already fails the build with CI settings,
    so [SupportedOSPlatform] is enforced by the compiler wherever it is declared.

    Requires `dotnet` on PATH. Fast: source scan only, no build.
#>

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Assemblies whose job is to be a platform implementation of a contract.
$backends = @(
    'Engine.Platform.Windows',
    'Engine.Platform.Linux',
    'Engine.Graphics.D3D11',
    'Engine.Audio.Wasapi'
)

Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    Write-Host '== interop boundary ==' -ForegroundColor Cyan

    $interop = 'DllImport|LibraryImport|Marshal\.ReleaseComObject'
    $files = Get-ChildItem src -Recurse -Filter *.cs
    $stray = @()
    foreach ($file in $files) {
        $inside = $false
        foreach ($backend in $backends) {
            if ($file.FullName.StartsWith((Join-Path (Get-Location) "src\$backend"), 'OrdinalIgnoreCase')) {
                $inside = $true
            }
        }

        if ($inside) { continue }

        $hits = Select-String -Path $file.FullName -Pattern $interop
        foreach ($hit in $hits) {
            $stray += "$($file.FullName):$($hit.LineNumber): $($hit.Line.Trim())"
        }
    }

    if ($stray.Count -gt 0) {
        $stray | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
        throw 'Interop outside the platform backends: move it behind the contract or into a backend assembly.'
    }

    Write-Host "OK: interop confined to $($backends.Count) backends ($($backends -join ', '))" -ForegroundColor Green
}
finally {
    Pop-Location
}
