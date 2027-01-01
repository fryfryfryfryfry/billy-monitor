[CmdletBinding()]
param(
    [string] $Root,
    [ValidateRange(20,300)] [int] $Frames = 60
)
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = $PSScriptRoot }
$rootPath = (Get-Item -LiteralPath $Root).FullName
$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(Get-ChildItem -LiteralPath (Join-Path $rootPath 'src') -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName })
$manifest = Join-Path $rootPath 'src\Billy.manifest'
$license = Join-Path $rootPath 'LICENSE'
$art = Join-Path $rootPath 'art\moonlake.png'
$day = Join-Path $rootPath 'art\sunlake.png'
$inputs = $sources + @($manifest, $license, $art, $day)
$before = (Get-FileHash -LiteralPath $inputs).Hash -join ','
$out = [IO.Directory]::CreateDirectory((Join-Path $rootPath 'bin'))
Push-Location -LiteralPath $out.FullName
try {
    $flags = @(
        '/noconfig','/nologo','/optimize+','/platform:x64','/utf8output','/codepage:65001',
        '/r:System.dll','/r:System.Core.dll','/r:Accessibility.dll','/r:System.Windows.Forms.dll',
        '/r:System.Drawing.dll','/r:System.Web.Extensions.dll',"/win32manifest:$manifest",
        "/resource:$license,LICENSE","/resource:$art,moonlake","/resource:$day,sunlake"
    )
    & $csc @flags /target:exe /main:MotionBench /out:MotionBench.exe @sources ..\tests\MotionBench.cs
    if ($LASTEXITCODE) { throw 'Motion benchmark did not compile.' }
    if ($before -ne ((Get-FileHash -LiteralPath $inputs).Hash -join ',')) {
        throw 'Inputs changed during compilation. Retry on stable sources.'
    }
    $report = & .\MotionBench.exe $Frames
    $result = $LASTEXITCODE
}
finally { Pop-Location }
$report
if ($result) { throw 'Motion quality checks failed. See JSON for details.' }
