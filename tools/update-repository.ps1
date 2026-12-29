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
$description = 'Controls Govee lights while a selected Jellyfin user is playing. LAN is the default and needs no cloud account or API key: rules can dim, set a color, set a color temperature, activate a locally supported scene, or turn the device off, and restore the previous state when playback pauses or stops. Each rule can optionally run only during a time-of-day window in a selected IANA time zone, with Jellyfin server local time as the default. An optional Govee Developer API key adds cloud controls for compatible devices: separate main-light, background-ring and fan power toggles, Govee Home scenes and color temperature. Cloud color-temperature and scene rules also consider Govee-reported main-light state for the light-on guard. Rule state is read fresh before applying a rule. Each rule can optionally be limited to one Jellyfin client, and each rule can be tested from the configuration page. GoveeLights also appears in the left admin sidebar under Plugins and opens the configuration page directly. The configuration page is available in English and Danish.'
$overview = 'Playback-aware Govee LAN control with optional official Govee Cloud actions for Jellyfin 12.'
$changelog = 'Redesigns the English and Danish configuration page with a modern visual interface: compact Govee connection status bar with inline time zone and collapsible settings/Cloud API drawer, clean rule overview list with live orb previews, dedicated rule editor with clickable tile grids for Jellyfin users (with avatars), clients (with last-seen status) and LAN/Cloud Govee lights, plus a visual lighting mode and scene orb grid with 1-click local and Govee Home scenes, brightness/Kelvin sliders and color swatches.'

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
