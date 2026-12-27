# Prints a hash of the source a project is built from. The publish scripts record it beside what they publish,
# and the tests compare it with the source as it is now, so a run against an old build fails instead of testing it.
# The source is every file git tracks or would add, as it is on disk, in the folders of the project and of the projects it references,
# with the files the projects take from outside their folders and the build settings in the root.

param(
    [Parameter(Mandatory)][string]$Project,
    [string]$SourceRoot = (Join-Path $PSScriptRoot '..')
)

$ErrorActionPreference = 'Stop'

$SourceRoot = (Resolve-Path $SourceRoot).Path

$folders = [Collections.Generic.HashSet[string]]::new()
$linked = [Collections.Generic.HashSet[string]]::new()

function Add-Project([string]$Name) {
    if (-not $folders.Add($Name)) { return }

    [xml]$csproj = Get-Content (Join-Path $SourceRoot "$Name/$Name.csproj") -Raw

    foreach ($item in $csproj.SelectNodes('//*[starts-with(@Include, "..")]')) {
        $path = $item.Include.Replace('\', '/')

        if ($item.LocalName -eq 'ProjectReference') { Add-Project ([IO.Path]::GetFileNameWithoutExtension($path)) }
        else { [void]$linked.Add($path.Substring('../'.Length)) }
    }
}

Add-Project $Project

$settings = 'Directory.*.props', 'Directory.*.targets', 'global.json', 'nuget.config' | ForEach-Object { ":(glob)$_" }

$files = git -C $SourceRoot -c core.quotepath=off ls-files --cached --others --exclude-standard -- @folders @linked @settings |
    Where-Object { Test-Path -LiteralPath (Join-Path $SourceRoot $_) -PathType Leaf } | Sort-Object -Unique
if (-not $files) { throw "git lists no files of $Project in $SourceRoot" }

$hashes = @($files | git -C $SourceRoot hash-object --stdin-paths)
if ($LASTEXITCODE -ne 0 -or $hashes.Count -ne $files.Count) { throw "git could not hash the files of $Project" }

$lines = for ($i = 0; $i -lt $files.Count; $i++) { "$($hashes[$i]) $($files[$i])" }

[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($lines -join "`n")))
