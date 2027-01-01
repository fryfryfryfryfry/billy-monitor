# Installs, runs and removes the package. It trusts a throwaway certificate for the whole
# computer, so run it only on a disposable machine, as an administrator, after
# build.ps1 -Store -Test and build-msix.ps1. Needs the Windows SDK with its certification kit.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Msix, [Parameter(Mandatory=$true)][switch]$Disposable)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$Disposable) { throw 'Use a disposable machine.' }
$root = Split-Path $PSScriptRoot -Parent
$work = Join-Path $root 'obj\store\test'
[void][IO.Directory]::CreateDirectory($work)
$copy = Join-Path $work 'signed.msix'
Copy-Item -LiteralPath $Msix -Destination $copy -Force
$manifest = [xml](Get-Content -LiteralPath (Join-Path $root 'obj\store\package\AppxManifest.xml') -Raw)
$id = $manifest.Package.Identity
$plain = Join-Path $env:LOCALAPPDATA 'Billy Monitor\preferences.ini'
if ((Get-AppxPackage -Name $id.Name) -or (Test-Path -LiteralPath $plain)) { throw 'Use a fresh test profile.' }
$signtool = Get-ChildItem -Path "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\signtool.exe" |
    Select-Object -Last 1 -ExpandProperty FullName

function Confirm-Result([bool]$Ok, [string]$What) {
    if (!$Ok) { throw "Failed: $What" }
    Write-Output "ok  $What"
}
function Get-Billy { Get-Process -Name BillyMonitor -ErrorAction SilentlyContinue }
function Start-Billy([string]$Family) {
    Start-Process explorer.exe "shell:AppsFolder\$Family!App"
    for ($i = 0; $i -lt 60; $i++) {
        Start-Sleep -Milliseconds 500
        $app = Get-Billy | Select-Object -First 1
        if ($app -and $app.MainWindowHandle -ne 0) { return $app }
    }
    throw 'No window appeared.'
}
function Stop-Billy($App) {
    [void]$App.CloseMainWindow()
    if (!$App.WaitForExit(10000)) { throw 'The window did not close.' }
}

$cert = New-SelfSignedCertificate -Type Custom -Subject $id.Publisher -KeyUsage DigitalSignature `
    -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddDays(1) `
    -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}'
$trusted = "Cert:\LocalMachine\TrustedPeople\$($cert.Thumbprint)"
try {
    Export-Certificate -Cert $cert -FilePath "$work\test.cer" | Out-Null
    Import-Certificate -FilePath "$work\test.cer" -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
    & $signtool sign /fd SHA256 /sha1 $cert.Thumbprint $copy | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Could not sign the test copy.' }

    Add-AppxPackage -Path $copy
    $package = Get-AppxPackage -Name $id.Name
    Confirm-Result ($package.Version -eq $id.Version -and $package.Status -eq 'Ok') 'installed'
    $family = $package.PackageFamilyName
    $private = Join-Path $env:LOCALAPPDATA "Packages\$family\LocalCache\Local\Billy Monitor\preferences.ini"

    $app = Start-Billy $family
    Confirm-Result ($app.Path -eq (Join-Path $package.InstallLocation 'BillyMonitor.exe')) 'opens from the Start menu entry'
    Start-Sleep -Seconds 12
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $screen = [Windows.Forms.SystemInformation]::VirtualScreen
    $shot = New-Object Drawing.Bitmap $screen.Width, $screen.Height
    $canvas = [Drawing.Graphics]::FromImage($shot)
    $canvas.CopyFromScreen($screen.Location, [Drawing.Point]::Empty, $screen.Size)
    $shot.Save("$work\running.png")
    $canvas.Dispose(); $shot.Dispose()
    Start-Process explorer.exe "shell:AppsFolder\$family!App"
    Start-Sleep -Seconds 4
    Confirm-Result (@(Get-Billy).Count -eq 1 -and !$app.HasExited) 'a second launch returns to the same window'
    Stop-Billy $app
    Confirm-Result ((Test-Path -LiteralPath $private) -and !(Test-Path -LiteralPath $plain)) 'settings stay in the package folder'

    # Settings written between runs must be read back and kept.
    (Get-Content -LiteralPath $private) -replace '^Theme=.*', 'Theme=1' | Set-Content -LiteralPath $private
    Stop-Billy (Start-Billy $family)
    Confirm-Result ((Get-Content -LiteralPath $private) -contains 'Theme=1') 'settings survive a restart'

    # Live CPU, process, memory, disk, network and GPU readings with the package's identity.
    $log = Join-Path $work 'sensors.log'
    Copy-Item -LiteralPath (Join-Path $root 'bin\SensorTests.exe') -Destination $work -Force
    Invoke-CommandInDesktopPackage -PackageFamilyName $family -AppId App -Command "$env:SystemRoot\System32\cmd.exe" `
        -Args "/c `"`"$work\SensorTests.exe`" > `"$log`" 2>&1`""
    for ($i = 0; $i -lt 60 -and !((Test-Path -LiteralPath $log) -and (Select-String -LiteralPath $log -Pattern 'checks passed' -Quiet)); $i++) {
        Start-Sleep -Milliseconds 500
    }
    Get-Content -LiteralPath $log | Out-Host
    Confirm-Result ((Get-Content -LiteralPath $log -Raw) -match 'passed (\d+) of \1\b') 'live readings inside the package'

    Remove-AppxPackage -Package $package.PackageFullName
    Confirm-Result (!(Get-AppxPackage -Name $id.Name) -and !(Test-Path -LiteralPath $private)) 'removed with its settings'

    # An older copy's settings file is used in place. Windows leaves it there on removal.
    [void][IO.Directory]::CreateDirectory((Split-Path $plain))
    Set-Content -LiteralPath $plain -Value 'Theme=2'
    Add-AppxPackage -Path $copy
    Stop-Billy (Start-Billy $family)
    Get-AppxPackage -Name $id.Name | Remove-AppxPackage
    Confirm-Result ((Get-Content -LiteralPath $plain) -contains 'Theme=2' -and @(Get-Content -LiteralPath $plain).Count -gt 1) 'keeps an older copy''s settings'

    # The kit installs the package itself.
    $kit = "${env:ProgramFiles(x86)}\Windows Kits\10\App Certification Kit\appcert.exe"
    $report = Join-Path $work 'certification.xml'
    if (Test-Path -LiteralPath $report) { Remove-Item -LiteralPath $report }
    & $kit reset | Out-Host
    & $kit test -appxpackagepath $copy -reportoutputpath $report | Out-Host
    $result = [xml](Get-Content -LiteralPath $report -Raw)
    $result.SelectNodes('//TEST') | ForEach-Object { '{0,-8} {1}' -f $_.RESULT.InnerText, $_.NAME } | Out-Host
    Confirm-Result (!$result.SelectNodes('//TEST').Where({ $_.RESULT.InnerText -ne 'PASS' }) -and $result.REPORT.OVERALL_RESULT -eq 'PASS') 'Windows App Certification Kit'
} finally {
    Get-Billy | Stop-Process -ErrorAction SilentlyContinue
    Get-AppxPackage -Name $id.Name | Remove-AppxPackage
    Remove-Item -LiteralPath $trusted, "Cert:\CurrentUser\My\$($cert.Thumbprint)" -ErrorAction SilentlyContinue
}
