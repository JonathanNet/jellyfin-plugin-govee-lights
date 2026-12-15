# Govee Lights for Jellyfin Server 12

**English** | [Dansk](#govee-lights-til-jellyfin-server-12)

![Govee Lights](docs/govee-lights-banner.png)

A local Jellyfin plugin that dims Govee lights while a selected user – and optionally a selected Jellyfin device – is playing, and restores the brightness when the user pauses or stops.

All communication goes directly to the Govee devices on your local network through the **Govee LAN API (UDP)**. No cloud account, API key or internet access is involved.

The configuration page follows Jellyfin's interface language and is available in **English** and **Danish**.

![Govee Lights configuration page](docs/configuration-page-en.png)

## Features

- Choose a Jellyfin user, an optional Jellyfin client (for example **Soveværelse › Wholphin 1.1.2…**) and a Govee device found by LAN scan or entered manually by IP address.
- Restrict a rule to one Jellyfin device so only playback from, for example, the bedroom Wholphin client dims the light.
- Dim to a chosen brightness while playing.
- Restore the previous brightness on pause or stop.
- Smooth dimming and restoration through a series of LAN commands.
- A short delay before restoration avoids flicker on pause → play or when moving to the next episode.
- Multiple rules per user and multiple users per light. The light is restored only when none of the matching rules is active.
- **Test device** in the dashboard shows whether the device responds and whether the light is on.
- English and Danish configuration page, following Jellyfin's interface language.
- Restores the light when the plugin is disabled or Jellyfin is shut down gracefully.
- Only administrators can call the plugin's API endpoints.

## Requirements

- **Jellyfin Server 12.x** (tested on 12.4.0; built against 12.0.0 with `targetAbi: 12.0.0.0`).
- A Govee device with **LAN Control** enabled in the Govee Home app.
- Jellyfin and the Govee device must be on the same local network.
- UDP ports **4001, 4002 and 4003** must be available. Jellyfin must be able to listen on **UDP 4002** in particular.
- A static IP or DHCP reservation for the Govee device is recommended.

If Jellyfin runs in Docker, the container needs access to the LAN's UDP traffic. This usually works with `network_mode: host` (Linux) or a macvlan setup. A normal bridge network may block multicast discovery and produce incorrect IP addresses.

Not all Govee models support the LAN API. Check Govee's list of supported models if a device does not respond.

## Installation

### From a Jellyfin plugin repository

1. Go to **Dashboard → Plugins → Repositories** and click **+**.
2. Enter a name, for example `Govee Lights`, and this repository URL:

   ```text
   https://raw.githubusercontent.com/JonathanNet/jellyfin-plugin-govee-lights/main/manifest.json
   ```

3. Save and open the **Catalog** tab. **Govee Lights** appears under **General** with its own image.
4. Install version `1.0.0.0` and restart Jellyfin when prompted.

The repository files are served from the public GitHub repository [JonathanNet/jellyfin-plugin-govee-lights](https://github.com/JonathanNet/jellyfin-plugin-govee-lights). Jellyfin must be able to reach `raw.githubusercontent.com`.

### From the provided package

1. Stop Jellyfin.
2. Locate Jellyfin's plugin folder:
   - Windows (installer): `C:\ProgramData\Jellyfin\Server\plugins\`
   - Linux (package): `/var/lib/jellyfin/plugins/`
   - Docker: `/config/plugins/`
3. Create the folder `plugins/Govee Lights` if it does not exist, then extract the **contents** of `Jellyfin.Plugin.GoveeLights_1.0.0.0.zip` into that folder so the path becomes:

   ```text
   plugins/Govee Lights/Jellyfin.Plugin.GoveeLights.dll
   ```

   The zip is flat at the root. You can also create the `Govee Lights` folder yourself and copy `dist/Jellyfin.Plugin.GoveeLights.dll` into it.
4. Start Jellyfin.
5. Go to **Dashboard → Plugins → Govee Lights** and open the settings.

### From source

Requires .NET SDK 10.

```powershell
dotnet build src/Jellyfin.Plugin.GoveeLights/Jellyfin.Plugin.GoveeLights.csproj -c Release
```

or:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

If PowerShell is not allowed to run unsigned scripts on the machine, use `-ExecutionPolicy Bypass` as shown. You can also skip the script and use the `dotnet build` command above instead.

The built DLL is then located at `src/Jellyfin.Plugin.GoveeLights/bin/Release/net10.0/Jellyfin.Plugin.GoveeLights.dll` and can be copied to the plugin folder as described above.

## Configuration

1. Open **Dashboard → Plugins → Govee Lights**.
2. Keep **Enable Govee Lights** enabled.
3. Choose the fade duration and restoration delay (the defaults work for most setups).
4. Click **Scan for devices**. Devices with LAN Control enabled appear in the rule's device list.
5. Click **Add rule** or edit an existing rule:
   - Choose **Jellyfin user**.
   - Optionally choose **Jellyfin device (optional)**. Select, for example, `Soveværelse › Wholphin 1.1.2-0-gc530f5c5` to react only to that client. Leave it on **All Jellyfin devices (no restriction)** to react to all of the user's devices.
   - Choose **Govee device**.
   - Choose **Dim to (%)** (default 20%) and **Restore to (%)** (default 100%).
   - Keep **Rule active** enabled.
6. Click **Test device** to check the connection. It does not change the light.
7. Click **Save**.

If a device is not found during scanning, select **Enter IP manually…** in a rule and enter the device's IPv4 address. Use **Test device** to check that Jellyfin receives a response from it.

The list under **Jellyfin device (optional)** comes from Jellyfin's known devices and is shown as `Device name › App name version`, for example `Soveværelse › Wholphin 1.1.2-0-gc530f5c5`. This is the same device label that Jellyfin shows under **Dashboard → Devices**.

### Settings

| Setting | Meaning |
|---|---|
| **Enable Govee Lights** | Turns all dimming on or off. If turned off while a light is dimmed, the light is restored immediately. |
| **Fade duration (ms)** | How long dimming and restoration take. `0` is instant. Recommended: `800`. |
| **Restoration delay (ms)** | Wait time after pause/stop before the light is restored. Avoids flicker at the next episode. Recommended: `750`. |
| **Dim only when the light is on** | The plugin asks the device for its status first and skips dimming if the device reports "off". If the device does not answer status queries, it is dimmed anyway. |
| **Restore previous brightness** | The brightness from before dimming is saved and restored. If it cannot be read, the rule's **Restore to (%)** value is used. |

### Rules

Each rule connects one Jellyfin user (and optionally one Jellyfin client) to one Govee device:

- **Jellyfin device (optional)** restricts the rule to playback from that client. When set to **All Jellyfin devices (no restriction)**, the rule applies to the user on all clients.
- **Dim to (%)** is used while the user is playing.
- **Restore to (%)** is used only when the previous brightness could not be read.
- **Rule active** can be turned off without deleting the rule.

The rule only reacts when both the user and – if selected – the Jellyfin device match an active playback session. If the same user plays on another client, the light is not changed.

If several rules point to the same Govee device and several of them match at the same time, the lowest **Dim to (%)** value is used. The device is restored only when none of the matching rules is active anymore.

## How it works

The plugin listens for Jellyfin playback events and reads the active sessions. A session counts as playing when it has a current media item and is not paused. Each session is matched against the rules' Jellyfin user and optional Jellyfin device id.

The lighting is controlled with Govee's LAN protocol:

- `239.255.255.250:4001` is used to send scan requests.
- Local UDP port `4002` is used for responses from the devices.
- UDP port `4003` on the device is used for `devStatus` and `brightness`.

The plugin typically asks the device for its current state (`devStatus`) before dimming. If the device responds, the original brightness is saved. During playback, a series of brightness commands is sent to the target value. On pause or stop, the reverse series is sent back to the saved value. The final value is sent twice because UDP has no acknowledgements.

The plugin does not change color, scenes, or power on/off. It only adjusts brightness.

## Troubleshooting

### No devices are found during scanning

- Check that **LAN Control** is enabled in Govee Home for the individual device.
- Check that the device is on the same network/VLAN as Jellyfin.
- Try entering the device's IP manually and click **Test device**.
- If Jellyfin runs in Docker, check the network mode (host/macvlan).
- Wait a few seconds and scan again; UDP scanning is best-effort.

### "Jellyfin cannot listen on UDP port 4002"

Another program on the server is using port 4002, for example another Govee integration. Close it and restart Jellyfin. Brightness control may still work, but scanning and status queries will not.

### Test device says "No response"

- Check the IP address.
- Check that LAN Control is enabled.
- Some Govee models do not answer `devStatus` even though they can be controlled. The plugin still dims them, but cannot read the previous brightness and therefore uses the rule's **Restore to (%)** value.

### The light is not dimmed

Check Jellyfin's log under **Dashboard → Logs** and search for `Govee`. The log includes messages such as `Dimmed Govee device ...` and `Restored Govee device ...`.

Also check that the user in the rule is the user who is playing and that playback is not paused. If the rule has a **Jellyfin device (optional)** selected, playback must come from that client. If the client has been reinstalled or received a new device id, select the device again in the rule and save.

### The light stays dimmed after a restart

When Jellyfin is shut down gracefully, the plugin restores the light. After a hard crash, power loss or a killed process, the plugin's temporary state may be lost. In that case, restore the light manually in Govee Home, or restart Jellyfin and start/stop playback again.

## Limitations

- Brightness only (1–100). Color, scenes, segments, and power on/off are not supported.
- The Govee LAN API uses UDP without delivery guarantees. Rare lost commands may occur.
- Devices without the LAN API cannot be controlled.
- The plugin is for Jellyfin 12.x. It cannot be loaded in Jellyfin 10.11 or older.
- If several Jellyfin servers control the same device, they may overwrite each other's brightness.
- State is kept in memory only; only a graceful shutdown restores automatically.
- A Jellyfin device restriction uses Jellyfin's device id. Reinstalling the client usually gives it a new id, and the rule must be updated.

## Development

The project contains:

```text
src/Jellyfin.Plugin.GoveeLights/
├── Api/                          # Admin API for scan and test
├── Configuration/                # Configuration model and dashboard page
├── Govee/                        # Govee LAN client and protocol models
├── Services/                     # Playback watcher and dimming logic
├── Plugin.cs
├── PluginServiceRegistrator.cs
├── build.yaml
└── Jellyfin.Plugin.GoveeLights.csproj
```

Plugin ID: `6f1c1a2e-4b0d-45c8-9e57-3e2d8a7b9c10`

Build with .NET SDK 10:

```powershell
dotnet restore src/Jellyfin.Plugin.GoveeLights/Jellyfin.Plugin.GoveeLights.csproj
dotnet build src/Jellyfin.Plugin.GoveeLights/Jellyfin.Plugin.GoveeLights.csproj -c Release --no-restore
powershell -ExecutionPolicy Bypass -File .\build.ps1 -SkipRestore
```

`build.ps1` builds the plugin and creates the installation package in `dist/`.

The repository files are maintained alongside the source:

- `manifest.json` – the Jellyfin plugin repository manifest.
- `docs/govee-lights-banner.png` – the plugin image used in the Jellyfin catalog.
- `tools/update-repository.ps1` – regenerates `manifest.json` with the current version, MD5 checksum and GitHub URLs.

After building a new package, update the repository manifest:

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\update-repository.ps1
```

The script uses `https://github.com/JonathanNet/jellyfin-plugin-govee-lights` by default. Pass `-RepositoryUrl` if you publish under a fork or another repository. Commit `manifest.json` and `dist/` so the raw URLs in the manifest exist.

## License

This project is licensed under the **GNU General Public License v3.0 only** (`GPL-3.0-only`), in line with Jellyfin's plugin license terms. See [LICENSE](LICENSE).

---

# Govee Lights til Jellyfin Server 12

**Dansk** | [English](#govee-lights-for-jellyfin-server-12)

Et lokalt Jellyfin-plugin, der dæmper Govee-lys, når en valgt bruger – og eventuelt en bestemt Jellyfin-enhed – afspiller, og gendanner lysstyrken, når brugeren pauser eller stopper.

Alt kommunikerer direkte med Govee-enhederne på dit lokale netværk via **Govee LAN API (UDP)**. Der er ingen cloud-konto, API-nøgle eller internetadgang involveret.

Konfigurationssiden findes på **dansk** og **engelsk** og følger Jellyfins sprogvalg.

![Govee Lights konfigurationsside](docs/configuration-page.png)

## Funktioner

- Vælg Jellyfin-bruger, valgfri Jellyfin-klient (f.eks. **Soveværelse › Wholphin 1.1.2…**) og Govee-enhed via LAN-scan eller manuel IP-adresse.
- Begræns en regel til én bestemt Jellyfin-enhed, så kun afspilning fra f.eks. soveværelsets Wholphin-klient dæmper lyset.
- Dæmp til en valgt lysstyrke under afspilning.
- Gendan den tidligere lysstyrke ved pause eller stop.
- Blød dæmpning/gendannelse via en serie af LAN-kommandoer.
- Kort forsinkelse før gendannelse, så pause → afspil eller næste afsnit ikke giver et blink.
- Flere regler pr. bruger og flere brugere pr. enhed. Enheden gendannes først, når ingen tilknyttede brugere afspiller.
- "Test enhed" i dashboardet viser, om enheden svarer, og om lyset er tændt.
- Dansk og engelsk konfigurationsside, som følger Jellyfins sprogvalg.
- Gendanner lyset, hvis plugin'et deaktiveres, eller Jellyfin lukkes kontrolleret.
- Kun administratorer kan kalde plugin'ets API-endpoints.

## Krav

- **Jellyfin Server 12.x** (testet på 12.4.0; plugin'et er bygget mod 12.0.0 og har `targetAbi: 12.0.0.0`).
- En Govee-enhed, hvor **LAN Control** er slået til i Govee Home-appen.
- Jellyfin-serveren og Govee-enheden skal være på samme lokale netværk.
- UDP-portene **4001, 4002 og 4003** skal kunne bruges. Jellyfin skal især kunne lytte på **UDP 4002**.
- En fast IP eller DHCP-reservation til Govee-enheden anbefales.

Kører Jellyfin i Docker, skal containeren have adgang til LAN'ets UDP-trafik. Det virker typisk med `network_mode: host` (Linux) eller en macvlan-opsætning. Almindelig bridge-netværk kan blokere multicast-scanning og give forkerte IP-adresser.

Ikke alle Govee-modeller understøtter LAN API. Tjek Govees liste over understøttede modeller, hvis enheden ikke svarer.

## Installation

### Fra et Jellyfin-plugin-repository

1. Gå til **Dashboard → Plugins → Repositories**, og tryk på **+**.
2. Skriv et navn, for eksempel `Govee Lights`, og denne repository-URL:

   ```text
   https://raw.githubusercontent.com/JonathanNet/jellyfin-plugin-govee-lights/main/manifest.json
   ```

3. Gem, og åbn fanen **Catalog**. **Govee Lights** vises under **General** med sit eget billede.
4. Installer version `1.0.0.0`, og genstart Jellyfin, når du bliver bedt om det.

Repository-filerne ligger i det offentlige GitHub-repository [JonathanNet/jellyfin-plugin-govee-lights](https://github.com/JonathanNet/jellyfin-plugin-govee-lights). Jellyfin skal kunne nå `raw.githubusercontent.com`.

### Fra den medfølgende pakke

1. Stop Jellyfin.
2. Find Jellyfins plugin-mappe:
   - Windows (installer): `C:\ProgramData\Jellyfin\Server\plugins\`
   - Linux (pakke): `/var/lib/jellyfin/plugins/`
   - Docker: `/config/plugins/`
3. Opret mappen `plugins/Govee Lights`, hvis den ikke findes, og udpak **indholdet** af `Jellyfin.Plugin.GoveeLights_1.0.0.0.zip` i mappen, så stien bliver:

   ```text
   plugins/Govee Lights/Jellyfin.Plugin.GoveeLights.dll
   ```

   Zip-filen har filerne i roden. Du kan også selv oprette mappen `Govee Lights` og kopiere `dist/Jellyfin.Plugin.GoveeLights.dll` ind i den.
4. Start Jellyfin.
5. Gå til **Dashboard → Plugins → Govee Lights** og åbn indstillingerne.

### Fra kildekoden

Kræver .NET SDK 10.

```powershell
dotnet build src/Jellyfin.Plugin.GoveeLights/Jellyfin.Plugin.GoveeLights.csproj -c Release
```

eller:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Hvis PowerShell ikke må køre usignerede scripts på maskinen, kan `-ExecutionPolicy Bypass` bruges som vist. Scriptet kan også bare springes over og `dotnet build`-kommandoen ovenfor bruges i stedet.

Den byggede DLL ligger herefter i `src/Jellyfin.Plugin.GoveeLights/bin/Release/net10.0/Jellyfin.Plugin.GoveeLights.dll` og kopieres til plugin-mappen som beskrevet ovenfor.

## Opsætning

1. Åbn **Dashboard → Plugins → Govee Lights**.
2. Lad **Aktivér Govee Lights** være slået til.
3. Vælg overgangstid og forsinkelse før gendannelse (standarderne passer de fleste).
4. Tryk på **Scan efter enheder**. Enheder med LAN Control slået til vises i reglernes enhedsliste.
5. Tryk på **Tilføj regel** eller brug en eksisterende regel:
   - Vælg **Jellyfin-bruger**.
   - Vælg eventuelt **Jellyfin-enhed (valgfri)**. Vælg f.eks. `Soveværelse › Wholphin 1.1.2-0-gc530f5c5` for kun at reagere på netop den klient. Lad den stå på `Alle Jellyfin-enheder` for at reagere på alle brugerens enheder.
   - Vælg **Govee-enhed**.
   - Vælg **Dæmp til** (standard 20 %) og **Gendan til** (standard 100 %).
   - Lad **Regel aktiv** være slået til.
6. Tryk på **Test enhed** for at kontrollere forbindelsen. Knappen ændrer ikke lyset.
7. Tryk på **Gem**.

Hvis en enhed ikke findes ved scanning, så vælg **Indtast IP manuelt…** i en regel og skriv enhedens IPv4-adresse. Brug **Test enhed** til at kontrollere, at Jellyfin kan få svar fra den.

Listen under **Jellyfin-enhed (valgfri)** kommer fra Jellyfins kendte enheder og vises som `Enhedsnavn › Appnavn version`, fx `Soveværelse › Wholphin 1.1.2-0-gc530f5c5`. Det er den samme enhedsbetegnelse, som Jellyfin viser under **Dashboard → Devices**.

### Indstillinger

| Indstilling | Betydning |
|---|---|
| **Aktivér Govee Lights** | Slår al dæmpning fra/til. Slås den fra, mens et lys er dæmpet, gendannes lyset straks. |
| **Overgangstid (ms)** | Hvor lang tid dæmpning og gendannelse tager. `0` er øjeblikkeligt. Anbefalet: `800`. |
| **Forsinkelse før gendannelse (ms)** | Ventetid efter pause/stop, før lyset gendannes. Undgår blink ved næste afsnit eller episode. Anbefalet: `750`. |
| **Dæmp kun, når lyset er tændt** | Plugin'et spørger enheden om status først og springer dæmpning over, hvis enheden melder "slukket". Hvis enheden ikke svarer på status, dæmpes den alligevel. |
| **Gendan den tidligere lysstyrke** | Lysstyrken før dæmpning gemmes og gendannes. Kan den ikke aflæses, bruges reglens **Gendan til**. |

### Regler

Hver regel binder én Jellyfin-bruger (og eventuelt én bestemt Jellyfin-klient) til én Govee-enhed:

- **Jellyfin-enhed (valgfri)** begrænser reglen til afspilning fra netop den klient. Vælges `Alle Jellyfin-enheder`, gælder reglen for brugeren på alle klienter.
- **Dæmp til** bruges, mens brugeren afspiller.
- **Gendan til** bruges kun, hvis den tidligere lysstyrke ikke kunne aflæses.
- **Regel aktiv** kan slås fra uden at slette reglen.

Reglen reagerer kun, når både brugeren og – hvis valgt – Jellyfin-enheden matcher en aktiv afspilning. Afspiller den samme bruger på en anden klient, ændres lyset ikke.

Hvis flere regler peger på samme Govee-enhed, og flere af reglerne matcher samtidig, bruges den laveste **Dæmp til**-værdi. Enheden gendannes først, når ingen af de tilknyttede regler matcher længere.

## Sådan virker det

Plugin'et lytter på Jellyfins playback-events og læser de aktive sessioner. En session tæller som afspillende, når den har et aktuelt medie, og den ikke er sat på pause. Hver session sammenholdes med reglernes Jellyfin-bruger og eventuelle Jellyfin-enhed-id.

Belysningen styres med Govees LAN-protokol:

- `239.255.255.250:4001` bruges til at sende scan-forespørgsler.
- Lokal UDP-port `4002` bruges til svar fra enhederne.
- UDP-port `4003` på enheden bruges til `devStatus` og `brightness`.

Plugin'et spørger typisk enheden om dens aktuelle tilstand (`devStatus`) før dæmpning. Hvis enheden svarer, gemmes den oprindelige lysstyrke. Under afspilning sendes en serie brightness-kommandoer til den ønskede værdi. Ved pause eller stop sendes den omvendte serie tilbage til den gemte værdi. Den sidste værdi sendes to gange, fordi UDP ikke har kvitteringer.

Plugin'et ændrer ikke farve, scenarier eller tænd/sluk. Det justerer kun lysstyrken.

## Fejlfinding

### Ingen enheder bliver fundet ved scanning

- Kontroller, at **LAN Control** er slået til i Govee Home for den enkelte enhed.
- Kontroller, at enheden er på samme netværk/VLAN som Jellyfin.
- Prøv at indtaste enhedens IP manuelt og tryk **Test enhed**.
- Hvis Jellyfin kører i Docker, så kontroller netværkstilstanden (host/macvlan).
- Vent et par sekunder og prøv scanningen igen; UDP-scanning er bedst-effort.

### "Jellyfin kunne ikke lytte på UDP-port 4002"

Et andet program på serveren bruger port 4002, for eksempel en anden Govee-integration. Luk det, og genstart Jellyfin. Brightness-styring kan stadig fungere, men scanning og statusforespørgsler virker ikke.

### Test enhed siger "Ingen svar"

- Kontroller IP-adressen.
- Kontroller, at LAN Control er slået til.
- Nogle Govee-modeller svarer ikke på `devStatus`, selvom de kan styres. Plugin'et dæmper stadig, men kan ikke aflæse den tidligere lysstyrke og bruger derfor reglens **Gendan til**.

### Lyset bliver ikke dæmpet

Se Jellyfins log under **Dashboard → Logs**, og søg efter `Govee`. Der logges blandt andet `Dimmed Govee device ...` og `Restored Govee device ...`.

Kontroller også, at brugeren i reglen er den samme bruger, som afspiller, og at afspilningen ikke står på pause. Har reglen en **Jellyfin-enhed** valgt, skal afspilningen komme fra netop den klient. Hvis klienten er blevet geninstalleret eller har fået nyt enheds-id, så vælg enheden igen i reglen og gem.

### Lyset forbliver dæmpet efter en genstart

Ved en kontrolleret lukning af Jellyfin gendanner plugin'et lyset. Ved et hårdt nedbrud, en strømafbrydelse eller en dræbt proces kan plugin'ets midlertidige tilstand gå tabt. I så fald skal lyset gendannes manuelt i Govee Home, eller Jellyfin kan genstartes og afspilningen startes/stoppes igen.

## Begrænsninger

- Kun lysstyrke (1–100). Farve, scener, segmenter og tænd/sluk understøttes ikke.
- Govee LAN API er UDP uden garanti for levering. Sjældne tabte kommandoer kan forekomme.
- Enheder uden LAN API kan ikke styres.
- Plugin'et er til Jellyfin 12.x. Det kan ikke indlæses i Jellyfin 10.11 eller ældre.
- Hvis flere Jellyfin-servere styrer den samme enhed, kan de overskrive hinandens lysstyrke.
- Tilstanden huskes kun i hukommelsen; kun en kontrolleret nedlukning gendanner automatisk.
- En Jellyfin-enhedsbegrænsning bruger Jellyfins enheds-id. Geninstallerer man klienten, får den typisk et nyt id, og reglen skal opdateres.

## Udvikling

Projektet indeholder:

```text
src/Jellyfin.Plugin.GoveeLights/
├── Api/                          # Admin-API til scan og test
├── Configuration/                # Konfigurationsmodel og dashboard-side
├── Govee/                        # Govee LAN-klient og protokolmodeller
├── Services/                     # Playback-watcher og dæmpningslogik
├── Plugin.cs
├── PluginServiceRegistrator.cs
├── build.yaml
└── Jellyfin.Plugin.GoveeLights.csproj
```

Plugin-ID: `6f1c1a2e-4b0d-45c8-9e57-3e2d8a7b9c10`

Byg med .NET SDK 10:

```powershell
dotnet restore src/Jellyfin.Plugin.GoveeLights/Jellyfin.Plugin.GoveeLights.csproj
dotnet build src/Jellyfin.Plugin.GoveeLights/Jellyfin.Plugin.GoveeLights.csproj -c Release --no-restore
powershell -ExecutionPolicy Bypass -File .\build.ps1 -SkipRestore
```

`build.ps1` bygger plugin'et og opretter installationspakken i `dist/`.

Repository-filerne vedligeholdes sammen med kildekoden:

- `manifest.json` – Jellyfin-plugin-repositoryets manifest.
- `docs/govee-lights-banner.png` – plugin-billedet, som bruges i Jellyfin-kataloget.
- `tools/update-repository.ps1` – opdaterer `manifest.json` med aktuelt versionsnummer, MD5-checksum og GitHub-URL'er.

Når du har bygget en ny pakke, så opdater repository-manifestet:

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\update-repository.ps1
```

Scriptet bruger `https://github.com/JonathanNet/jellyfin-plugin-govee-lights` som standard. Brug `-RepositoryUrl`, hvis du udgiver under en fork eller et andet repository. Commit `manifest.json` og `dist/`, så raw-URL'erne i manifestet findes.

## Licens

Dette projekt er licenseret under **GNU General Public License v3.0 only** (`GPL-3.0-only`), i overensstemmelse med Jellyfins plugin-licensbetingelser. Se [LICENSE](LICENSE).
