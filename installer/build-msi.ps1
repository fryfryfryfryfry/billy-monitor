# WiX 3.14.1. Build locally without downloading tools or installing software.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$WixBin, [string]$Payload, [string]$ExpectedSha256)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$version = '2.3.0'
$productCode = '7223E89D-BE2A-4140-93BF-9249AA7DF196'
$root = Split-Path $PSScriptRoot -Parent
$WixBin = (Resolve-Path -LiteralPath $WixBin).ProviderPath
$obj = Join-Path $root 'obj\installer'
$bin = Join-Path $root 'bin'
$msi = Join-Path $bin "BillyMonitor-$version-x64.msi"
if (!$Payload) { $Payload = Join-Path $bin 'BillyMonitor.exe' }
$Payload = (Resolve-Path -LiteralPath $Payload).ProviderPath
$app = (Get-Item -LiteralPath $Payload).VersionInfo
if ($app.ProductName -ne 'Billy''s Monitor' -or $app.FileVersion -ne "$version.0") {
    throw 'Unexpected Windows product or version.'
}
$actual = (Get-FileHash -LiteralPath $Payload -Algorithm SHA256).Hash
if ($ExpectedSha256 -and $actual -ne $ExpectedSha256) { throw 'Executable digest mismatch.' }
foreach ($tool in 'light.exe','candle.exe','WixUIExtension.dll','WixNetFxExtension.dll') {
    if ((Get-Item -LiteralPath (Join-Path $WixBin $tool)).VersionInfo.FileVersion -ne '3.14.1.8722') {
        throw "Unexpected WiX tool version for $tool"
    }
}
[void][IO.Directory]::CreateDirectory($obj)
[void][IO.Directory]::CreateDirectory($bin)
Copy-Item -LiteralPath (Join-Path $bin 'Billy.ico') -Destination $obj -Force

# Leave the right side clear for native Windows Installer controls.
Add-Type -AssemblyName System.Drawing
$ico = [Drawing.Icon]::new((Join-Path $obj 'Billy.ico'), 128, 128)
function New-BillyPanel([string]$Name, [int]$Width, [int]$Height, [Drawing.Rectangle]$IconBox) {
    $canvas = [Drawing.Bitmap]::new($Width, $Height, [Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [Drawing.Graphics]::FromImage($canvas)
    try {
        $g.Clear([Drawing.Color]::White)
        if ($Name -eq 'Panel') {
            $box = [Drawing.Rectangle]::new(0, 0, 151, $Height)
            $fill = [Drawing.Drawing2D.LinearGradientBrush]::new($box, [Drawing.Color]::FromArgb(18,42,73), [Drawing.Color]::FromArgb(7,19,35), 90.0)
            try { $g.FillRectangle($fill,$box) } finally { $fill.Dispose() }
        }
        $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.DrawIcon($ico,$IconBox)
        $canvas.Save((Join-Path $obj "$Name.bmp"), [Drawing.Imaging.ImageFormat]::Bmp)
    } finally { $g.Dispose(); $canvas.Dispose() }
}
try {
    New-BillyPanel 'Panel' 493 312 ([Drawing.Rectangle]::new(27,108,96,96))
    New-BillyPanel 'Banner' 493 58 ([Drawing.Rectangle]::new(437,7,44,44))
} finally { $ico.Dispose() }

$license = [IO.File]::ReadAllText((Join-Path $root 'LICENSE')).Trim()
$license = $license.Replace('\','\\').Replace('{','\{').Replace('}','\}')
$license = $license -replace '\r?\n\r?\n','\par\par ' -replace '\r?\n',' '
$rtf = '{\rtf1\ansi{\fonttbl{\f0 Segoe UI;}}\f0\fs19 ' +
       '\b Billy''s Monitor ' + $version + ' for Windows\b0\par ' +
       'Setup adds Billy''s Monitor to your Start menu for this Windows account. ' +
       'It leaves existing portable copies and startup shortcuts alone.\par\par ' + $license + '}'
[IO.File]::WriteAllText((Join-Path $obj 'License.rtf'), $rtf, [Text.Encoding]::ASCII)
$wixobj = Join-Path $obj 'BillyMonitor.wixobj'
$defs = @("-dRoot=$root", "-dPayload=$Payload", "-dAssets=$obj", "-dProductCode=$productCode", "-dVersion=$version")
& (Join-Path $WixBin 'candle.exe') -nologo -wx -arch x64 @defs -out $wixobj (Join-Path $PSScriptRoot 'BillyMonitor.wxs')
if ($LASTEXITCODE -ne 0) { throw 'WiX compilation failed.' }
$ext = @('-ext', (Join-Path $WixBin 'WixUIExtension.dll'), '-ext', (Join-Path $WixBin 'WixNetFxExtension.dll'))
& (Join-Path $WixBin 'light.exe') -nologo @ext -loc (Join-Path $PSScriptRoot 'Setup.en-us.wxl') -cultures:en-us -spdb -out $msi $wixobj
if ($LASTEXITCODE -ne 0) { throw 'WiX linking or validation failed.' }
if ((Get-FileHash -LiteralPath $Payload).Hash -ne $actual) { throw 'Executable changed while packaging.' }
Get-FileHash -LiteralPath $msi -Algorithm SHA256
