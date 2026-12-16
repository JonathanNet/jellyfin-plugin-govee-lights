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

$guid = '6f1c1a2e-4b0d-45c8-9e57-3e2d8a7b9c10'
$description = 'Controls Govee lights while a selected Jellyfin user is playing. LAN is the default and needs no cloud account or API key: rules can dim, set a color, set a color temperature, activate a locally supported scene, or turn the device off, and restore the previous state when playback pauses or stops. Each rule can optionally run only during a time-of-day window using Jellyfin server local time. An optional Govee Developer API key adds cloud controls for compatible devices: separate main-light, background-ring and fan power toggles, Govee Home scenes and color temperature. Each rule can optionally be limited to one Jellyfin client. The configuration page is available in English and Danish.'
$overview = 'Playback-aware Govee LAN control with optional official Govee Cloud actions for Jellyfin 12.'
$changelog = 'Adds per-rule color temperature. LAN rules can set color temperature together with the existing dim brightness; compatible cloud rules can set color temperature for devices that advertise it. Previous color and brightness are restored when playback pauses or stops, with the documented fallbacks. Adds an optional per-rule time-of-day window using Jellyfin server local time: rules activate and restore automatically at the window boundaries, the start time is inclusive and the end time is exclusive, a start after the end spans midnight, and equal start and end times mean all day. Updates the English/Danish configuration page, validation, documentation and screenshots. LAN remains the default and needs no API key. Cloud color temperature changes only the color temperature and restores the reported color and power state.'

# Keep previously published releases in the manifest. This lets users stay on
# an older version if a new release has a problem and keeps the repository
# history useful.
$previousVersions = @()
$manifestPath = Join-Path $root 'manifest.json'

if (Test-Path -LiteralPath $manifestPath) {
    try {
        $existingRaw = Get-Content -LiteralPath $manifestPath -Raw

        if (-not [string]::IsNullOrWhiteSpace($existingRaw)) {
            $existing = @($existingRaw | ConvertFrom-Json)
            $existingEntry = $existing | Where-Object { [string]$_.guid -eq $guid } | Select-Object -First 1

            if ($existingEntry -and $existingEntry.versions) {
                foreach ($old in @($existingEntry.versions)) {
                    if ($null -eq $old) {
                        continue
                    }

                    $oldVersion = [string]$old.version
                    if ([string]::IsNullOrWhiteSpace($oldVersion) -or $oldVersion -eq $version) {
                        continue
                    }

                    $previousVersions += [ordered]@{
                        version = $oldVersion
                        changelog = [string]$old.changelog
                        targetAbi = [string]$old.targetAbi
                        sourceUrl = [string]$old.sourceUrl
                        checksum = [string]$old.checksum
                        timestamp = [string]$old.timestamp
                    }
                }
            }
        }
    }
    catch {
        Write-Warning "Could not read the existing manifest.json; only the current version will be written. $($_.Exception.Message)"
    }
}

$versions = @(
    [ordered]@{
        version = $version
        changelog = $changelog
        targetAbi = $targetAbi
        sourceUrl = "$rawBase/dist/Jellyfin.Plugin.GoveeLights_$version.zip"
        checksum = $checksum
        timestamp = $timestamp
    }
) + $previousVersions

$versions = @($versions | Sort-Object -Property @{ Expression = { [version]$_.version }; Descending = $true })

$manifest = @(
    [ordered]@{
        guid = $guid
        name = 'Govee Lights'
        description = $description
        overview = $overview
        owner = $owner
        category = 'General'
        imageUrl = "$rawBase/docs/govee-lights-banner.png"
        versions = $versions
    }
)

$json = ConvertTo-Json -InputObject $manifest -Depth 8

if (-not $json.TrimStart().StartsWith('[')) {
    $json = "[`r`n$json`r`n]"
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($manifestPath, $json + [Environment]::NewLine, $utf8NoBom)

Write-Host "Manifest: $manifestPath"
Write-Host "Jellyfin repository URL: $rawBase/manifest.json"
Write-Host "Plugin archive: $zipPath"
Write-Host "MD5 checksum: $checksum"
