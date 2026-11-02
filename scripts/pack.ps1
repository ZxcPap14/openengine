<#
.SYNOPSIS
    Packs the engine libraries and proves a package is usable from outside the repo.

.DESCRIPTION
    Writes every src/ package to artifacts/packages (gitignored) and builds a throwaway
    consumer that restores Engine.Contracts from that folder alone: a missing dependency or
    a broken nuspec fails here instead of in a game that installed the package.

    Requires a prior Release build: dotnet build OpenEngine.sln -c Release.
#>
param(
    [string]$Version
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if (-not $Version) {
        $props = Get-Content 'Directory.Build.props' -Raw
        $Version = [regex]::Match($props, '<Version>([^<]+)</Version>').Groups[1].Value
    }

    $out = Join-Path (Get-Location) 'artifacts\packages'
    Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue

    Write-Host "== pack $Version ==" -ForegroundColor Cyan
    dotnet pack OpenEngine.sln -c Release --no-build -o $out "-p:Version=$Version"
    if ($LASTEXITCODE -ne 0) { throw 'Pack failed.' }

    Write-Host '== package probe ==' -ForegroundColor Cyan
    $probe = Join-Path (Get-Location) 'artifacts\package-probe'
    Remove-Item $probe -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory $probe | Out-Null
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Engine.Contracts" Version="$Version" />
  </ItemGroup>
</Project>
"@ | Set-Content "$probe\Probe.csproj"
    'public static class Probe { public static int Abi => OpenEngine.Contracts.EngineAbi.Version; }' |
        Set-Content "$probe\Probe.cs"
    @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="packages" value="..\packages" />
  </packageSources>
</configuration>
"@ | Set-Content "$probe\NuGet.config"

    dotnet build "$probe\Probe.csproj" -v:q
    if ($LASTEXITCODE -ne 0) { throw 'A package in artifacts/packages does not build outside the repo.' }

    $count = (Get-ChildItem $out -Filter *.nupkg).Count
    Write-Host "OK: $count packages $Version in artifacts/packages" -ForegroundColor Green
}
finally {
    Pop-Location
}
