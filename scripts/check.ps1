<#
.SYNOPSIS
    Runs the same checks as CI before committing.

.DESCRIPTION
    A Debug build does not fail on every analyzer rule that CI enforces: CI builds with
    ContinuousIntegrationBuild=true, which turns warnings into errors. This script builds the way
    CI does, so a CA-rule failure is caught here instead of in a red pipeline.

    Requires `dotnet` on PATH.
#>
param(
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    Write-Host '== format ==' -ForegroundColor Cyan
    dotnet format OpenEngine.sln --verify-no-changes --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Formatting differs from .editorconfig.' }

    Write-Host '== build (CI settings) ==' -ForegroundColor Cyan
    dotnet build OpenEngine.sln -c Release --no-restore -p:ContinuousIntegrationBuild=true
    if ($LASTEXITCODE -ne 0) { throw 'Build failed with CI settings.' }

    if (-not $SkipTests) {
        Write-Host '== tests ==' -ForegroundColor Cyan
        dotnet test OpenEngine.sln -c Release --no-build
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }

    Write-Host '== platform boundary ==' -ForegroundColor Cyan
    & "$PSScriptRoot\portability.ps1"

    Write-Host '== packages ==' -ForegroundColor Cyan
    & "$PSScriptRoot\pack.ps1"

    Write-Host '== benchmark budgets ==' -ForegroundColor Cyan
    dotnet run --project benchmarks\Engine.Benchmarks\Engine.Benchmarks.csproj -c Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Benchmark budgets or the baseline gate failed.' }

    Write-Host 'OK' -ForegroundColor Green
}
finally {
    Pop-Location
}
