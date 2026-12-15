[CmdletBinding()]
param(
    [string]$RepositoryUrl = 'https://github.com/JonathanNet/jellyfin-plugin-govee-lights',
    [string]$Branch = 'main'
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$buildYamlPath = Join-Path $root 'src\Jellyfin.Plugin.GoveeLights\build.yaml'
$buildYaml = Get-Content -LiteralPath $buildYamlPath -Raw

if ($buildYaml -notmatch '(?m)^version:\s*"([^"]+)"') {
    throw 'Could not read version from build.yaml.'
}

$version = $Matches[1]

if ($buildYaml -notmatch '(?m)^targetAbi:\s*"([^"]+)"') {
    throw 'Could not read targetAbi from build.yaml.'
}

$targetAbi = $Matches[1]

if ($Branch -notmatch '^[A-Za-z0-9._/-]+$') {
    throw 'Branch contains unsupported characters.'
}

$url = $RepositoryUrl.Trim().TrimEnd('/')

if ($url.EndsWith('.git', [System.StringComparison]::OrdinalIgnoreCase)) {
    $url = $url.Substring(0, $url.Length - 4)
}

if ($url -notmatch '^https?://github\.com/([^/]+)/([^/]+)$') {
    throw 'RepositoryUrl must look like https://github.com/owner/repository.'
}

$owner = $Matches[1]
$repository = $Matches[2]
$rawBase = "https://raw.githubusercontent.com/$owner/$repository/$Branch"
$zipPath = Join-Path $root "dist\Jellyfin.Plugin.GoveeLights_$version.zip"

if (-not (Test-Path -LiteralPath $zipPath)) {
    throw "The plugin archive was not found at $zipPath. Run build.ps1 first."
}

$zipInfo = Get-Item -LiteralPath $zipPath
$checksum = (Get-FileHash -LiteralPath $zipPath -Algorithm MD5).Hash.ToLowerInvariant()
$timestamp = $zipInfo.LastWriteTimeUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", [System.Globalization.CultureInfo]::InvariantCulture)

$description = 'Dims Govee lights over the local network (Govee LAN API) while a selected Jellyfin user is playing, and restores the previous brightness when playback pauses or stops. Each rule can optionally be limited to one Jellyfin client, for example a bedroom TV. The configuration page is available in English and Danish. No cloud account or API key is required.'
$overview = 'Playback-aware local Govee LAN dimming for Jellyfin 12.'
$changelog = 'First release for Jellyfin Server 12.x. Adds local Govee LAN dimming, optional per-rule Jellyfin device filtering, and an English/Danish configuration page.'

$manifest = @(
    [ordered]@{
        guid = '6f1c1a2e-4b0d-45c8-9e57-3e2d8a7b9c10'
        name = 'Govee Lights'
        description = $description
        overview = $overview
        owner = $owner
        category = 'General'
        imageUrl = "$rawBase/docs/govee-lights-banner.png"
        versions = @(
            [ordered]@{
                version = $version
                changelog = $changelog
                targetAbi = $targetAbi
                sourceUrl = "$rawBase/dist/Jellyfin.Plugin.GoveeLights_$version.zip"
                checksum = $checksum
                timestamp = $timestamp
            }
        )
    }
)

$json = ConvertTo-Json -InputObject $manifest -Depth 8

if (-not $json.TrimStart().StartsWith('[')) {
    $json = "[`r`n$json`r`n]"
}

$manifestPath = Join-Path $root 'manifest.json'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($manifestPath, $json + [Environment]::NewLine, $utf8NoBom)

Write-Host "Manifest: $manifestPath"
Write-Host "Jellyfin repository URL: $rawBase/manifest.json"
Write-Host "Plugin archive: $zipPath"
Write-Host "MD5 checksum: $checksum"
