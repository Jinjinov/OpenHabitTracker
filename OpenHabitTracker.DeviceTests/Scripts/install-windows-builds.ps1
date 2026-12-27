# Builds the two Windows hosts that ship in Release, from a copy of the working tree, and installs them the way they ship:
# the MAUI app as a package under its Store identity, and the WinForms app through Velopack.
# They replace any install of the app and keep its data folders, because this PC keeps no personal install.
# The builds under test stay in msix\under-test.msix and in velopack\publish with velopack\current, its Velopack package;
# every Windows fixture installs them again unless the installed app's files match.
# source-hash.txt in msix and in velopack records the source of each, and the fixtures refuse a build that is not made from the current source.

param(
    # Another checkout can be passed to install an older or deliberately broken build.
    [string]$SourceRoot = (Join-Path $PSScriptRoot '..\..'),
    [string]$LogFolder = (Join-Path $env:TEMP 'oht-windows-build')
)

$ErrorActionPreference = 'Stop'

. "$PSScriptRoot\work-folder.ps1"
. "$PSScriptRoot\keep-awake.ps1"

Start-KeepAwake
try {
    $SourceRoot = (Resolve-Path $SourceRoot).Path

    $msixFolder = Join-Path $DeviceTestsFolder 'msix'
    $VelopackFolder = Join-Path $DeviceTestsFolder 'velopack'

    # Taken before the build, so a file changed while it runs makes the record old, not the build look current.
    $msixRecord = Join-Path $msixFolder 'source-hash.txt'
    $winFormsRecord = Join-Path $VelopackFolder 'source-hash.txt'
    foreach ($record in $msixRecord, $winFormsRecord) {
        if (Test-Path $record) { Remove-Item $record }
    }
    $msixSource = & "$PSScriptRoot\..\..\TestShared\source-hash.ps1" -Project OpenHabitTracker.Blazor.Maui -SourceRoot $SourceRoot
    $winFormsSource = & "$PSScriptRoot\..\..\TestShared\source-hash.ps1" -Project OpenHabitTracker.Blazor.WinForms -SourceRoot $SourceRoot

    $WorkFolder = Sync-WorkFolder $SourceRoot
    New-Item -ItemType Directory -Force $LogFolder | Out-Null

    # MSIX, published with the Store's command and installed as a signed package.
    # A Release build's own layout, or the package's contents registered in place, shows Edge's "can't reach https://0.0.0.1/" page instead of the app,
    # and Windows 10 installs no unsigned package, so it is signed with a test certificate under the manifest's publisher name.
    $maui = Join-Path $WorkFolder 'OpenHabitTracker.Blazor.Maui'
    $appPackages = Join-Path $maui 'AppPackages'
    if (Test-Path $appPackages) { Remove-Item -Recurse -Force $appPackages }

    Push-Location $maui
    try {
        dotnet publish OpenHabitTracker.Blazor.Maui.csproj -c:Release -f:net10.0-windows10.0.19041.0 -p:SelfContained=true -p:PublishAppxPackage=true *> "$LogFolder\msix.log"
        if ($LASTEXITCODE -ne 0) { throw "The MSIX publish failed, see $LogFolder\msix.log" }
    }
    finally {
        Pop-Location
    }

    $msix = Get-ChildItem $appPackages -Recurse -Filter '*_x64.msix' | Select-Object -First 1
    $identity = ([xml](Get-Content (Join-Path $maui 'Platforms\Windows\Package.appxmanifest'))).Package.Identity
    $publisher = $identity.Publisher
    $packageName = $identity.Name

    $certificateName = 'OpenHabitTracker device tests'
    $certificate = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $publisher -and $_.FriendlyName -eq $certificateName } | Select-Object -First 1
    if (-not $certificate) {
        $certificate = New-SelfSignedCertificate -Type Custom -Subject $publisher -KeyUsage DigitalSignature -FriendlyName $certificateName -CertStoreLocation Cert:\CurrentUser\My `
            -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') -NotAfter (Get-Date).AddYears(5)
    }

    # Windows trusts a package signer only from the machine's Trusted People store, which needs administrator rights once, behind a UAC prompt.
    if (-not (Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Thumbprint -eq $certificate.Thumbprint)) {
        $certificateFile = Join-Path $LogFolder 'device-tests.cer'
        Export-Certificate -Cert $certificate -FilePath $certificateFile | Out-Null
        $trust = Start-Process powershell.exe -Verb RunAs -ArgumentList '-NoProfile', '-Command', "Import-Certificate -FilePath '$certificateFile' -CertStoreLocation Cert:\LocalMachine\TrustedPeople" -PassThru -Wait
        if ($trust.ExitCode -ne 0) { throw "The test certificate could not be trusted (exit $($trust.ExitCode))" }
    }

    # The Windows SDK's signtool, or the one the MAUI build restores with Microsoft.Windows.SDK.BuildTools when the SDK is not installed.
    $signtool = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe', "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools\*\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
    & $signtool.FullName sign /fd SHA256 /sha1 $certificate.Thumbprint $msix.FullName *> "$LogFolder\sign.log"
    if ($LASTEXITCODE -ne 0) { throw "signtool could not sign $($msix.FullName), see $LogFolder\sign.log" }

    if (Test-Path $msixFolder) { Remove-Item -Recurse -Force $msixFolder }
    New-Item -ItemType Directory -Force $msixFolder | Out-Null
    $underTest = Join-Path $msixFolder 'under-test.msix'
    Copy-Item $msix.FullName $underTest
    Set-Content $msixRecord $msixSource

    # The Appx module loads only in Windows PowerShell.
    # Installing over a package of the same version changes nothing, so the installed one is removed first, its data with it.
    powershell.exe -NoProfile -Command "Get-AppxPackage -Name '$packageName' | Remove-AppxPackage -ErrorAction Stop; Add-AppxPackage -Path '$underTest' -ForceApplicationShutdown -ErrorAction Stop"
    if ($LASTEXITCODE -ne 0) { throw "Windows could not install $underTest" }

    Write-Host "Installed $packageName from $SourceRoot"

    # WinForms, published and packed the way deploy.ps1 does it.
    # The version is one patch above the latest release on the website's feed: the installed app checks that feed on every start,
    # and a build under test below it would be replaced by the release.
    $feed = 'https://openhabittracker.net/download/win/'
    $latest = (Invoke-RestMethod "$($feed)releases.win.json").Assets | ForEach-Object { [semver]$_.Version } | Sort-Object | Select-Object -Last 1
    $version = "$($latest.Major).$($latest.Minor).$($latest.Patch + 1)-uitest"

    $publish = Join-Path $VelopackFolder 'publish'
    $current = Join-Path $VelopackFolder 'current'

    foreach ($folder in $publish, $current) {
        if (Test-Path $folder) { Remove-Item -Recurse -Force $folder }
    }

    $winForms = Join-Path $WorkFolder 'OpenHabitTracker.Blazor.WinForms'

    dotnet publish (Join-Path $winForms 'OpenHabitTracker.Blazor.WinForms.csproj') -c Release -r win-x64 --self-contained -o $publish *> "$LogFolder\winforms.log"
    if ($LASTEXITCODE -ne 0) { throw "The WinForms publish failed, see $LogFolder\winforms.log" }

    vpk pack -u OpenHT -v $version -p $publish -e OpenHT.exe --packTitle OpenHabitTracker --packAuthors Jinjinov -i (Join-Path $winForms 'favicon.ico') --framework webview2 -o $current *> "$LogFolder\vpk.log"
    if ($LASTEXITCODE -ne 0) { throw "vpk pack failed, see $LogFolder\vpk.log" }

    Set-Content $winFormsRecord $winFormsSource

    # Velopack's Setup refuses an app that is already installed, so the installed one is removed first; its data folder is not touched.
    $update = Join-Path $env:LOCALAPPDATA 'OpenHT\Update.exe'
    if (Test-Path $update) {
        Get-Process OpenHT -ErrorAction SilentlyContinue | Stop-Process -Force
        $uninstall = Start-Process $update -ArgumentList 'uninstall', '--silent' -PassThru -Wait
        if ($uninstall.ExitCode -ne 0) { throw "Velopack could not uninstall the installed app (exit $($uninstall.ExitCode))" }
    }

    $setup = Get-ChildItem $current -Filter '*Setup.exe' | Select-Object -First 1
    $install = Start-Process $setup.FullName -ArgumentList '--silent', '--log', "`"$LogFolder\setup.log`"" -PassThru -Wait
    if ($install.ExitCode -ne 0) { throw "Velopack Setup failed (exit $($install.ExitCode)), see $LogFolder\setup.log" }

    Write-Host "Installed OpenHT $version from $SourceRoot"
}
finally {
    Stop-KeepAwake
}
