[CmdletBinding()]
param(
    [switch]$SkipRestore
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root 'src\Jellyfin.Plugin.GoveeLights\Jellyfin.Plugin.GoveeLights.csproj'
$buildYamlPath = Join-Path $root 'src\Jellyfin.Plugin.GoveeLights\build.yaml'
$buildYaml = Get-Content -LiteralPath $buildYamlPath -Raw

if ($buildYaml -notmatch '(?m)^version:\s*"([^"]+)"') {
    throw 'Could not read version from build.yaml.'
}

$version = $Matches[1]

if (-not $SkipRestore) {
    dotnet restore $project

    if ($LASTEXITCODE -ne 0) {
        throw 'dotnet restore failed.'
    }
}

dotnet build $project -c Release --no-restore

if ($LASTEXITCODE -ne 0) {
    throw 'dotnet build failed.'
}

$dll = Join-Path $root 'src\Jellyfin.Plugin.GoveeLights\bin\Release\net10.0\Jellyfin.Plugin.GoveeLights.dll'
$dist = Join-Path $root 'dist'
$packageRoot = Join-Path $root 'artifacts\package'
$packageFolder = Join-Path $packageRoot 'Govee Lights'
$packageDocs = Join-Path $packageFolder 'docs'

if (Test-Path -LiteralPath $packageRoot) {
    Remove-Item -LiteralPath $packageRoot -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $dist, $packageFolder, $packageDocs | Out-Null
Copy-Item -LiteralPath $dll -Destination (Join-Path $dist 'Jellyfin.Plugin.GoveeLights.dll') -Force
Copy-Item -LiteralPath $dll -Destination (Join-Path $packageFolder 'Jellyfin.Plugin.GoveeLights.dll') -Force
Copy-Item -LiteralPath (Join-Path $root 'src\Jellyfin.Plugin.GoveeLights\build.yaml') -Destination $packageFolder -Force
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $packageFolder -Force
Copy-Item -LiteralPath (Join-Path $root 'GITHUB_DESCRIPTION.md') -Destination $packageFolder -Force
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $packageFolder -Force
Copy-Item -LiteralPath (Join-Path $root 'THIRD-PARTY-NOTICES.md') -Destination $packageFolder -Force
Get-ChildItem -LiteralPath (Join-Path $root 'docs') -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $packageDocs -Force
}

$zip = Join-Path $dist "Jellyfin.Plugin.GoveeLights_$version.zip"

if (Test-Path -LiteralPath $zip) {
    Remove-Item -LiteralPath $zip -Force
}

# The archive is intentionally flat: Jellyfin's repository installer extracts
# it directly into plugins\<plugin name>_<version> and looks for the plugin DLL there.
Compress-Archive -Path (Join-Path $packageFolder '*') -DestinationPath $zip -Force

Write-Host "Bygget: $dll"
Write-Host "Pakke:  $zip"
