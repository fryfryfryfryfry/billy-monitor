# Billy's Monitor for Windows

This per user MSI installs the existing x64 application and MIT license under `%LOCALAPPDATA%\Programs\Billy Monitor\App`. Windows Installer creates the Start menu shortcut and handles repair and removal. Setup never launches Billy's Monitor. The Start menu lists Billy's Monitor. The installation directory keeps its original name for upgrades. It leaves the user's startup folder, portable installations and preferences alone.

## Optional support in the direct download

In Settings, choose **Support Billy's Monitor…**. You can also press **F1** and then **Alt+S**, or use Tab and Enter. This opens the [support section](https://200iqworks.com/billy-monitor/#support) in your default browser. Optional payments go to 200 IQ, LLC and buy no extra features. The app sends no readings or account identifiers. The Store build omits the link.

## Build from a clean checkout

On Windows x64, use .NET Framework 4.8, PowerShell and [WiX 3.14.1](https://github.com/wixtoolset/wix3/releases/tag/wix3141rtm). Extract `wix314-binaries.zip` to a tools folder. The build only reads local files.

```powershell
.\build.ps1 -Test
.\installer\build-msi.ps1 -WixBin C:\Tools\WiX314
```

For packaging an existing release, supply the reviewed executable and its published SHA256 digest. Set `$approvedSha256` to the reviewed digest. Build the same source first to generate the matching icon. The compiler can generate different binary timestamps on each build.

```powershell
.\installer\build-msi.ps1 -WixBin C:\Tools\WiX314 -Payload .\release\BillyMonitor.exe -ExpectedSha256 $approvedSha256
```

The output is `bin\BillyMonitor-2.3.2-x64.msi`. Each link operation produces a new package identifier. Use the exact tested package and record its digest after signing, if signed. The two ICE91 notices describe the intended use of the current user's application folder. Setup rejects attempts to switch to a machine installation.

## Verify the package

On a disposable Windows test account with no prior MSI installation, run the following after building. The test installs this package, verifies the app, license, shortcut and Windows Installer registration, repairs it and uninstalls it. Add `-From` with the path of an earlier installer to test an upgrade. GitHub runs both for every change, on a machine it throws away. Use the interactive wizard separately to check the welcome screen, license, cancellation and finish screen. Check that Windows Settings lists the installed app and that the Start menu opens it.

```powershell
.\installer\test-msi.ps1 -Msi .\bin\BillyMonitor-2.3.2-x64.msi -Payload .\bin\BillyMonitor.exe
```

For a release test use the same `-Payload` path as the packaging step. Leave the Mac build and portable downloads in place. Verify the public installer against a separate checksum before changing the website link.

## Future versions

Keep the upgrade code, installation path and component GUIDs stable. For each new application version update the version and product code in the build script. Test a real upgrade from the 2.2.0 or 2.2.2 installer, rollback and an attempted downgrade on a clean test account. Earlier portable downloads are independent files.
