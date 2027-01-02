# Runs a real local install, repair and removal. Use an isolated test account.
[CmdletBinding()]
# -From names an earlier installer to upgrade from.
param([Parameter(Mandatory=$true)][string]$Msi, [Parameter(Mandatory=$true)][string]$Payload, [string]$From)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$msiPath = (Resolve-Path -LiteralPath $Msi).ProviderPath
$sha = (Get-FileHash -LiteralPath $Payload).Hash
$license = (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot '..\LICENSE')).Hash
$expected = (Get-Item -LiteralPath $Payload).VersionInfo.ProductVersion
$ins = New-Object -ComObject WindowsInstaller.Installer
$db = $ins.OpenDatabase($msiPath,0)
function Read-MsiValue([string]$Name) {
    $view = $db.OpenView("SELECT Value FROM Property WHERE Property = '$Name'")
    [void]$view.Execute()
    try { return $view.Fetch().StringData(1) } finally { [void]$view.Close() }
}
$code = Read-MsiValue 'ProductCode'
$family = Read-MsiValue 'UpgradeCode'
if ($family -ne '{F6D4956D-1E1E-4051-AD6E-E48932157A26}' -or (Read-MsiValue 'ProductName') -ne 'Billy''s Monitor' -or (Read-MsiValue 'ProductVersion') -ne $expected) {
    throw 'Unexpected product or version.'
}
$dir = Join-Path $env:LOCALAPPDATA 'Programs\Billy Monitor\App'
$file = Join-Path $dir 'BillyMonitor.exe'
$link = Join-Path ([Environment]::GetFolderPath('Programs')) 'Billy''s Monitor.lnk'
$key = 'HKCU:\Software\200 IQ\Billy Monitor'
if ($ins.ProductState($code) -ne -1 -or @($ins.RelatedProducts($family)).Count -gt 0) { throw 'Existing installation detected.' }
foreach ($path in @($link, $dir, $key)) {
    if (Test-Path -LiteralPath $path) { throw 'Use a fresh test profile.' }
}
$running = @(Get-Process -Name BillyMonitor -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
function Invoke-TestPackage([string]$Action,[string]$Target) {
    $flags = @($Action,('"'+$Target+'"'),'/qn','/norestart')
    $process = Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList $flags -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "Windows Installer $Action failed with $($process.ExitCode)." }
}
function Confirm-TestPackage {
    if ($ins.ProductState($code) -ne 5 -or $ins.ProductInfo($code,'InstalledProductName') -ne 'Billy''s Monitor' -or $ins.ProductInfo($code,'VersionString') -ne $expected) {throw 'Bad product registration.'}
    if ($ins.ProductInfo($code,'Publisher') -ne '200 IQ, LLC' -or !(Test-Path -LiteralPath $ins.ProductInfo($code,'LocalPackage'))) {throw 'Missing publisher or installer cache.'}
    if ((Get-FileHash -LiteralPath $file).Hash -ne $sha) {throw 'Unexpected executable.'}
    if ((Get-FileHash -LiteralPath (Join-Path $dir 'LICENSE.txt')).Hash -ne $license) {throw 'Unexpected license.'}
    $shortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($link)
    if ($shortcut.TargetPath -ne $file -or $shortcut.Arguments -or $shortcut.WorkingDirectory.TrimEnd('\') -ne $dir) {throw 'Invalid shortcut.'}
    if ((Get-ItemProperty -LiteralPath $key).InstalledVersion -ne $expected) {throw 'Wrong per user registry value.'}
    if (@(Get-Process -Name BillyMonitor -ErrorAction SilentlyContinue | Where-Object { $_.Id -notin $running }).Count) {throw 'Unexpected app launch.'}
}
try {
    if ($From) { Invoke-TestPackage '/i' (Resolve-Path -LiteralPath $From).ProviderPath }
    Invoke-TestPackage '/i' $msiPath
    Confirm-TestPackage
    if (@($ins.RelatedProducts($family)).Count -ne 1) { throw 'The earlier version is still registered.' }
    # Exercise the same repair settings as the maintenance wizard.
    if ((Get-Item -LiteralPath $file).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected link.' }
    if ((Get-FileHash -LiteralPath $file).Hash -ne $sha) { throw 'Test payload changed.' }
    Remove-Item -LiteralPath $file -ErrorAction Stop
    Remove-Item -LiteralPath $link -ErrorAction Stop
    Invoke-TestPackage '/fecmus' $code
    Confirm-TestPackage
    Invoke-TestPackage '/fa' $code
    Confirm-TestPackage
} finally {
    foreach ($id in @($ins.RelatedProducts($family))) { Invoke-TestPackage '/x' $id }
}
if ($ins.ProductState($code) -ne -1) {throw 'Registration remained after uninstall.'}
foreach ($path in @($link, $dir, $key)) {
    if (Test-Path -LiteralPath $path) {throw 'Installer files or settings remained.'}
}
Write-Output 'Billy''s Monitor install, missing file and shortcut recovery, full repair and uninstall checks passed.'
