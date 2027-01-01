# Packs a Store build. Needs the Windows SDK. Microsoft signs the package after certification.
# Copy the three identity values from Product identity in Partner Center. The defaults are for testing.
[CmdletBinding()]
param([string]$Name = '200IQ.BillysMonitor.Test', [string]$Publisher = 'CN=Billys Monitor Test',
      [string]$PublisherDisplayName = '200 IQ, LLC')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$bin = Join-Path $root 'bin'
$layout = Join-Path $root 'obj\store\package'
$sdk = Get-ChildItem -Path "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\makeappx.exe" |
    Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1 -ExpandProperty DirectoryName
if (!$sdk) { throw 'Install the Windows SDK first.' }
function Invoke-Tool([string]$File) {
    & $File @args | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$(Split-Path $File -Leaf) failed with $LASTEXITCODE." }
}

& (Join-Path $root 'build.ps1') -Store
if (Test-Path -LiteralPath $layout) { Remove-Item -LiteralPath $layout -Recurse }
[void][IO.Directory]::CreateDirectory("$layout\Assets")
Copy-Item -LiteralPath "$bin\BillyMonitor.exe" -Destination $layout
Copy-Item -LiteralPath "$root\LICENSE" -Destination "$layout\LICENSE.txt"
Invoke-Tool "$bin\ViewTests.exe" store "$layout\Assets"

$version = (Get-Item -LiteralPath "$layout\BillyMonitor.exe").VersionInfo.FileVersion
$manifest = [xml](Get-Content -LiteralPath "$PSScriptRoot\store\AppxManifest.xml" -Raw)
$manifest.Package.Identity.SetAttribute('Name', $Name)
$manifest.Package.Identity.SetAttribute('Publisher', $Publisher)
$manifest.Package.Identity.SetAttribute('Version', $version)
$manifest.Package.Properties.PublisherDisplayName = $PublisherDisplayName
$manifest.Save("$layout\AppxManifest.xml")

# One resource index for every icon size. The default configuration would split it by scale.
$config = Join-Path $root 'obj\store\priconfig.xml'
Invoke-Tool "$sdk\makepri.exe" createconfig /cf $config /dq en-US /o
$xml = [xml](Get-Content -LiteralPath $config -Raw)
[void]$xml.resources.RemoveChild($xml.resources.SelectSingleNode('packaging'))
$xml.Save($config)
Invoke-Tool "$sdk\makepri.exe" new /pr $layout /cf $config /mn "$layout\AppxManifest.xml" /of "$layout\resources.pri" /o

$msix = Join-Path $bin "BillyMonitor-$version-x64.msix"
Invoke-Tool "$sdk\makeappx.exe" pack /d $layout /p $msix /o
Get-FileHash -LiteralPath $msix -Algorithm SHA256
