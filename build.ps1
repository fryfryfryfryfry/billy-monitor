# Build from a trusted source checkout. No package manager or downloads.
[CmdletBinding()]
# -Store leaves out the support link, which belongs to the direct downloads.
param([switch] $Test, [switch] $Store)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'Billy''s Monitor requires Windows x64 with .NET Framework 4.8.'
}

$output = Join-Path $PSScriptRoot 'bin'
[void][System.IO.Directory]::CreateDirectory($output)
Push-Location -LiteralPath $output
try {
    $sources = @(Get-ChildItem -LiteralPath '..\src' -Filter '*.cs' -File |
        Sort-Object Name | ForEach-Object { Join-Path '..\src' $_.Name })
    $flags = @(
        '/noconfig', '/nologo', '/optimize+', '/platform:x64', '/utf8output', '/codepage:65001',
        '/r:System.dll', '/r:System.Core.dll', '/r:Accessibility.dll',
        '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll',
        '/win32manifest:..\src\Billy.manifest', '/resource:..\LICENSE,LICENSE', '/resource:..\art\moonlake.png,moonlake', '/resource:..\art\sunlake.png,sunlake'
    )

    if ($Store) { $flags += '/define:STORE' }

    function Build-BillyTest([string] $Name) {
        & $compiler @flags /target:exe "/main:$Name" "/out:$Name.exe" @sources "..\tests\$Name.cs"
        if ($LASTEXITCODE -ne 0) { throw "Could not compile $Name." }
    }

    # The application and its icon share one drawing implementation.
    Build-BillyTest 'ViewTests'
    & .\ViewTests.exe icon
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath '.\Billy.ico' -PathType Leaf)) {
        throw 'Could not generate Billy.ico.'
    }

    & $compiler @flags /target:winexe /win32icon:Billy.ico /out:BillyMonitor.exe @sources
    if ($LASTEXITCODE -ne 0) { throw 'Could not compile Billy''s Monitor.' }

    if ($Test) {
        foreach ($suite in 'ViewTests', 'CurveTests', 'RenderTests', 'WindowTests', 'SensorTests', 'PreferencesTests', 'FadeTests', 'StableTests', 'SessionTests', 'FrameTests', 'SupportTests') {
            if ($suite -ne 'ViewTests') { Build-BillyTest $suite }
            & ".\$suite.exe"
            if ($LASTEXITCODE -ne 0) { throw "$suite failed." }
        }
    }
    Write-Host 'Built bin\BillyMonitor.exe'
}
finally {
    Pop-Location
}
