# Publishes the Wasm app to IIS, which serves it to the end-to-end tests at http://localhost,
# and records the source it was built from and the site's asset manifest, which holds the hash of every file of the app.
# The run fails at its start when either is different by then.

param(
    [string]$Output = 'C:\inetpub\wwwroot',
    [string]$LogFile = (Join-Path $env:TEMP 'oht-iis-publish.log')
)

$ErrorActionPreference = 'Stop'

$recordFolder = Join-Path $env:LOCALAPPDATA 'OpenHabitTracker.EndToEndTests'
$record = Join-Path $recordFolder 'iis-build.txt'

New-Item -ItemType Directory -Force $recordFolder | Out-Null
if (Test-Path $record) { Remove-Item $record }

# Taken before the build, so a file changed while it runs makes the record old, not the build look current.
$source = & "$PSScriptRoot\..\..\TestShared\source-hash.ps1" -Project OpenHabitTracker.Blazor.Wasm

dotnet publish (Join-Path $PSScriptRoot '..\..\OpenHabitTracker.Blazor.Wasm') -c Release -o $Output *> $LogFile
if ($LASTEXITCODE -ne 0) { throw "The publish failed, see $LogFile" }

# The publish puts the site one level down.
$manifest = (Get-FileHash (Join-Path $Output 'wwwroot\service-worker-assets.js') -Algorithm SHA256).Hash

Set-Content $record $source, $manifest

Write-Host "Published the Wasm app to $Output"
