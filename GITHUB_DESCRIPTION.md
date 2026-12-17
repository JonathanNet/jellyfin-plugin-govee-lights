# GitHub repository description

Ready-to-paste text for the GitHub repository page. The short descriptions are intended for the **About** field and are well within GitHub's 350-character limit.

## Jellyfin repository URL

```text
https://raw.githubusercontent.com/JonathanNet/jellyfin-plugin-govee-lights/main/manifest.json
```

## Short description – English (About)

> Local Jellyfin 12 plugin that controls Govee lights over LAN while a selected user plays. Rules can dim, set color or color temperature, use a local scene, or turn off in a time window, and each rule can be tested from the editor. An optional Govee Cloud key adds power toggles, scenes, and color temperature.

## Short description – Dansk (About)

> Lokalt Jellyfin 12-plugin, der styrer Govee-lys via LAN, når en valgt bruger afspiller. Regler kan dæmpe, sætte farve eller farvetemperatur, bruge en lokal scene eller slukke i et tidsrum, og hver regel kan testes fra editoren. En valgfri Govee Cloud-nøgle tilføjer strømkontakter, scener og farvetemperatur.

## Tagline – English

> Local Govee LAN control for Jellyfin 12, with optional Govee Cloud actions, color temperature, time windows, and rule testing.

## Tagline – Dansk

> Lokal Govee LAN-styring til Jellyfin 12 med valgfrie Govee Cloud-handlinger, farvetemperatur, tidsrum og regeltest.

## Longer description – English

Govee Lights is a Jellyfin Server 12 plugin that controls Govee lights while a selected Jellyfin user is watching or listening on a chosen device. LAN is the default and needs no cloud account or API key: each rule can dim, set an RGB color or a color temperature, activate a locally supported scene, or turn the device off, then restore the previous state when playback pauses or stops. Each rule can optionally run only during a time-of-day window on the Jellyfin server, including overnight windows. Each rule also has a **Test rule** button that applies the rule's current, possibly unsaved, action for about three seconds and always restores the previous state, so a rule can be checked without playback; it reports whether the rule is inactive or outside its time window. It supports LAN discovery or manual IP entry, multiple users per light, and optional Jellyfin device filtering. An optional Govee Developer API key adds cloud controls for compatible devices through Govee's official API: separate main-light and background-ring power, fan power, Govee Home scenes, and color temperature, with configurable restore behavior for power and scenes. Local scenes are experimental; Govee does not report the active scene, and its separate switch states can lag after a command, so the plugin's documented fallback and explicit restore modes apply. Cloud color temperature changes only the color temperature and restores the reported color and power state; a main light reported off stays off. The configuration page is available in English and Danish, and a GoveeLights entry in the left admin sidebar under Plugins opens it directly.

## Længere beskrivelse – dansk

Govee Lights er et plugin til Jellyfin Server 12, der styrer Govee-lys, mens en valgt Jellyfin-bruger ser eller lytter på en valgt enhed. LAN er standard og kræver ingen cloud-konto eller API-nøgle: hver regel kan dæmpe, sætte en RGB-farve eller en farvetemperatur, aktivere en lokalt understøttet scene eller slukke enheden og derefter gendanne den tidligere tilstand, når afspilningen sættes på pause eller stoppes. Hver regel kan valgfrit kun køre i et tidsrum på dagen efter Jellyfin-serverens lokale tid, også hen over midnat. Hver regel har også en **Test regel**-knap, som anvender reglens aktuelle, muligvis usavede, handling i ca. tre sekunder og altid gendanner den tidligere tilstand, så reglen kan kontrolleres uden afspilning; den fortæller, hvis reglen er inaktiv eller uden for sit tidsrum. Det understøtter LAN-scanning eller manuel IP-indtastning, flere brugere pr. lampe og valgfri filtrering på Jellyfin-enhed. En valgfri Govee Developer API-nøgle tilføjer cloud-styring af kompatible enheder via Govees officielle API: separat strøm til hovedlys og baggrundsring, blæserstrøm, Govee Home-scener og farvetemperatur, med valgfri gendannelse for strøm og scener. Lokale scener er eksperimentelle; Govee rapporterer ikke den aktive scene, og de separate kontakt-tilstande kan halte efter en kommando, så plugin'ets dokumenterede fallback og eksplicitte gendannelsestilstande gælder. Cloud-farvetemperatur ændrer kun farvetemperaturen og gendanner den rapporterede farve og strømtilstand; et hovedlys, der rapporteres slukket, forbliver slukket. Konfigurationssiden findes på dansk og engelsk, og et GoveeLights-punkt i venstre sidebjælke under Plugins åbner den direkte.

## Suggested GitHub topics

`jellyfin`, `jellyfin-plugin`, `govee`, `govee-lan`, `govee-api`, `smart-home`, `home-automation`, `self-hosted`, `csharp`, `dotnet`, `udp`
