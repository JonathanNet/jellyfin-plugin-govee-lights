# Govee Lights for Jellyfin Server 12

**English** | [Dansk](#govee-lights-til-jellyfin-server-12)

![Govee Lights](docs/govee-lights-banner.png)

A Jellyfin plugin that controls Govee lights while a selected user – and optionally a selected Jellyfin device – is playing. Each rule can use the local **Govee LAN API (UDP)**, or optional **Govee Cloud** actions, and can be limited to a time-of-day window. LAN is the default and needs no cloud account or API key: rules can dim, set a color or color temperature, activate a locally supported scene, or turn the device off, and the previous state is restored when the user pauses or stops. An optional Govee Developer API key adds cloud actions for compatible devices: separate main-light and background-ring (top/bottom) power, fan power, Govee Home scenes, and color temperature. Every rule can also be tested from the configuration page without starting playback.

All LAN traffic goes directly to the devices on your local network. Cloud actions use only Govee's official Developer API, and the API key is sent only to that API. The key is stored in Jellyfin's plugin configuration. See [Govee Cloud (optional)](#govee-cloud-optional) and [Limitations](#limitations).

The configuration page follows Jellyfin's interface language and is available in **English** and **Danish**.

![Govee Lights configuration page](docs/configuration-page-en.png)

## Features

- **LAN by default, with no cloud account or API key required.** Choose a Jellyfin user, an optional Jellyfin client (for example **Bedroom › Wholphin 1.1.2…**) and a Govee device found by LAN scan or entered manually by IP address.
- Restrict a rule to one Jellyfin device so only playback from, for example, the bedroom Wholphin client affects the light.
- LAN actions per rule: **Dim brightness**, **Set color**, **Set color temperature**, **Use local scene**, and **Turn off**.
- Dim to a chosen brightness while playing, apply an RGB color at that brightness, or set a color temperature (Kelvin) at that brightness.
- Optionally limit any rule to a time-of-day window, such as **13:00–22:00**. Windows use the configured time-window time zone (Jellyfin server local time by default), support overnight ranges, and activate/restore automatically at their boundaries.
- Activate a locally supported scene. Local scene support is experimental and depends on the device and firmware.
- Turn a LAN-controlled device off while playing; the previous power state is restored when playback pauses or stops.
- Restore the previous brightness and, for advanced LAN actions, the previous color, color temperature or power state when it can be read.
- Smooth brightness dimming and restoration through a series of LAN commands.
- A short delay before restoration avoids flicker on pause → play or when moving to the next episode.
- Multiple rules per user and multiple users per light. The light is restored only when none of the matching rules is active. Conflicts between different actions are resolved with fixed priorities, described under [Rules](#rules).
- **Optional Govee Cloud mode.** Add a Govee Developer API key to select compatible cloud devices from your Govee account and expose only the capabilities each device reports.
- Cloud actions per rule: a **Govee Home scene**, **color temperature**, or power toggles for the **main light**, **background ring**, and **fan**.
- Per-rule cloud restore behavior: **Previous state (fallback: opposite)**, **On**, **Off**, or **Leave as is** for cloud power actions. Cloud scenes restore Govee-reported power, brightness, and color when possible. Cloud color temperature changes only the color temperature and restores the reported color and power state; a main light reported off stays off.
- Refresh cloud devices, test a cloud device's reported state, and see clear error messages. The plugin backs off and retries when Govee reports rate limits.
- **Test device** shows whether a LAN device responds and whether it is on, or the cloud-reported state for a cloud device.
- **Test rule** applies one rule's current, possibly unsaved, action for about 3 seconds and restores the previous state. It reports when the rule is inactive or outside its time window; cloud power tests restore even when the rule is set to **Leave as is**.
- **GoveeLights** in the left sidebar under **Plugins** opens the configuration page directly.
- English and Danish configuration page, following Jellyfin's interface language.
- Restores changed lights when the plugin is disabled or Jellyfin is shut down gracefully.
- Only administrators can call the plugin's API endpoints.

## Requirements

- **Jellyfin Server 12.x** (tested on 12.4.0; built against 12.0.0 with `targetAbi: 12.0.0.0`).
- A Govee device with **LAN Control** enabled in the Govee Home app.
- Jellyfin and the Govee device must be on the same local network.
- UDP ports **4001, 4002 and 4003** must be available. Jellyfin must be able to listen on **UDP 4002** in particular.
- A static IP or DHCP reservation for the Govee device is recommended.

If Jellyfin runs in Docker, the container needs access to the LAN's UDP traffic. This usually works with `network_mode: host` (Linux) or a macvlan setup. A normal bridge network may block multicast discovery and produce incorrect IP addresses.

Not all Govee models support the LAN API. Check Govee's list of supported models if a device does not respond.

### Optional Govee Cloud requirements

Only needed if you want cloud actions. LAN rules keep working without them.

- A **Govee Developer API key** from the Govee Home app: **Profile → Settings → Apply for API Key**. Govee sends the key by email; only one key per account is valid, and applying for a new key invalidates the previous one.
- Outbound HTTPS from the Jellyfin server to `openapi.api.govee.com`.
- The Govee cloud device must be online and expose the capabilities used by your rules. Cloud actions appear in the rule editor only when the selected device advertises them.
- Govee's API rate limits apply. The plugin caches device and scene data and backs off when Govee reports a rate limit.
- The API key is stored in Jellyfin's plugin configuration, which is plaintext XML on the Jellyfin server. Protect access to the server and its configuration files.

## Installation

### From a Jellyfin plugin repository

1. Go to **Dashboard → Plugins → Repositories** and click **+**.
2. Enter a name, for example `Govee Lights`, and this repository URL:

   ```text
   https://raw.githubusercontent.com/JonathanNet/jellyfin-plugin-govee-lights/main/manifest.json
   ```

3. Save and open the **Catalog** tab. **Govee Lights** appears under **General** with its own image.
4. Install version `1.6.0.0` and restart Jellyfin when prompted.

The repository files are served from the public GitHub repository [JonathanNet/jellyfin-plugin-govee-lights](https://github.com/JonathanNet/jellyfin-plugin-govee-lights). Jellyfin must be able to reach `raw.githubusercontent.com`.

After restarting, open **GoveeLights** in the left sidebar under **Plugins**.

### From the provided package

1. Stop Jellyfin.
2. Locate Jellyfin's plugin folder:
   - Windows (installer): `C:\ProgramData\Jellyfin\Server\plugins\`
   - Linux (package): `/var/lib/jellyfin/plugins/`
   - Docker: `/config/plugins/`
3. Create the folder `plugins/Govee Lights` if it does not exist, then extract the **contents** of `Jellyfin.Plugin.GoveeLights_1.6.0.0.zip` into that folder so the path becomes:

   ```text
   plugins/Govee Lights/Jellyfin.Plugin.GoveeLights.dll
   ```

   The zip is flat at the root. You can also create the `Govee Lights` folder yourself and copy `dist/Jellyfin.Plugin.GoveeLights.dll` into it.
4. Start Jellyfin.
5. Open **GoveeLights** in the left sidebar under **Plugins**, or go to **Dashboard → Plugins → Govee Lights**, and open the settings.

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

1. Open **GoveeLights** in the left sidebar under **Plugins**, or go to **Dashboard → Plugins → Govee Lights**.
2. Keep **Enable Govee Lights** enabled.
3. Choose **Fade duration (ms)** and **Restoration delay (ms)** (the defaults work for most setups).
4. For LAN devices, click **Scan for devices**. Devices with LAN Control enabled appear in the rule's device list.
5. For Govee Cloud devices (optional), apply for a Govee Developer API key in Govee Home: **Profile → Settings → Apply for API Key**. Govee emails the key to your Govee account's address. Paste it into **Govee Developer API key** and click **Save**. Compatible cloud devices are then loaded automatically; **Refresh cloud devices** reloads them. See [Govee Cloud (optional)](#govee-cloud-optional).
6. Click **Add rule** or edit an existing rule:
   - Choose **Jellyfin user**.
   - Optionally choose **Jellyfin device (optional)**. Select, for example, `Bedroom › Wholphin 1.1.2-0-gc530f5c5` to react only to that client. Leave it on **All Jellyfin devices (no restriction)** to react to all of the user's devices.
   - Choose **Govee device**. LAN devices are under **Local network**; cloud devices are under **Govee Cloud**, shown as `Govee Home name · model · Govee Cloud`.
   - Expand **Advanced: action, color, temperature, scene and power** and choose an **Advanced action**:
     - LAN actions: **Dim brightness**, **Set color**, **Set color temperature**, **Use local scene**, **Turn off**.
     - Cloud actions: **Govee Home scene**, **Color temperature**, **Main light: off/on**, **Background ring: off/on**, **Fan: off/on**. Only actions advertised by that device are offered.
     - **Main light**, **Background ring**, and **Fan** are separate power toggles; they switch that component on or off, not its brightness or color. **Govee Home scene** activates a scene from your Govee account. **Color temperature** is offered only when Govee reports color-temperature support for the device; it changes only the color temperature and leaves brightness alone.
   - For **Dim**, **Color**, and **Set color temperature**, set **Dim to (%)**. For **Color**, pick the color; for **Set color temperature**, enter a Kelvin value from 1000 to 10000; for **Use local scene**, choose one of the locally supported scenes. For cloud power actions choose **Restore after playback**; for a cloud **Govee Home scene**, choose a scene. For LAN rules and cloud scenes, **Restore to (%)** is the fallback brightness.
   - For LAN Dim, Color and Color temperature, **Dim to (%)** is the brightness while playing (default 20%). **Restore to (%)** is the fallback brightness (default 100%).
   - Optionally enable **Only during a time window** and enter **Active from** and **Active to**. Times use the server's local 24-hour clock. The start is included, the end is excluded, a start later than the end spans midnight, and equal times mean all day.
   - Keep **Rule active** enabled.
7. Click **Test device** to check the connection. It does not change the light or fan. For a LAN device it shows whether the device responds; for a cloud device it shows Govee's reported online state, whole-device power, and brightness. Cloud test results can reflect a delayed state. Each rule also has a **Test rule** button that applies the rule's current settings for about 3 seconds and restores the previous state; see [Testing a rule](#testing-a-rule).
8. Click **Save**.

If a LAN device is not found during scanning, select **Enter IP manually…** in a rule and enter the device's IPv4 address. A cloud device that is not listed is either not returned for that account's key or does not advertise a supported action.

The list under **Jellyfin device (optional)** comes from Jellyfin's known devices and is shown as `Device name › App name version`, for example `Soveværelse › Wholphin 1.1.2-0-gc530f5c5`. This is the same device label that Jellyfin shows under **Dashboard → Devices**.

### Govee Cloud (optional)

Cloud mode is optional. It uses only Govee's official Developer API at `https://openapi.api.govee.com/router/api/v1/` with the `Govee-API-Key` header. LAN rules keep working without a Govee account or API key.

- **API key.** Apply in Govee Home (**Profile → Settings → Apply for API Key**). Govee emails the key to the address registered with your Govee account. Each account has one valid key at a time; applying for a new key invalidates the previous one. Paste the current key into **Govee Developer API key** and click **Save**. Save a changed key before using **Refresh cloud devices**.
- **Storage and privacy.** The key is stored in plaintext in Jellyfin's plugin configuration XML on the server and is sent only to Govee's official API. It is not written to Jellyfin logs. Restrict access to the Jellyfin server and its configuration files. A test-only base-URL override for development is described under [Development](#development).
- **Compatible devices.** After Save, the page asks Govee for the account's devices and shows only those that advertise at least one supported action (power toggles, scenes, or color temperature). The actions offered for a rule depend on the selected device's capabilities. Clicking **Refresh cloud devices** bypasses the device cache and reloads the list and scenes.
- **Available cloud actions (per rule):**
  - **Govee Home scene** – activates a scene returned by Govee for that device. The plugin merges static scenes from the device list with dynamic scenes from Govee's scene endpoint and removes duplicates with the same type, instance, and value.
  - **Color temperature** – sets Govee's global `colorTemperatureK` when the device advertises it. The plugin reads and stores the reported whole-device power, main-light state, color temperature, and RGB color before applying it. With **Act only when the light is on** enabled, the rule is skipped when Govee reports the device off or the main light off (when that component is reported). On pause/stop it restores the reported power and color (the reported color temperature, or RGB when no temperature is reported); if the main light was off, it turns the main light back off rather than sending a color command. It does not change brightness.
  - **Main light: on/off**, **Background ring: on/off**, **Fan: on/off** – set the power of that separate component when the device advertises the corresponding switch.
- **Not offered in cloud mode by this plugin:** per-zone brightness, color or color temperature, fan speed, reverse airflow, segment control, DIY scenes, and snapshots.
- **Caching and rate limits.** Device lists and scenes are cached for about 5 minutes and state readback for 2 seconds. Before a rule is applied, its device state is requested fresh instead of using that state cache. The plugin spaces control commands per device by at least 550 ms and backs off when Govee reports rate limits, honoring `Retry-After` when supplied. See Govee's published rate limits.

**Govee's state readback can be delayed or stale.** In testing with an H1310, the main-light toggle physically turned the light on and off, while `device/state` kept reporting the old main-light value for many seconds and was still stale immediately after restore; Govee's reported power, brightness, and color later converged. Govee does not report the active Govee Home scene. Therefore:

- The plugin restores the state it read when the rule became active, not from a readback taken after the action. If the initial state for a component is unavailable, **Previous state (fallback: opposite)** restores the opposite of the applied action. Choose **On**, **Off**, or **Leave as is** under **Restore after playback** for a predictable restore that does not depend on Govee's readback.
- **Act only when the light is on** for cloud color-temperature and scene rules checks Govee's whole-device power and the reported main-light state. Other cloud actions use the whole-device power state. On H1310-style fixtures whole-device power can mean the fixture has power rather than that a particular light zone is lit, so power-toggle rules for another component can still run while the main light is off.
- Wait for Govee's state to catch up before treating **Test device** or Govee Home as an authoritative check immediately after a cloud rule.
- Cloud color temperature is offered only when Govee reports the `colorTemperatureK` capability. The action changes only color temperature; brightness stays as it is. If the main light is off and **Act only when the light is on** is disabled, the color-temperature command may wake the light; on pause/stop the plugin restores the main light to off. The UI accepts 1000–10000 K, but Govee or the device may clamp or reject values outside the model's supported range.

### Settings

| Setting | Meaning |
|---|---|
| **Enable Govee Lights** | Turns all LAN and cloud rules on or off. If turned off while a rule has changed a light, the plugin restores it. |
| **Fade duration (ms)** | Fade time for LAN brightness changes and restores. `0` is instant. Recommended: `800`. Cloud controls do not fade. |
| **Restoration delay (ms)** | Wait time after pause/stop before LAN or cloud state is restored. Avoids flicker at the next episode. Recommended: `750`. |
| **Act only when the light is on** | Skips a rule while the device reports off. For LAN, this uses the LAN state. For cloud color-temperature and scene rules, a reported main-light-off state also counts as off; other cloud actions use Govee's whole-device power state. When disabled, LAN Dim/Color/Color temperature/Scene and cloud actions are applied even if the device reports off and may turn it on. When enabled, a LAN rule waits for a fresh status answer if the device does not respond instead of acting on a cached on state; disable this option to control a LAN device that never answers status queries. On H1310-style fixtures, Govee's whole-device power can mean the fixture has power rather than that a particular light zone is lit. |
| **Restore previous brightness** | Restores the brightness from before the rule on pause/stop for LAN rules and cloud scenes. For LAN Color, Color temperature and Scene, the previous color/color temperature is also restored when it can be read; LAN Turn off restores the previous power state. Cloud scenes restore Govee-reported whole-device power, brightness, and color temperature or RGB when available; the active scene itself is not restored. A main light reported off is restored to off. Cloud color temperature restores the reported color and power state without changing brightness, except that an off main light is restored to off without a color command. If brightness cannot be read for a LAN rule or cloud scene, the rule's **Restore to (%)** is used. |
| **Time zone for rule time windows** | The time zone used by every rule's **Only during a time window** setting. **Server local time (default)** uses Jellyfin's server clock. Choose your own IANA time zone, for example `Europe/Copenhagen`, when the server runs in UTC or another time zone. The window includes its start time and excludes its end time; overnight windows are supported. |
| **Govee Developer API key** | Optional key for cloud rules. Stored in Jellyfin's plugin configuration and sent only to the official Govee API. |
| **Refresh cloud devices** | Reloads compatible cloud devices and their scenes for the saved API key. Save a changed key first. |

### Rules

Each rule connects one Jellyfin user (and optionally one Jellyfin client) to one Govee device using either LAN or Govee Cloud. LAN and cloud rules run in separate services and are not coordinated with each other.

Each rule can optionally be limited to a time-of-day window. The window is evaluated in the configured time-window time zone (Jellyfin server local time by default). The start time is inclusive and the end time is exclusive; a start later than the end spans midnight (for example 22:00–06:00), and equal start and end times mean all day. Outside the window the rule is inactive, so any state it applied is restored; it becomes active automatically when the window opens if playback is still in progress. The plugin rechecks rules about every two seconds, so a boundary can take a few seconds to take effect. If the server runs in UTC, select your local zone, for example `Europe/Copenhagen`, under **Time zone for rule time windows**.

The rule only reacts when both the user and – if selected – the Jellyfin device match an active, unpaused playback session. If the same user plays on another client, the light is not changed by that rule.

#### Testing a rule

Each rule has a **Test rule** button. It applies the rule's action for about 3 seconds, then restores the previous state. It uses the fields currently shown in the editor, including unsaved changes, and does not save the rule or start, pause, or stop playback.

- Tests work even if **Rule active** is off, the plugin is disabled, or the rule is outside its time window; the result notes which of these applies. **Act only when the light is on** is still honored, so a test can be skipped when the device reports off or unavailable.
- A test is refused while the target device is already controlled by an active rule or another test. The test runs in the LAN or cloud service that owns the device and holds that service's rule loop while it runs, so other rules on that service may be delayed briefly.
- The previous state is always restored. For cloud power actions this applies even if the rule's restore setting is **Leave as is**. Cloud tests use the saved API key, so save a changed key first. LAN tests use the saved global fade and **Act only when the light is on** options.
- The test does not simulate Jellyfin playback or check the rule's user and client match. Use **Test device** when you only want to check the connection.

#### LAN rules

A **LAN rule** uses a device under **Local network** and reacts while the user is playing:

- **Dim brightness** dims to **Dim to (%)**.
- **Set color** applies the chosen RGB color at **Dim to (%)**.
- **Set color temperature** applies the chosen Kelvin value at **Dim to (%)**. The UI accepts 1000–10000 K; Govee or the device may clamp or reject values outside the model's supported range.
- **Use local scene** activates the chosen locally supported scene. The scene controls its own brightness.
- **Turn off** turns the device off while the rule is active; the previous power state is restored on pause or stop.

**Dim to (%)** is used by Dim, Color and Color temperature. **Restore to (%)** is the fallback brightness when the previous brightness cannot be read. **Rule active** can be turned off without deleting the rule.

When several LAN rules target the same device and match at the same time:

1. **Turn off** wins over **Use local scene**, which wins over **Set color**, which wins over **Set color temperature**, which wins over **Dim brightness**.
2. Within Set color, Set color temperature and Dim brightness, the lowest **Dim to (%)** wins.
3. Within Scene and Turn off, the first matching rule in the list wins.

The LAN state is restored only when none of the matching LAN rules is active.

Local scenes are offered for devices with a known local scene set (this version lists H1310, H612A and H6004). Local scene support is experimental and depends on the device's firmware. The full Govee Home scene library, DIY scenes and snapshots are not available over LAN; they require the Govee Home app, or the optional cloud mode for Govee Home scenes. The active scene cannot be read over LAN, so restoration uses the previous color and brightness instead of the scene itself.

#### Cloud rules

A **cloud rule** uses a device under **Govee Cloud** and requires a Govee Developer API key. Only actions advertised by the selected device are offered:

- **Main light: on/off**, **Background ring: on/off**, and **Fan: on/off** set that component's power. Choose **Restore after playback**:
  - **Previous state (fallback: opposite)** restores the component state Govee reported when the rule was applied. If that component's state was not reported, it restores the opposite of the applied action.
  - **On** and **Off** always restore to that state. **Leave as is** sends no restore for that target.
- **Govee Home scene** activates the selected scene. Before activation the plugin saves Govee's reported whole-device power, main-light state, brightness, color temperature, and RGB color. On pause/stop it restores power to the reported state, uses the reported color temperature (or RGB when no temperature is reported), and restores the reported brightness when **Restore previous brightness** is enabled; otherwise it uses the rule's **Restore to (%)**. If the main light was reported off, it is switched back off after the other state is restored. Govee does not report the active scene, so the active scene itself is not restored.
- **Color temperature** sets Govee's global color temperature in Kelvin. The action is offered only when the device advertises color-temperature support. It does not change brightness. Before applying it the plugin saves Govee's reported whole-device power, main-light state, color temperature, and RGB color. With **Act only when the light is on** enabled, the rule is skipped when Govee reports the device or main light off. On pause/stop it restores the reported power and color (the reported color temperature, or RGB when no temperature is reported), or returns the device to off when it was off at rule start. If the main light was reported off, it turns the main light back off rather than sending a color command.

When several cloud rules target the same device and match at once:

1. For each device and power component, if any active rule targets that component with an **off** action, off wins; otherwise the first active **on** action in the list is used. The chosen rule's **Restore after playback** setting applies. Different components are controlled independently.
2. For the device's scene slot, the first active cloud scene rule in the list is used.
3. For the device's color-temperature slot, the first active cloud color-temperature rule in the list is used.
4. Cloud scenes, cloud color temperature and cloud power rules are separate targets and can apply at the same time. Their commands may affect each other (for example, restoring a scene changes brightness and color). Avoid combining them for the same light when you need a predictable single result.
5. Cloud state is restored when no matching cloud rule remains active, when the plugin is disabled, or when Jellyfin shuts down gracefully.

Cloud state readback can be delayed, as described under [Govee Cloud (optional)](#govee-cloud-optional). Govee may keep reporting the old switch value after a component action, and the active scene is not reported. Use **On**, **Off**, or **Leave as is** when you need a predictable restore independent of Govee's readback. For cloud color-temperature and scene rules, **Act only when the light is on** also checks the reported main-light state; other cloud actions use Govee's whole-device power.

## How it works

The plugin listens for Jellyfin playback events and reads the active sessions. A session counts as playing when it has a current media item and is not paused. Each session is matched against the rules' Jellyfin user and optional Jellyfin device id.

Rules are re-evaluated on playback events and at least every two seconds, which also applies time-window boundaries.

A **Test rule** runs inside the same LAN or cloud service, using a temporary runtime state for one device. It is serialized with the normal rule loop: while the test is applied and restored, that service does not evaluate other rules. Tests are rejected while the target device already has an applied rule state.

The lighting is controlled with Govee's LAN protocol:

- `239.255.255.250:4001` is used to send scan requests.
- Local UDP port `4002` is used for responses from the devices.
- UDP port `4003` on the device is used for `devStatus`, `brightness`, `colorwc`, `turn`, and `ptReal` (local scenes).

Govee devices only answer `devStatus` for a limited time after a LAN scan. Before a state query, the plugin automatically sends a scan when the previous scan is older than about 10 seconds. This keeps **Act only when the light is on** and state restoration working.

When a rule first becomes active for a device, the plugin asks for its state and saves the previous power state, brightness, and color/temperature when available. It then applies the rule's action. Brightness changes are sent as a series of commands; color, color temperature, scene, and power commands are sent directly. When no matching rule remains, the plugin restores the saved state. When brightness is set or restored, the final value is sent twice because UDP has no acknowledgements.

The Govee LAN API cannot read the active scene. Restoration therefore uses the saved color and brightness, not the scene itself. The H1310 also does not reliably report its current RGB color over LAN: sending a color works, but `devStatus` may continue to report the previous color temperature. A previously colored state may therefore not be restored exactly on that model.

### Govee Cloud API

Cloud rules use only these endpoints of Govee's official Developer API at `https://openapi.api.govee.com/router/api/v1/`:

- `GET user/devices` – account devices and their capabilities.
- `POST device/state` – reported device state.
- `POST device/scenes` – dynamic scene list for a device.
- `POST device/control` – control commands.

Every request uses the `Govee-API-Key` header. The key is read from Jellyfin's plugin configuration and is never logged by the plugin. Device and scene lists are cached for about 5 minutes (with **Refresh cloud devices** bypassing the device cache), state response cache for 2 seconds, and control commands per device are spaced by at least 550 ms. The plugin does not subscribe to Govee's MQTT event stream; it reads state with `device/state`. Govee's `device/state` response can lag or omit separate switch states after a command, so restoration uses the state read before applying the rule and never depends on a post-action state read.

HTTP errors, top-level Govee `code` values other than 200, and HTTP 200 control responses with `capability.state.status = "failure"` are treated as failures. The plugin retries with backoff (5 seconds for general command errors, 30 seconds for an invalid device, 60 seconds for a missing/invalid key, 15 seconds when Govee is unreachable, and `Retry-After` or 30 seconds when rate-limited) and reports the classified error code in Jellyfin's log. A failed cloud rule is not marked as applied until a retry succeeds.

## Troubleshooting

### No devices are found during scanning

- Check that **LAN Control** is enabled in Govee Home for the individual device.
- Check that the device is on the same network/VLAN as Jellyfin.
- Try entering the device's IP manually and click **Test device**.
- If Jellyfin runs in Docker, check the network mode (host/macvlan).
- Wait a few seconds and scan again; UDP scanning is best-effort.

### "Jellyfin cannot listen on UDP port 4002"

Another program on the server is using port 4002, for example another Govee integration. Close it and restart Jellyfin. Light commands may still work, but scanning and status queries will not.

### Test device says "No response"

- Check the IP address.
- Check that LAN Control is enabled.
- The plugin automatically sends a scan before state queries, so a recent scan is not required from you. If a device does not answer `devStatus` while **Act only when the light is on** is enabled, the rule waits instead of acting on cached state. Disable that option to control such a device anyway; Dim, Color, Color temperature and Scene then use the rule's **Restore to (%)** value as the brightness fallback, and Turn off is skipped.

### A local scene has no effect

- Local scenes over LAN are experimental and use model-specific firmware scene codes. Try another scene; some devices or firmware versions ignore local scene commands.
- Full Govee Home scenes are available only through the optional [Govee Cloud mode](#govee-cloud-optional), and only for compatible cloud devices. DIY scenes and snapshots are not offered by this plugin.

### Govee Cloud rejects the API key or returns no devices

- The key must be a **Govee Developer API key**, not a Govee Home password or another token. Apply in Govee Home under **Profile → Settings → Apply for API Key** and use the key Govee emails to the Govee account's address.
- Govee allows one valid key per account. Applying for a new key invalidates the previous key. Copy the full, current key without spaces.
- After entering or changing the key, click **Save** before clicking **Refresh cloud devices**.
- If the page says no compatible cloud devices were returned, the account returned no device with a supported action. The plugin lists only devices that advertise a scene or separate component toggle.
- The Jellyfin server must be able to reach `openapi.api.govee.com` over HTTPS.

### A cloud rule does not change the device

- Check Jellyfin's log for `Failed to apply Govee cloud action`, the classified error code, and `retrying in ... seconds`.
- Check that the device is online and, if **Act only when the light is on** is enabled, that Govee reports the device as powered on and, for color-temperature and scene rules, that the main light is reported on. For H1310-style fixtures, whole-device power can be on while a particular light component is off; power-toggle rules for other components still use whole-device power.
- Verify that the selected cloud device advertises the chosen action. Only actions the device reports are offered.
- Govee may acknowledge a command with HTTP 200 and still report an error inside `capability.state`; the plugin now treats that as a failure and retries. Older logs without a retry after such a response should be upgraded.

### Cloud state or restore looks wrong

- Govee's `device/state` response can lag behind a switch command. The plugin restores the state it read before applying the rule, not a readback taken afterwards. If you need a predictable state independent of Govee's readback, choose **On**, **Off**, or **Leave as is** under **Restore after playback** for each cloud power rule.
- The active Govee Home scene is not reported by Govee, so the scene itself cannot be restored. Restoring a cloud scene restores Govee's reported whole-device power, brightness, and color temperature (or RGB) instead; a main light reported off is restored to off. Cloud color temperature restores a main light reported off to off without changing its hidden color.
- **Test device** for a cloud device reflects Govee's current state response and may be stale right after an action. Wait for Govee to update before using it as a check.
- LAN rules and cloud rules are separate and are not coordinated. If both target the same physical light, they may override each other.

### The time window does not match my local time

- Time windows use the zone selected under **Time zone for rule time windows**; **Server local time** is the default. This is not necessarily the browser's clock.
- If the server reports UTC (common in containers), select your local IANA zone in the plugin, for example `Europe/Copenhagen`, or set the container's `TZ` and restart it. Selecting the plugin zone does not require changing the server.
- A time window only limits **when** a rule is active. Inside the window an enabled rule still applies. If the light is off and should stay off, enable **Act only when the light is on**; with that option disabled, actions such as Dim, Color and Color temperature can turn an off light on.

### The light is not changed

Check Jellyfin's log under **Dashboard → Logs** and search for `Govee` or `Govee cloud`. LAN log messages include `Dimmed Govee device ...`, `Set Govee device ...`, `Activated local scene ...`, `Turned off Govee device ...` and `Restored Govee device ...`. Cloud log messages include `Set Govee cloud component ...`, `Restored Govee cloud component ...`, `Activated Govee Home scene ...`, `Restored previous light state ...`, and `Failed to apply Govee cloud action ...`.

Also check that the user in the rule is the user who is playing and that playback is not paused. If the rule has a **Jellyfin device (optional)** selected, playback must come from that client. If the client has been reinstalled or received a new device id, select the device again in the rule and save.

### The light stays changed after a restart

When Jellyfin is shut down gracefully, the plugin restores changed lights for both LAN and cloud rules. After a hard crash, power loss or a killed process, the plugin's temporary state may be lost. In that case, restore the light manually in Govee Home, or restart Jellyfin and start/stop playback again. Cloud rules do not persist their applied state between Jellyfin restarts.

## Limitations

- **LAN controls the whole light.** Over LAN the plugin cannot select the H1310's separate main light, background ring, fan, or per-zone brightness and color. In this plugin those H1310 component switches and Govee Home scenes are available only through optional cloud mode, and only when Govee advertises the action for the device. Segment control on other models is not implemented.
- **Cloud capabilities depend on Govee's API.** The plugin offers only the scene, color-temperature, and separate switch actions Govee reports. It does not offer per-zone brightness, color or color temperature, fan speed, reverse airflow, segment control, DIY scenes, or snapshots. The plugin does not subscribe to Govee's MQTT events; it reads `device/state`.
- **Cloud state readback may lag or be stale.** Govee may keep reporting a component's old switch value after a command (observed on H1310), and it does not report the active Govee Home scene. Restoration uses the state read when the rule started; if a value is missing, **Previous state (fallback: opposite)** uses the opposite of the action. Use **On**, **Off**, or **Leave as is** when you need a predictable restore.
- **Cloud scene restoration is approximate.** A **Govee Home scene** rule restores Govee's reported whole-device power, brightness, and color temperature (or RGB), not the active scene itself, which Govee does not expose.
- **Color temperature is global and model-dependent.** LAN and cloud color-temperature actions set Govee's global white color temperature, not a per-zone temperature. The editor accepts 1000–10000 K; the device or Govee may clamp or reject values outside the model's supported range. Cloud color temperature is offered only when Govee advertises `colorTemperatureK`, changes only color temperature, and restores the reported color and power state rather than brightness. A main light reported off is restored to off without a color command.
- **Time windows use the configured time zone.** Windows default to the Jellyfin server's local time; changing the server's time zone or clock changes when rules run. You can select another IANA time zone, such as `Europe/Copenhagen`, under **Time zone for rule time windows**. Rules are rechecked about every two seconds, so activation or restoration at a boundary can take a few seconds.
- **Rule tests are brief manual actions, not playback simulations.** They check the rule's current fields and apply/restore its action, but they do not check the Jellyfin user/client match or the time window (the result only reports those conditions). A test holds the LAN or cloud service's rule loop for the test duration, so other rules on that service may be delayed briefly, and it is refused if the device already has an active applied rule or test.
- **Cloud and LAN rules are independent.** If both target the same physical light they are not coordinated and may override each other. Cloud scene, cloud color temperature and cloud component power targets are also independent.
- **API key handling.** Cloud mode requires a Govee Developer API key, stored in plaintext in Jellyfin's plugin configuration XML. It is sent only to Govee's official API and is not logged by the plugin, but anyone with access to the server's configuration can read it.
- **Local scenes are experimental.** Only known local scene sets for some models (H1310, H612A, H6004) are offered over LAN. Full Govee Home scenes are available only in optional cloud mode, and only for compatible cloud devices. The active scene cannot be read over LAN, so LAN restoration is approximate. Not every firmware honors local scene commands.
- **LAN state readback varies by model.** Some devices do not answer `devStatus`; the H1310 does not reliably report its current RGB color over LAN. With **Act only when the light is on** enabled, a LAN rule waits when no fresh status is available instead of acting on cached on state; disable that option if you need to control a device that never answers status queries. Previous color and power restoration relies on the reported state and may fall back to the last reported color temperature or **Restore to (%)** brightness.
- **LAN power commands on combined devices.** On the H1310 and similar ceiling fans, the LAN power command may affect the whole fixture, not just the light. Test **Turn off** before relying on it. Fan speed and the two separate light sections are not controlled over LAN.
- **Rules on an off light.** If **Act only when the light is on** is disabled, LAN Dim/Color/Color temperature/Scene and cloud actions can turn an off light on. The plugin restores it when playback pauses or stops, but hidden color or brightness may not be fully restored when a main light was off. With **Act only when the light is on** enabled, cloud color-temperature and scene rules also treat a reported main-light-off state as off; other cloud rules still use Govee's whole-device power, which on H1310-style fixtures may be on while a particular light component is off.
- The Govee LAN API and Govee Cloud API both have rate/transport limits. LAN uses UDP without delivery guarantees; rare lost commands may occur. Govee Cloud is subject to Govee's published API rate limits and availability.
- Devices without the LAN API cannot be controlled over LAN.
- The plugin is for Jellyfin 12.x. It cannot be loaded in Jellyfin 10.11 or older.
- If several Jellyfin servers or the Govee Home app control the same device, they may overwrite each other's state.
- State is kept in memory only; only a graceful shutdown restores automatically. Applied cloud rule state is not persisted across restarts.
- A Jellyfin device restriction uses Jellyfin's device id. Reinstalling the client usually gives it a new id, and the rule must be updated.

## Development

The project contains:

```text
src/Jellyfin.Plugin.GoveeLights/
├── Api/                          # Admin API for scan, device and rule tests, cloud devices and scenes
├── Configuration/                # Configuration model and dashboard page
├── Govee/                        # Govee LAN and Cloud clients, protocol models
├── Services/                     # Playback watchers and LAN/cloud restoration logic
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
- `tools/update-repository.ps1` – regenerates `manifest.json` with the current version, MD5 checksum and GitHub URLs, while keeping previous releases.

After building a new package, update the repository manifest:

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\update-repository.ps1
```

The script uses `https://github.com/JonathanNet/jellyfin-plugin-govee-lights` by default. Pass `-RepositoryUrl` if you publish under a fork or another repository. Commit `manifest.json` and `dist/` so the raw URLs in the manifest exist.

The cloud client uses the official base URL `https://openapi.api.govee.com/router/api/v1/` by default. For development and testing only, set the environment variable `GOVEE_CLOUD_API_BASE_URL` to another absolute base URL (for example a local mock at `http://127.0.0.1:8765/router/api/v1/`) before starting Jellyfin. The plugin reads it at startup. Do not set it in production; remove it to use the official API.

## Third-party notices

The local scene code table is based on the open-source [govee-local-api](https://github.com/Galorhallen/govee-local-api) project, which is licensed under Apache-2.0. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Scene control is used experimentally. The optional Govee Cloud mode uses Govee's official Developer API under Govee's Developer API Terms of Service; no third-party code is included for cloud mode.

## License

This project is licensed under the **GNU General Public License v3.0 only** (`GPL-3.0-only`), in line with Jellyfin's plugin license terms. See [LICENSE](LICENSE).

---

# Govee Lights til Jellyfin Server 12

**Dansk** | [English](#govee-lights-for-jellyfin-server-12)

Et Jellyfin-plugin, der styrer Govee-lys, mens en valgt bruger – og eventuelt en bestemt Jellyfin-enhed – afspiller. Hver regel kan bruge den lokale **Govee LAN API (UDP)** eller valgfrie **Govee Cloud**-handlinger og kan begrænses til et tidsrum på dagen. LAN er standard og kræver ingen cloud-konto eller API-nøgle: regler kan dæmpe, sætte farve eller farvetemperatur, bruge en lokalt understøttet scene eller slukke enheden, og den tidligere tilstand gendannes, når brugeren sætter på pause eller stopper. En valgfri Govee Developer API-nøgle tilføjer cloud-handlinger til kompatible enheder: separat strøm til hovedlys og baggrundsring (top/bund), blæserstrøm, Govee Home-scener og farvetemperatur. Hver regel kan også testes fra konfigurationssiden uden at starte afspilning.

Al LAN-trafik går direkte til enhederne på dit lokale netværk. Cloud-handlinger bruger kun Govees officielle Developer API, og API-nøglen sendes kun til den API. Nøglen gemmes i Jellyfins plugin-konfiguration. Se [Govee Cloud (valgfrit)](#govee-cloud-valgfrit) og [Begrænsninger](#begrænsninger).

Konfigurationssiden findes på **dansk** og **engelsk** og følger Jellyfins sprogvalg.

![Govee Lights konfigurationsside](docs/configuration-page.png)

## Funktioner

- **LAN som standard uden cloud-konto eller API-nøgle.** Vælg Jellyfin-bruger, valgfri Jellyfin-klient (f.eks. **Soveværelse › Wholphin 1.1.2…**) og en Govee-enhed fundet via LAN-scan eller indtastet manuelt med IP-adresse.
- Begræns en regel til én Jellyfin-enhed, så kun afspilning fra f.eks. soveværelsets Wholphin-klient påvirker lyset.
- LAN-handlinger pr. regel: **Dæmp lysstyrke**, **Sæt farve**, **Sæt farvetemperatur**, **Brug lokal scene**, **Sluk**.
- Dæmp til en valgt lysstyrke under afspilning, anvend en RGB-farve ved den lysstyrke, eller sæt en farvetemperatur (Kelvin) ved den lysstyrke.
- Begræns eventuelt en regel til et tidsrum på dagen, f.eks. **13.00–22.00**. Tidsrum bruger den valgte tidszone for tidsrum (Jellyfin-serverens lokale tid som standard), understøtter tidsrum hen over midnat og aktiverer/gendanner automatisk ved grænserne.
- Aktivér en lokalt understøttet scene. Lokal sceneunderstøttelse er eksperimentel og afhænger af enheden og firmwaren.
- Sluk en LAN-styret enhed under afspilning; den tidligere strømtilstand gendannes, når afspilningen pauses eller stopper.
- Gendan den tidligere lysstyrke og, for avancerede LAN-handlinger, den tidligere farve, farvetemperatur eller strømtilstand, når den kan aflæses.
- Blød lysstyrkedæmpning og gendannelse via en række LAN-kommandoer.
- Kort forsinkelse før gendannelse undgår flimmer ved pause → afspil eller næste afsnit.
- Flere regler pr. bruger og flere brugere pr. lys. Lyset gendannes først, når ingen af de matchende regler er aktive. Konflikter mellem handlinger afgøres med faste prioriteter, beskrevet under [Regler](#regler).
- **Valgfri Govee Cloud-tilstand.** Tilføj en Govee Developer API-nøgle for at vælge kompatible cloud-enheder fra din Govee-konto og kun tilbyde de funktioner, hver enhed rapporterer.
- Cloud-handlinger pr. regel: en **Govee Home-scene**, **farvetemperatur** eller strøm til/fra for **hovedlys**, **baggrundsring** og **blæser**.
- Cloud-gendannelse pr. regel: **Tidligere tilstand (fallback: modsat)**, **Tændt**, **Slukket** eller **Lad være** for cloud-strømhandlinger. Cloud-scener gendanner Govees rapporterede strøm, lysstyrke og farve, når det er muligt. Cloud-farvetemperatur ændrer kun farvetemperaturen og gendanner den rapporterede farve og strømtilstand; et hovedlys, der rapporteres slukket, forbliver slukket.
- Opdatér cloud-enheder, test en cloud-enheds rapporterede tilstand, og se tydelige fejlmeddelelser. Plugin'et venter og prøver igen, når Govee rapporterer rate limits.
- **Test enhed** viser, om en LAN-enhed svarer og er tændt, eller den cloud-rapporterede tilstand for en cloud-enhed.
- **Test regel** anvender én regels aktuelle, muligvis usavede, handling i ca. 3 sekunder og gendanner derefter den tidligere tilstand. Den viser, hvis reglen er inaktiv eller uden for sit tidsrum; cloud-strømteste gendanner, selv når reglen er sat til **Lad være**.
- **GoveeLights** i venstre sidebjælke under **Plugins** åbner konfigurationssiden direkte.
- Konfigurationsside på dansk og engelsk, som følger Jellyfins sprogvalg.
- Gendanner ændrede lys, når plugin'et deaktiveres, eller Jellyfin lukkes kontrolleret.
- Kun administratorer kan kalde plugin'ets API-endpoints.

## Krav

- **Jellyfin Server 12.x** (testet på 12.4.0; plugin'et er bygget mod 12.0.0 og har `targetAbi: 12.0.0.0`).
- En Govee-enhed, hvor **LAN Control** er slået til i Govee Home-appen.
- Jellyfin-serveren og Govee-enheden skal være på samme lokale netværk.
- UDP-portene **4001, 4002 og 4003** skal kunne bruges. Jellyfin skal især kunne lytte på **UDP 4002**.
- En fast IP eller DHCP-reservation til Govee-enheden anbefales.

Kører Jellyfin i Docker, skal containeren have adgang til LAN'ets UDP-trafik. Det virker typisk med `network_mode: host` (Linux) eller en macvlan-opsætning. Almindelig bridge-netværk kan blokere multicast-scanning og give forkerte IP-adresser.

Ikke alle Govee-modeller understøtter LAN API. Tjek Govees liste over understøttede modeller, hvis enheden ikke svarer.

### Valgfrie Govee Cloud-krav

Kun nødvendigt, hvis du vil bruge cloud-handlinger. LAN-regler virker fortsat uden.

- En **Govee Developer API-nøgle** fra Govee Home-appen: **Profil → Indstillinger → Apply for API Key**. Govee sender nøglen på e-mail; kun én nøgle pr. konto er gyldig, og en ny ansøgning ugyldiggør den forrige.
- Udgående HTTPS fra Jellyfin-serveren til `openapi.api.govee.com`.
- Govee-cloud-enheden skal være online og tilbyde de funktioner, dine regler bruger. Cloud-handlinger vises kun i regeleditoren, når den valgte enhed tilbyder dem.
- Govees API-ratebegrænsninger gælder. Plugin'et cacher enheds- og scenedata og venter, når Govee rapporterer en rate limit.
- API-nøglen gemmes i Jellyfins plugin-konfiguration, som er ren tekst i XML på Jellyfin-serveren. Beskyt adgangen til serveren og dens konfigurationsfiler.

## Installation

### Fra et Jellyfin-plugin-repository

1. Gå til **Dashboard → Plugins → Repositories**, og tryk på **+**.
2. Skriv et navn, for eksempel `Govee Lights`, og denne repository-URL:

   ```text
   https://raw.githubusercontent.com/JonathanNet/jellyfin-plugin-govee-lights/main/manifest.json
   ```

3. Gem, og åbn fanen **Catalog**. **Govee Lights** vises under **General** med sit eget billede.
4. Installer version `1.6.0.0`, og genstart Jellyfin, når du bliver bedt om det.

Repository-filerne ligger i det offentlige GitHub-repository [JonathanNet/jellyfin-plugin-govee-lights](https://github.com/JonathanNet/jellyfin-plugin-govee-lights). Jellyfin skal kunne nå `raw.githubusercontent.com`.

Efter genstart åbnes **GoveeLights** i venstre sidebjælke under **Plugins**.

### Fra den medfølgende pakke

1. Stop Jellyfin.
2. Find Jellyfins plugin-mappe:
   - Windows (installer): `C:\ProgramData\Jellyfin\Server\plugins\`
   - Linux (pakke): `/var/lib/jellyfin/plugins/`
   - Docker: `/config/plugins/`
3. Opret mappen `plugins/Govee Lights`, hvis den ikke findes, og udpak **indholdet** af `Jellyfin.Plugin.GoveeLights_1.6.0.0.zip` i mappen, så stien bliver:

   ```text
   plugins/Govee Lights/Jellyfin.Plugin.GoveeLights.dll
   ```

   Zip-filen har filerne i roden. Du kan også selv oprette mappen `Govee Lights` og kopiere `dist/Jellyfin.Plugin.GoveeLights.dll` ind i den.
4. Start Jellyfin.
5. Åbn **GoveeLights** i venstre sidebjælke under **Plugins**, eller gå til **Dashboard → Plugins → Govee Lights**, og åbn indstillingerne.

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

1. Åbn **GoveeLights** i venstre sidebjælke under **Plugins**, eller gå til **Dashboard → Plugins → Govee Lights**.
2. Lad **Aktivér Govee Lights** være slået til.
3. Vælg **Overgangstid (ms)** og **Forsinkelse før gendannelse (ms)** (standarderne passer de fleste).
4. Til LAN-enheder: tryk på **Scan efter enheder**. Enheder med LAN Control slået til vises i reglernes enhedsliste.
5. Til Govee Cloud-enheder (valgfrit): ansøg om en Govee Developer API-nøgle i Govee Home: **Profil → Indstillinger → Apply for API Key**. Govee sender nøglen på e-mail til den adresse, der er knyttet til din Govee-konto. Indsæt nøglen i **Govee Developer API-nøgle**, og tryk **Gem**. Kompatible cloud-enheder indlæses derefter automatisk; **Opdater cloud-enheder** indlæser dem igen. Se [Govee Cloud (valgfrit)](#govee-cloud-valgfrit).
6. Tryk på **Tilføj regel**, eller redigér en eksisterende regel:
   - Vælg **Jellyfin-bruger**.
   - Vælg eventuelt **Jellyfin-enhed (valgfri)**. Vælg f.eks. `Soveværelse › Wholphin 1.1.2-0-gc530f5c5` for kun at reagere på den klient. Lad den stå på **Alle Jellyfin-enheder (ingen begrænsning)** for at reagere på alle brugerens enheder.
   - Vælg **Govee-enhed**. LAN-enheder står under **Lokalt netværk**; cloud-enheder under **Govee Cloud**, vist som `Govee Home-navn · model · Govee Cloud`.
   - Fold **Avanceret: handling, farve, farvetemperatur, scene og strøm** ud, og vælg en **Avanceret handling**:
     - LAN-handlinger: **Dæmp lysstyrke**, **Sæt farve**, **Sæt farvetemperatur**, **Brug lokal scene**, **Sluk**.
     - Cloud-handlinger: **Govee Home-scene**, **Farvetemperatur**, **Hovedlys: sluk/tænd**, **Baggrundsring: sluk/tænd**, **Blæser: sluk/tænd**. Kun handlinger, som den pågældende enhed tilbyder, vises.
     - **Hovedlys**, **Baggrundsring** og **Blæser** er separate strøm-til/fra-kontakter; de tænder/slukker komponenten, ikke dens lysstyrke eller farve. **Govee Home-scene** aktiverer en scene fra din Govee-konto. **Farvetemperatur** vises kun, når Govee rapporterer farvetemperaturunderstøttelse for enheden; den ændrer kun farvetemperaturen og lader lysstyrken være.
   - Til **Dæmp**, **Sæt farve** og **Sæt farvetemperatur** vælges **Dæmp til (%)**. Til **Sæt farve** vælges farven; til **Sæt farvetemperatur** indtastes en Kelvin-værdi fra 1000 til 10000; til **Brug lokal scene** vælges en lokalt understøttet scene. Til cloud-strømhandlinger vælges **Gendan efter afspilning**; til en cloud-**Govee Home-scene** vælges en scene. Til LAN-regler og cloud-scener er **Gendan til (%)** fallback-lysstyrken.
   - Til LAN Dæmp, Sæt farve og Sæt farvetemperatur er **Dæmp til (%)** lysstyrken under afspilning (standard 20 %). **Gendan til (%)** er fallback-lysstyrken (standard 100 %).
   - Slå eventuelt **Kun i et tidsrum** til, og indtast **Aktiv fra** og **Aktiv til**. Tiderne bruger serverens lokale 24-timers ur. Starttiden er inkluderet, sluttiden er ekskluderet, en starttid efter sluttiden spænder over midnat, og ens tider betyder hele dagen.
   - Lad **Regel aktiv** være slået til.
7. Tryk på **Test enhed** for at kontrollere forbindelsen. Den ændrer ikke lyset eller blæseren. For en LAN-enhed viser den, om enheden svarer; for en cloud-enhed viser den Govees rapporterede online-tilstand, enhedens samlede strøm og lysstyrke. Cloud-testresultater kan afspejle en forsinket tilstand. Hver regel har også en **Test regel**-knap, som anvender reglens aktuelle opsætning i ca. 3 sekunder og gendanner den tidligere tilstand; se [Test af en regel](#test-af-en-regel).
8. Tryk på **Gem**.

Hvis en LAN-enhed ikke findes ved scanning, så vælg **Indtast IP manuelt…** i en regel og skriv enhedens IPv4-adresse. En cloud-enhed, der ikke står på listen, er enten ikke returneret for den pågældende kontos nøgle eller tilbyder ikke en understøttet handling.

Listen under **Jellyfin-enhed (valgfri)** kommer fra Jellyfins kendte enheder og vises som `Enhedsnavn › Appnavn version`, fx `Soveværelse › Wholphin 1.1.2-0-gc530f5c5`. Det er den samme enhedsbetegnelse, som Jellyfin viser under **Dashboard → Devices**.

### Govee Cloud (valgfrit)

Cloud-tilstand er valgfri. Den bruger kun Govees officielle Developer API på `https://openapi.api.govee.com/router/api/v1/` med headeren `Govee-API-Key`. LAN-regler virker fortsat uden Govee-konto eller API-nøgle.

- **API-nøgle.** Ansøg i Govee Home (**Profil → Indstillinger → Apply for API Key**). Govee sender nøglen på e-mail til den adresse, der er registreret på din Govee-konto. Hver konto har én gyldig nøgle ad gangen; en ny ansøgning ugyldiggør den forrige. Indsæt den aktuelle nøgle i **Govee Developer API-nøgle**, og tryk **Gem**. Gem en ændret nøgle, før du bruger **Opdater cloud-enheder**.
- **Lagring og privatliv.** Nøglen gemmes i ren tekst i Jellyfins plugin-konfigurations-XML på serveren og sendes kun til Govees officielle API. Den skrives ikke til Jellyfins logs. Beskyt adgangen til Jellyfin-serveren og dens konfigurationsfiler. En test-only base-URL-tilsidesættelse til udvikling er beskrevet under [Udvikling](#udvikling).
- **Kompatible enheder.** Efter Gem spørger siden Govee om kontoens enheder og viser kun dem, der tilbyder mindst én understøttet handling (strøm, scener eller farvetemperatur). Handlingerne i regeleditoren afhænger af den valgte enheds funktioner. **Opdater cloud-enheder** omgår enhedscachen og indlæser listen og scenerne igen.
- **Tilgængelige cloud-handlinger (pr. regel):**
  - **Govee Home-scene** – aktiverer en scene, som Govee returnerer for den enhed. Plugin'et sammenlægger statiske scener fra enhedslisten med dynamiske scener fra Govees scene-endpoint og fjerner dubletter med samme type, instans og værdi.
  - **Farvetemperatur** – sætter Govees globale `colorTemperatureK`, når enheden tilbyder den. Plugin'et aflæser og gemmer enhedens rapporterede strøm for hele enheden, hovedlystilstand, farvetemperatur og RGB-farve, før handlingen anvendes. Når **Handl kun, når lyset er tændt** er slået til, springes reglen over, når Govee rapporterer enheden eller hovedlyset slukket (når den komponent rapporteres). Ved pause/stop gendannes den rapporterede strøm og farve (den rapporterede farvetemperatur eller RGB, hvis ingen temperatur rapporteres); hvis hovedlyset var slukket, slukkes hovedlyset igen i stedet for at sende en farvekommando. Lysstyrken ændres ikke.
  - **Hovedlys: sluk/tænd**, **Baggrundsring: sluk/tænd**, **Blæser: sluk/tænd** – sætter strømmen for den separate komponent, når enheden tilbyder den tilsvarende kontakt.
- **Ikke tilbudt i cloud-tilstand af dette plugin:** lysstyrke, farve eller farvetemperatur pr. zone, blæserhastighed, omvendt luftretning, segmentstyring, DIY-scener og snapshots.
- **Caching og rate limits.** Enhedslister og scener caches i cirka 5 minutter, og statusaflæsning i 2 sekunder. Før en regel anvendes, aflæses enhedens tilstand på ny i stedet for at bruge den cachede status. Plugin'et overholder mindst 550 ms mellem kontrolkommandoer pr. enhed og venter, når Govee rapporterer rate limits, med `Retry-After` når den udsendes. Se Govees offentliggjorte rate limits.

**Govees statusaflæsning kan være forsinket eller forældet.** I test med en H1310 tændte og slukkede hovedlyskontakten fysisk lyset, mens `device/state` i mange sekunder blev ved med at rapportere den gamle hovedlysværdi og stadig var forældet umiddelbart efter gendannelse; Govees rapporterede strøm, lysstyrke og farve indhentede senere. Govee rapporterer ikke den aktive Govee Home-scene. Derfor:

- Plugin'et gendanner den tilstand, det læste, da reglen blev aktiv – ikke en aflæsning efter handlingen. Hvis starttilstanden for en komponent mangler, gendanner **Tidligere tilstand (fallback: modsat)** det modsatte af den anvendte handling. Vælg **Tændt**, **Slukket** eller **Lad være** under **Gendan efter afspilning** for en forudsigelig gendannelse, der ikke afhænger af Govees statusaflæsning.
- **Handl kun, når lyset er tændt** for cloud-farvetemperatur- og sceneregler kontrollerer Govees strømtilstand for hele enheden og den rapporterede hovedlystilstand. Andre cloud-handlinger bruger strømtilstanden for hele enheden. På H1310-lignende armaturer kan strøm for hele enheden betyde, at armaturet har strøm – ikke at en bestemt lyszone er tændt – så strømkontaktregler for en anden komponent kan stadig køre, mens hovedlyset er slukket.
- Vent, til Govees status har indhentet, før **Test enhed** eller Govee Home bruges som autoritativ kontrol lige efter en cloud-regel.
- Cloud-farvetemperatur vises kun, når Govee rapporterer funktionen `colorTemperatureK`. Handlingen ændrer kun farvetemperaturen; lysstyrken forbliver som den er. Hvis hovedlyset er slukket, og **Handl kun, når lyset er tændt** er slået fra, kan farvetemperaturkommandoen vække lyset; ved pause/stop gendanner plugin'et hovedlyset til slukket. Brugerfladen accepterer 1000–10000 K, men Govee eller enheden kan begrænse eller afvise værdier uden for modellens understøttede område.

### Indstillinger

| Indstilling | Betydning |
|---|---|
| **Aktivér Govee Lights** | Slår alle LAN- og cloud-regler til/fra. Slås den fra, mens en regel har ændret et lys, gendanner plugin'et det. |
| **Overgangstid (ms)** | Overgangstid for LAN-lysstyrkeændringer og gendannelse. `0` er øjeblikkeligt. Anbefalet: `800`. Cloud-handlinger har ingen overgang. |
| **Forsinkelse før gendannelse (ms)** | Ventetid efter pause/stop, før LAN- eller cloud-tilstanden gendannes. Undgår flimmer ved næste afsnit. Anbefalet: `750`. |
| **Handl kun, når lyset er tændt** | Springer en regel over, mens enheden rapporterer slukket. For LAN bruges LAN-tilstanden. For cloud-farvetemperatur- og sceneregler tæller et rapporteret slukket hovedlys også som slukket; andre cloud-handlinger bruger Govees strømtilstand for hele enheden. Når den er slået fra, anvendes LAN Dæmp/Sæt farve/Sæt farvetemperatur/Scene og cloud-handlinger, også selv om enheden rapporterer slukket, og kan tænde den. Når den er slået til, venter en LAN-regel på et frisk statussvar, hvis enheden ikke svarer, i stedet for at bruge en cachet tændt-tilstand; slå indstillingen fra for at styre en LAN-enhed, der aldrig svarer på statusforespørgsler. På H1310-lignende armaturer kan Govees strømtilstand for hele enheden betyde, at armaturet har strøm, ikke at en bestemt lyszone er tændt. |
| **Gendan den tidligere lysstyrke** | Gendanner lysstyrken fra før reglen ved pause/stop for LAN-regler og cloud-scener. For LAN Sæt farve, Sæt farvetemperatur og Scene gendannes den tidligere farve/farvetemperatur også, når den kan aflæses; LAN Sluk gendanner den tidligere strømtilstand. Cloud-scener gendanner Govees rapporterede strøm, lysstyrke og farvetemperatur eller RGB, når de findes; selve den aktive scene gendannes ikke. Et hovedlys, der rapporteres slukket, gendannes til slukket. Cloud-farvetemperatur gendanner den rapporterede farve og strømtilstand uden at ændre lysstyrken, bortset fra at et slukket hovedlys gendannes til slukket uden en farvekommando. Hvis lysstyrken ikke kan aflæses for en LAN-regel eller cloud-scene, bruges reglens **Gendan til (%)**. |
| **Tidszone for reglernes tidsrum** | Den tidszone, der bruges i hver regels **Kun i et tidsrum**. **Serverens lokale tid (standard)** bruger Jellyfin-serverens ur. Vælg din egen IANA-tidszone, for eksempel `Europe/Copenhagen`, når serveren kører i UTC eller en anden tidszone. Tidsrummet inkluderer starttiden og ekskluderer sluttiden; tidsrum hen over midnat understøttes. |
| **Govee Developer API-nøgle** | Valgfri nøgle til cloud-regler. Gemmes i Jellyfins plugin-konfiguration og sendes kun til Govees officielle API. |
| **Opdater cloud-enheder** | Indlæser kompatible cloud-enheder og deres scener for den gemte API-nøgle. Gem en ændret nøgle først. |

### Regler

Hver regel binder én Jellyfin-bruger (og eventuelt én Jellyfin-klient) til én Govee-enhed via LAN eller Govee Cloud. LAN- og cloud-regler kører i separate services og koordineres ikke med hinanden.

Hver regel kan valgfrit begrænses til et tidsrum på dagen. Tidsrummet vurderes i den valgte tidszone for tidsrum (Jellyfin-serverens lokale tid som standard). Starttiden er inkluderet, og sluttiden er ekskluderet; en starttid efter sluttiden spænder over midnat (f.eks. 22.00–06.00), og ens start- og sluttid betyder hele dagen. Uden for tidsrummet er reglen inaktiv, så den tilstand, den har anvendt, gendannes; den bliver automatisk aktiv igen, når tidsrummet åbner, hvis afspilningen stadig kører. Plugin'et kontrollerer reglerne cirka hvert andet sekund, så en grænse kan tage nogle sekunder at slå igennem. Hvis serveren kører i UTC, vælg din lokale zone, for eksempel `Europe/Copenhagen`, under **Tidszone for reglernes tidsrum**.

Reglen reagerer kun, når både brugeren og – hvis valgt – Jellyfin-enheden matcher en aktiv afspilning, der ikke er sat på pause. Afspiller den samme bruger på en anden klient, ændres lyset ikke af den regel.

#### Test af en regel

Hver regel har en **Test regel**-knap. Den anvender reglens handling i ca. 3 sekunder og gendanner derefter den tidligere tilstand. Den bruger de felter, der aktuelt står i editoren, også usavede ændringer, og gemmer ikke reglen eller starter, pauser eller stopper afspilning.

- Testen virker, selv om **Regel aktiv** er slået fra, plugin'et er deaktiveret, eller reglen er uden for sit tidsrum; resultatet oplyser, hvilke af disse forhold der gælder. **Handl kun, når lyset er tændt** respekteres stadig, så en test kan blive sprunget over, hvis enheden rapporterer slukket eller utilgængelig.
- En test afvises, mens den valgte enhed allerede styres af en aktiv regel eller en anden test. Testen kører i den LAN- eller cloud-service, der ejer enheden, og holder den services regnelløkke, mens den kører, så andre regler i samme service kan blive forsinket kortvarigt.
- Den tidligere tilstand gendannes altid. For cloud-strømhandlinger gælder det, selv om reglens gendannelsesindstilling er **Lad være**. Cloud-test bruger den gemte API-nøgle, så gem en ændret nøgle først. LAN-test bruger de gemte globale indstillinger for overgangstid og **Handl kun, når lyset er tændt**.
- Testen simulerer ikke Jellyfin-afspilning og kontrollerer ikke reglens bruger- og klientmatch. Brug **Test enhed**, når du kun vil kontrollere forbindelsen.

#### LAN-regler

En **LAN-regel** bruger en enhed under **Lokalt netværk** og reagerer, mens brugeren afspiller:

- **Dæmp lysstyrke** dæmper til **Dæmp til (%)**.
- **Sæt farve** anvender den valgte RGB-farve ved **Dæmp til (%)**.
- **Sæt farvetemperatur** anvender den valgte Kelvin-værdi ved **Dæmp til (%)**. Brugerfladen accepterer 1000–10000 K; Govee eller enheden kan begrænse eller afvise værdier uden for modellens understøttede område.
- **Brug lokal scene** aktiverer den valgte lokalt understøttede scene. Scenen styrer sin egen lysstyrke.
- **Sluk** slukker enheden, mens reglen er aktiv; den tidligere strømtilstand gendannes ved pause eller stop.

**Dæmp til (%)** bruges af Dæmp, Sæt farve og Sæt farvetemperatur. **Gendan til (%)** er fallback-lysstyrken, hvis den tidligere lysstyrke ikke kan aflæses. **Regel aktiv** kan slås fra uden at slette reglen.

Når flere LAN-regler rammer samme enhed og matcher samtidig:

1. **Sluk** vinder over **Brug lokal scene**, som vinder over **Sæt farve**, som vinder over **Sæt farvetemperatur**, som vinder over **Dæmp lysstyrke**.
2. Inden for Sæt farve, Sæt farvetemperatur og Dæmp lysstyrke vinder den laveste **Dæmp til (%)**-værdi.
3. Inden for Scene og Sluk vinder den første matchende regel i listen.

LAN-tilstanden gendannes først, når ingen af de matchende LAN-regler er aktive.

Lokale scener tilbydes for enheder med et kendt lokalt scenesæt (denne version viser H1310, H612A og H6004). Lokal sceneunderstøttelse er eksperimentel og afhænger af firmwaren. Hele Govee Home-scenebiblioteket, DIY-scener og snapshots er ikke tilgængelige via LAN; de kræver Govee Home-appen eller den valgfrie cloud-tilstand til Govee Home-scener. Den aktive scene kan ikke aflæses via LAN, så gendannelse bruger den tidligere farve og lysstyrke i stedet for selve scenen.

#### Cloud-regler

En **cloud-regel** bruger en enhed under **Govee Cloud** og kræver en Govee Developer API-nøgle. Kun handlinger, den valgte enhed tilbyder, vises:

- **Hovedlys: sluk/tænd**, **Baggrundsring: sluk/tænd** og **Blæser: sluk/tænd** sætter strømmen for den komponent. Vælg **Gendan efter afspilning**:
  - **Tidligere tilstand (fallback: modsat)** gendanner den komponenttilstand, Govee rapporterede, da reglen blev anvendt. Hvis komponentens tilstand ikke blev rapporteret, gendannes det modsatte af den anvendte handling.
  - **Tændt** og **Slukket** gendanner altid til den tilstand. **Lad være** sender ingen gendannelse for målet.
- **Govee Home-scene** aktiverer den valgte scene. Før aktivering gemmer plugin'et Govees rapporterede strøm, hovedlystilstand, lysstyrke, farvetemperatur og RGB-farve for hele enheden. Ved pause/stop gendannes strømmen til den rapporterede tilstand, farvetemperaturen bruges (eller RGB, hvis ingen temperatur rapporteres), og den rapporterede lysstyrke gendannes, når **Gendan den tidligere lysstyrke** er slået til; ellers bruges reglens **Gendan til (%)**. Hvis hovedlyset rapporteredes slukket, slukkes det igen, efter den øvrige tilstand er gendannet. Govee rapporterer ikke den aktive scene, så selve scenen gendannes ikke.
- **Farvetemperatur** sætter Govees globale farvetemperatur i Kelvin. Handlingen tilbydes kun, når enheden tilbyder farvetemperaturunderstøttelse. Den ændrer ikke lysstyrken. Før anvendelse gemmer plugin'et enhedens rapporterede strøm, hovedlystilstand, farvetemperatur og RGB-farve. Når **Handl kun, når lyset er tændt** er slået til, springes reglen over, når Govee rapporterer enheden eller hovedlyset slukket. Ved pause/stop gendannes den rapporterede strøm og farve (den rapporterede farvetemperatur eller RGB, hvis ingen temperatur rapporteres), eller enheden returneres til slukket, hvis den var slukket ved regelstart. Hvis hovedlyset var slukket, slukkes hovedlyset igen i stedet for at sende en farvekommando.

Når flere cloud-regler rammer samme enhed og matcher samtidig:

1. For hver enhed og hver strømkomponent: Hvis en aktiv regel har en **sluk**-handling for komponenten, vinder sluk; ellers bruges den første aktive **tænd**-handling i listen. Den valgte regels **Gendan efter afspilning** gælder. Forskellige komponenter styres uafhængigt.
2. Til enhedens scene-slot bruges den første aktive cloud-sceneregel i listen.
3. Til enhedens farvetemperatur-slot bruges den første aktive cloud-farvetemperaturregel i listen.
4. Cloud-scener, cloud-farvetemperatur og cloud-strømkomponenter er separate mål og kan anvendes samtidig. Deres kommandoer kan påvirke hinanden (fx ændrer gendannelse af en scene lysstyrke og farve). Undgå at kombinere dem for samme lys, når du har brug for ét forudsigeligt resultat.
5. Cloud-tilstanden gendannes, når ingen matchende cloud-regel længere er aktiv, når plugin'et deaktiveres, eller når Jellyfin lukkes kontrolleret.

Govees statusaflæsning kan være forsinket, som beskrevet under [Govee Cloud (valgfrit)](#govee-cloud-valgfrit). Govee kan blive ved med at rapportere den gamle kontaktværdi efter en komponenthandling, og den aktive scene rapporteres ikke. Brug **Tændt**, **Slukket** eller **Lad være**, når du har brug for en forudsigelig gendannelse, der ikke afhænger af Govees statusaflæsning. For cloud-farvetemperatur- og sceneregler kontrollerer **Handl kun, når lyset er tændt** også den rapporterede hovedlystilstand; andre cloud-handlinger bruger Govees strømtilstand for hele enheden.

## Sådan virker det

Plugin'et lytter på Jellyfins playback-events og læser de aktive sessioner. En session tæller som afspillende, når den har et aktuelt medie, og den ikke er sat på pause. Hver session sammenholdes med reglernes Jellyfin-bruger og eventuelle Jellyfin-enhed-id.

Reglerne vurderes ved afspilningshændelser og mindst hvert andet sekund, hvilket også anvender tidsrumsgrænser.

En **Test regel** kører i den samme LAN- eller cloud-service med en midlertidig køretidstilstand for én enhed. Den afvikles i samme rækkefølge som den normale regnelløkke: mens testen anvendes og gendannes, vurderer servicen ikke andre regler. Teste afvises, mens målenheden allerede har en anvendt regeltilstand.

Belysningen styres med Govees LAN-protokol:

- `239.255.255.250:4001` bruges til at sende scan-forespørgsler.
- Lokal UDP-port `4002` bruges til svar fra enhederne.
- UDP-port `4003` på enheden bruges til `devStatus`, `brightness`, `colorwc`, `turn` og `ptReal` (lokale scener).

Govee-enheder svarer kun på `devStatus` i en begrænset periode efter et LAN-scan. Før en statusforespørgsel sender plugin'et automatisk et scan, hvis det seneste scan er mere end cirka 10 sekunder gammelt. Det holder **Handl kun, når lyset er tændt** og gendannelse af tilstand kørende.

Når en regel først bliver aktiv for en enhed, spørger plugin'et om dens tilstand og gemmer den tidligere strømtilstand, lysstyrke og farve/temperatur, når de kan aflæses. Derefter anvendes reglens handling. Lysstyrkeændringer sendes som en serie kommandoer; farve-, farvetemperatur-, scene- og strømkommandoer sendes direkte. Når ingen matchende regel er tilbage, gendannes den gemte tilstand. Når lysstyrken sættes eller gendannes, sendes den sidste værdi to gange, fordi UDP ikke har kvitteringer.

Govee LAN API kan ikke aflæse den aktive scene. Gendannelse bruger derfor den gemte farve og lysstyrke, ikke selve scenen. H1310 rapporterer heller ikke sin aktuelle RGB-farve pålideligt via LAN: En farvekommando virker, men `devStatus` kan fortsat rapportere den tidligere farvetemperatur. En tidligere farvet tilstand bliver derfor måske ikke gendannet præcist på den model.

### Govee Cloud API

Cloud-regler bruger kun disse endpoints fra Govees officielle Developer API på `https://openapi.api.govee.com/router/api/v1/`:

- `GET user/devices` – kontoens enheder og deres funktioner.
- `POST device/state` – rapporteret enhedstilstand.
- `POST device/scenes` – dynamisk sceneliste for en enhed.
- `POST device/control` – kontrolkommandoer.

Hver forespørgsel bruger headeren `Govee-API-Key`. Nøglen læses fra Jellyfins plugin-konfiguration og logges aldrig af plugin'et. Enheds- og scenelister caches i cirka 5 minutter (**Opdater cloud-enheder** omgår enhedscachen), statussvar caches i 2 sekunder, og kontrolkommandoer pr. enhed har mindst 550 ms mellemrum. Plugin'et abonnerer ikke på Govees MQTT-eventstrøm; det læser tilstand med `device/state`. Govees `device/state`-svar kan halte eller udelade separate kontakt-tilstande efter en kommando, så gendannelse bruger tilstanden læst før reglen anvendes og afhænger aldrig af en statusaflæsning efter handlingen.

HTTP-fejl, Govee-`code`-værdier andre end 200 i toppen og HTTP 200-kontrolsvar med `capability.state.status = "failure"` behandles som fejl. Plugin'et prøver igen med backoff (5 sekunder for almindelige kommandofejl, 30 sekunder for en ugyldig enhed, 60 sekunder for manglende/ugyldig nøgle, 15 sekunder når Govee ikke kan nås og `Retry-After` eller 30 sekunder ved rate limit) og logger den klassificerede fejlkode i Jellyfins log. En fejlet cloud-regel markeres først som anvendt, når et nyt forsøg lykkes.

## Fejlfinding

### Ingen enheder bliver fundet ved scanning

- Kontroller, at **LAN Control** er slået til i Govee Home for den enkelte enhed.
- Kontroller, at enheden er på samme netværk/VLAN som Jellyfin.
- Prøv at indtaste enhedens IP manuelt og tryk **Test enhed**.
- Hvis Jellyfin kører i Docker, så kontroller netværkstilstanden (host/macvlan).
- Vent et par sekunder og prøv scanningen igen; UDP-scanning er bedst-effort.

### "Jellyfin kunne ikke lytte på UDP-port 4002"

Et andet program på serveren bruger port 4002, for eksempel en anden Govee-integration. Luk det, og genstart Jellyfin. Lyskommandoer kan stadig fungere, men scanning og statusforespørgsler virker ikke.

### Test enhed siger "Ingen svar"

- Kontroller IP-adressen.
- Kontroller, at LAN Control er slået til.
- Plugin'et sender automatisk et scan før statusforespørgsler, så du behøver ikke selv at have scannet for nylig. Hvis en enhed ikke svarer på `devStatus`, mens **Handl kun, når lyset er tændt** er slået til, venter reglen i stedet for at bruge en cachet tilstand. Slå indstillingen fra for at styre en sådan enhed alligevel; Dæmp, Farve, Farvetemperatur og Scene bruger så reglens **Gendan til (%)** som fallback-lysstyrke, og Sluk springes over.

### En lokal scene har ingen effekt

- Lokale scener via LAN er eksperimentelle og bruger modelspecifikke firmware-scenekoder. Prøv en anden scene; nogle enheder eller firmwareversioner ignorerer lokale scenekommandoer.
- Hele Govee Home-scener er kun tilgængelige via den valgfrie [Govee Cloud-tilstand](#govee-cloud-valgfrit) og kun for kompatible cloud-enheder. DIY-scener og snapshots tilbydes ikke af dette plugin.

### Govee Cloud afviser API-nøglen eller returnerer ingen enheder

- Nøglen skal være en **Govee Developer API-nøgle**, ikke en Govee Home-adgangskode eller et andet token. Ansøg i Govee Home under **Profil → Indstillinger → Apply for API Key**, og brug nøglen, som Govee sender på e-mail til Govee-kontoens adresse.
- Govee tillader én gyldig nøgle pr. konto. En ny ansøgning ugyldiggør den forrige nøgle. Kopiér hele den aktuelle nøgle uden mellemrum.
- Gem nøglen med **Gem**, før du bruger **Opdater cloud-enheder**.
- Hvis siden siger, at der ikke blev fundet kompatible cloud-enheder, returnerede kontoen ingen enheder med en understøttet handling. Plugin'et viser kun enheder, der tilbyder en scene eller en separat komponentkontakt.
- Jellyfin-serveren skal kunne nå `openapi.api.govee.com` over HTTPS.

### En cloud-regel ændrer ikke enheden

- Se i Jellyfins log efter `Failed to apply Govee cloud action`, den klassificerede fejlkode og `retrying in ... seconds`.
- Kontroller, at enheden er online, og – hvis **Handl kun, når lyset er tændt** er slået til – at Govee rapporterer enheden som tændt, og for farvetemperatur- og sceneregler at hovedlyset rapporteres tændt. For H1310-lignende armaturer kan hele enheden have strøm, mens en bestemt lyskomponent er slukket; strømkontaktregler for andre komponenter bruger stadig strømmen for hele enheden.
- Kontroller, at den valgte cloud-enhed tilbyder den valgte handling. Kun handlinger, som enheden rapporterer, tilbydes.
- Govee kan kvittere en kommando med HTTP 200 og stadig rapportere en fejl i `capability.state`; plugin'et behandler nu det som en fejl og prøver igen. Ældre logs uden et nyt forsøg efter et sådant svar bør opgraderes.

### Cloud-status eller gendannelse ser forkert ud

- Govees `device/state`-svar kan halte efter en kontaktkommando. Plugin'et gendanner den tilstand, det læste, før reglen blev anvendt, ikke en aflæsning taget bagefter. Hvis du har brug for en forudsigelig tilstand uafhængigt af Govees statusaflæsning, så vælg **Tændt**, **Slukket** eller **Lad være** under **Gendan efter afspilning** for hver cloud-strømregel.
- Den aktive Govee Home-scene rapporteres ikke af Govee, så selve scenen kan ikke gendannes. Gendannelse af en cloud-scene gendanner i stedet Govees rapporterede strøm, lysstyrke og farvetemperatur (eller RGB) for hele enheden; et hovedlys, der rapporteres slukket, gendannes til slukket. Cloud-farvetemperatur gendanner et hovedlys, der rapporteres slukket, til slukket uden at ændre den skjulte farve.
- **Test enhed** for en cloud-enhed afspejler Govees aktuelle statussvar og kan være forældet lige efter en handling. Vent, til Govee har opdateret, før den bruges som kontrol.
- LAN-regler og cloud-regler er separate og koordineres ikke. Hvis begge rammer samme fysiske lys, kan de overskrive hinanden.

### Tidsrummet passer ikke med min lokale tid

- Tidsrum bruger den zone, der er valgt under **Tidszone for reglernes tidsrum**; **Serverens lokale tid** er standard. Det er ikke nødvendigvis browserens ur.
- Hvis serveren rapporterer UTC (almindeligt i containere), så vælg din lokale IANA-zone i plugin'et, for eksempel `Europe/Copenhagen`, eller sæt containerens `TZ` og genstart den. Det kræver ikke ændringer på serveren at vælge zonen i plugin'et.
- Et tidsrum begrænser kun, **hvornår** en regel er aktiv. Inden for tidsrummet anvendes en aktiv regel stadig. Hvis lyset er slukket og skal forblive slukket, skal **Handl kun, når lyset er tændt** være slået til; når den er slået fra, kan handlinger som Dæmp, Sæt farve og Sæt farvetemperatur tænde et slukket lys.

### Lyset bliver ikke ændret

Se Jellyfins log under **Dashboard → Logs**, og søg efter `Govee` eller `Govee cloud`. LAN-beskeder er blandt andet `Dimmed Govee device ...`, `Set Govee device ...`, `Activated local scene ...`, `Turned off Govee device ...` og `Restored Govee device ...`. Cloud-beskeder er blandt andet `Set Govee cloud component ...`, `Restored Govee cloud component ...`, `Activated Govee Home scene ...`, `Restored previous light state ...` og `Failed to apply Govee cloud action ...`.

Kontroller også, at brugeren i reglen er den samme bruger, som afspiller, og at afspilningen ikke står på pause. Har reglen en **Jellyfin-enhed** valgt, skal afspilningen komme fra netop den klient. Hvis klienten er blevet geninstalleret eller har fået nyt enheds-id, så vælg enheden igen i reglen og gem.

### Lyset forbliver ændret efter en genstart

Ved en kontrolleret lukning af Jellyfin gendanner plugin'et ændrede lys for både LAN- og cloud-regler. Ved et hårdt nedbrud, en strømafbrydelse eller en dræbt proces kan plugin'ets midlertidige tilstand gå tabt. I så fald skal lyset gendannes manuelt i Govee Home, eller Jellyfin kan genstartes og afspilningen startes/stoppes igen. Cloud-regler gemmer ikke deres anvendte tilstand mellem Jellyfin-genstarter.

## Begrænsninger

- **LAN styrer hele lyset.** Over LAN kan plugin'et ikke vælge H1310'ens separate hovedlys, baggrundsring, blæser eller lysstyrke/farve pr. zone. I dette plugin er de H1310-komponentkontakter og Govee Home-scener kun tilgængelige via den valgfrie cloud-tilstand, og kun når Govee tilbyder handlingen for enheden. Segmentstyring på andre modeller er ikke implementeret.
- **Cloud-funktioner afhænger af Govees API.** Plugin'et tilbyder kun de scene-, farvetemperatur- og separate kontakt-handlinger, Govee rapporterer. Det tilbyder ikke lysstyrke, farve eller farvetemperatur pr. zone, blæserhastighed, omvendt luftretning, segmentstyring, DIY-scener eller snapshots. Plugin'et abonnerer ikke på Govees MQTT-events; det læser `device/state`.
- **Cloud-statusaflæsning kan halte eller være forældet.** Govee kan blive ved med at rapportere en komponents gamle kontaktværdi efter en kommando (set på H1310), og rapporterer ikke den aktive Govee Home-scene. Gendannelse bruger tilstanden læst ved regelstart; hvis en værdi mangler, bruger **Tidligere tilstand (fallback: modsat)** det modsatte af handlingen. Hvis hovedlyset blev rapporteret slukket ved start, gendannes det til slukket. Brug **Tændt**, **Slukket** eller **Lad være**, når du har brug for en forudsigelig gendannelse.
- **Cloud-scenegendannelse er tilnærmet.** En **Govee Home-scene**-regel gendanner Govees rapporterede strøm, lysstyrke og farvetemperatur (eller RGB) for hele enheden, ikke selve den aktive scene, som Govee ikke rapporterer.
- **Farvetemperatur er global og modelafhængig.** LAN- og cloud-farvetemperaturhandlinger sætter Govees globale hvide farvetemperatur, ikke en temperatur pr. zone. Editoren accepterer 1000–10000 K; enheden eller Govee kan begrænse eller afvise værdier uden for modellens understøttede område. Cloud-farvetemperatur tilbydes kun, når Govee rapporterer `colorTemperatureK`, ændrer kun farvetemperaturen og gendanner den rapporterede farve og strømtilstand, ikke lysstyrken. Et hovedlys, der rapporteres slukket, gendannes til slukket uden en farvekommando.
- **Tidsrum bruger den valgte tidszone.** Tidsrum bruger som standard Jellyfin-serverens lokale tid; ændres serverens tidszone eller ur, ændres reglernes køretid. Du kan vælge en anden IANA-tidszone, for eksempel `Europe/Copenhagen`, under **Tidszone for reglernes tidsrum**. Reglerne kontrolleres cirka hvert andet sekund, så aktivering eller gendannelse ved en grænse kan tage nogle sekunder.
- **Regeltest er korte manuelle handlinger, ikke afspilningssimuleringer.** De kontrollerer reglens aktuelle felter og anvender/gendanner dens handling, men de kontrollerer ikke Jellyfin-bruger-/klientmatch eller tidsrummet (resultatet oplyser kun disse forhold). En test holder LAN- eller cloud-servicens regnelløkke i testens varighed, så andre regler i samme service kan blive forsinket kortvarigt, og den afvises, hvis enheden allerede har en anvendt aktiv regel eller test.
- **Cloud- og LAN-regler er uafhængige.** Hvis begge rammer samme fysiske lys, koordineres de ikke og kan overskrive hinanden. Cloud-scene, cloud-farvetemperatur og cloud-komponentstrøm er også uafhængige mål.
- **API-nøglehåndtering.** Cloud-tilstand kræver en Govee Developer API-nøgle, som gemmes i ren tekst i Jellyfins plugin-konfigurations-XML. Den sendes kun til Govees officielle API og logges ikke af plugin'et, men alle med adgang til serverens konfiguration kan læse den.
- **Lokale scener er eksperimentelle.** Kun kendte lokale scenesæt til nogle modeller (H1310, H612A, H6004) tilbydes via LAN. Hele Govee Home-scener er kun tilgængelige i den valgfrie cloud-tilstand og kun for kompatible cloud-enheder. Den aktive scene kan ikke aflæses via LAN, så LAN-gendannelse er tilnærmet. Ikke al firmware respekterer lokale scenekommandoer.
- **LAN-statusaflæsning varierer efter model.** Nogle enheder svarer ikke på `devStatus`; H1310 rapporterer ikke sin aktuelle RGB-farve pålideligt via LAN. Med **Handl kun, når lyset er tændt** slået til venter en LAN-regel, når der ikke findes et frisk statussvar, i stedet for at bruge en cachet tændt-tilstand; slå indstillingen fra, hvis du skal kunne styre en enhed, der aldrig svarer på statusforespørgsler. Gendannelse af tidligere farve og strøm afhænger af den rapporterede tilstand og kan falde tilbage til sidste rapporterede farvetemperatur eller **Gendan til (%)**.
- **LAN-strømkommandoer på kombinationsenheder.** På H1310 og lignende loftblæsere kan LAN-strømkommandoen påvirke hele armaturet, ikke kun lyset. Test **Sluk**, før du bruger det. Blæserhastighed og de to separate lystilstande styres ikke via LAN.
- **Regler på et slukket lys.** Hvis **Handl kun, når lyset er tændt** er slået fra, kan LAN Dæmp/Sæt farve/Sæt farvetemperatur/Scene og cloud-handlinger tænde et slukket lys. Plugin'et gendanner det, når afspilningen sættes på pause eller stoppes, men skjult farve eller lysstyrke bliver muligvis ikke fuldt gendannet, når et hovedlys var slukket. Med **Handl kun, når lyset er tændt** slået til, tæller et rapporteret slukket hovedlys også som slukket for cloud-farvetemperatur- og sceneregler; andre cloud-regler bruger stadig strømmen for hele enheden, som på H1310-lignende armaturer kan være tændt, mens en bestemt lyskomponent er slukket.
- Govee LAN API og Govee Cloud API har begge rate-/transportbegrænsninger. LAN bruger UDP uden leveringsgaranti; sjældne tabte kommandoer kan forekomme. Govee Cloud er underlagt Govees offentliggjorte API-rate limits og tilgængelighed.
- Enheder uden LAN API kan ikke styres via LAN.
- Plugin'et er til Jellyfin 12.x. Det kan ikke indlæses i Jellyfin 10.11 eller ældre.
- Hvis flere Jellyfin-servere eller Govee Home-appen styrer den samme enhed, kan de overskrive hinandens tilstand.
- Tilstanden huskes kun i hukommelsen; kun en kontrolleret nedlukning gendanner automatisk. Anvendt cloud-regeltilstand gemmes ikke mellem genstarter.
- En Jellyfin-enhedsbegrænsning bruger Jellyfins enheds-id. Geninstallerer man klienten, får den typisk et nyt id, og reglen skal opdateres.

## Udvikling

Projektet indeholder:

```text
src/Jellyfin.Plugin.GoveeLights/
├── Api/                          # Admin-API til scan, enheds- og regeltest, cloud-enheder og scener
├── Configuration/                # Konfigurationsmodel og dashboard-side
├── Govee/                        # Govee LAN- og Cloud-klienter, protokolmodeller
├── Services/                     # Playback-watchere og LAN-/cloud-gendannelseslogik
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
- `tools/update-repository.ps1` – opdaterer `manifest.json` med aktuelt versionsnummer, MD5-checksum og GitHub-URL'er og beholder tidligere udgivelser.

Når du har bygget en ny pakke, så opdater repository-manifestet:

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\update-repository.ps1
```

Scriptet bruger `https://github.com/JonathanNet/jellyfin-plugin-govee-lights` som standard. Brug `-RepositoryUrl`, hvis du udgiver under en fork eller et andet repository. Commit `manifest.json` og `dist/`, så raw-URL'erne i manifestet findes.

Cloud-klienten bruger den officielle basis-URL `https://openapi.api.govee.com/router/api/v1/` som standard. Til udvikling og test kan miljøvariablen `GOVEE_CLOUD_API_BASE_URL` sættes til en anden absolut basis-URL (for eksempel en lokal mock på `http://127.0.0.1:8765/router/api/v1/`), før Jellyfin startes. Plugin'et læser den ved opstart. Sæt den ikke i produktion; fjern den for at bruge den officielle API.

## Tredjepartsbemærkninger

Den lokale scene-kodetabel er baseret på det open source-projekt [govee-local-api](https://github.com/Galorhallen/govee-local-api), som er licenseret under Apache-2.0. Se [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Scene-styringen bruges eksperimentelt. Den valgfrie Govee Cloud-tilstand bruger Govees officielle Developer API under Govees Developer API-vilkår; der indgår ingen tredjepartskode til cloud-tilstanden.

## Licens

Dette projekt er licenseret under **GNU General Public License v3.0 only** (`GPL-3.0-only`), i overensstemmelse med Jellyfins plugin-licensbetingelser. Se [LICENSE](LICENSE).
