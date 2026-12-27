# Publishes the self-hosted server (OpenHabitTracker.Blazor.Web) to the folder the sync tests start it from.
# The tests start and stop it themselves, with an empty database each run, and refuse a server that is not built from the current source.

param(
    [string]$SourceRoot = (Join-Path $PSScriptRoot '..\..'),
    [string]$LogFile = (Join-Path $env:TEMP 'oht-sync-server-build.log')
)

$ErrorActionPreference = 'Stop'

$output = Join-Path $env:LOCALAPPDATA 'OpenHabitTracker.DeviceTests\server'

# Taken before the build, so a file changed while it runs makes the record old, not the build look current.
$record = Join-Path $output 'source-hash.txt'
if (Test-Path $record) { Remove-Item $record }
$source = & "$PSScriptRoot\..\..\TestShared\source-hash.ps1" -Project OpenHabitTracker.Blazor.Web -SourceRoot $SourceRoot

dotnet publish (Join-Path $SourceRoot 'OpenHabitTracker.Blazor.Web') -c Release -o $output *> $LogFile
if ($LASTEXITCODE -ne 0) { throw "The publish failed, see $LogFile" }

Set-Content $record $source

Write-Host "Published the server to $output"
