# Hyperion Screen Capture (Windows Grabber)

<p>
<a href="https://github.com/Dranlion/HyperionScreenCap/releases"><img src="https://img.shields.io/github/v/release/Dranlion/HyperionScreenCap?include_prereleases"/></a>
<a href="https://github.com/Dranlion/HyperionScreenCap/actions"><img src="https://github.com/Dranlion/HyperionScreenCap/actions/workflows/build.yml/badge.svg"/></a>
</p>

Windows screen capture program for [Hyperion.ng](https://github.com/hyperion-project/hyperion.ng) and the original [Hyperion](https://github.com/tvdzwan/hyperion) ambilight projects.
It captures one or more monitors with the DirectX 11 desktop duplication API, reduces the image on the graphics card and sends it to the FlatBuffers (Hyperion.ng) or Protobuf interface of one or more Hyperion servers.

> **About this fork** — Maintained continuation of [sabaatworld/HyperionScreenCap](https://github.com/sabaatworld/HyperionScreenCap) (last release in 2022).

## What's new

### 3.0
- Runs on .NET 10. No more .NET Framework, DirectX runtime or Visual C++ redistributables to install.
- New settings window: each screen with a live preview of the image sent to Hyperion, its state (FPS, connected servers, errors), and a clearer editor for the monitor, image size and servers, with a connection test.
- Start with Windows option, light / dark theme.
- Libraries replaced or updated: Vortice.Windows instead of SharpDX and SlimDX (unmaintained), Google.FlatBuffers, log4net 3.6, System.Text.Json; Protobuf messages are encoded directly.
- Settings stored in `%LocalAppData%\HyperionScreenCap\settings.json`, imported automatically from 2.x. Logs in `%LocalAppData%\HyperionScreenCap\logs`.
- DirectX 9 capture removed (Windows 10 or later is required): DirectX 9 captures are converted to DirectX 11.

### 2.10
- Monitors are identified by their Windows device identity instead of adapter/monitor indices, so captures no longer swap after sleep, resolution changes or fullscreen switches.
- The capture never gives up: it recovers automatically from sleep, lock screen, UAC prompts, exclusive fullscreen, resolution changes and Hyperion server restarts.
- Optional pause when the monitors are turned off.
- Lower video memory and CPU use: the image is downscaled directly on the GPU.
- Fixes with several Hyperion servers per capture.

## Download

Download the zip of the [latest release](https://github.com/Dranlion/HyperionScreenCap/releases), extract `HyperionScreenCap.exe` wherever you want and run it.

- `HyperionScreenCap-vX-win-x64.zip`: works as is (the .NET runtime is included).
- `HyperionScreenCap-vX-win-x64-requires-dotnet10.zip`: much smaller, needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

Requires Windows 10 or 11, 64 bit.

## Configuration

Open the settings from the icon in the notification area (right click, *Settings…*):

1. **Screens**: *Add screen*, choose the monitor, keep the recommended image size (1/32) and enter the address of your Hyperion server (port 19400 for Hyperion.ng). *Test connection* checks that the server is reachable.
2. **Save**: the capture starts and each screen shows a live preview of what is sent to Hyperion.
3. **General**: start with Windows, pause when the session is locked or the screens are off, notifications, theme.
4. **Remote control**: optional HTTP API (`http://<pc>:9191/API?command=ON|OFF|STATE`) for home automation.

## Build

```
dotnet publish HyperionScreenCap/HyperionScreenCap.csproj -c Release -r win-x64 -p:PublishSingleFile=true
```

GitHub Actions builds every push. A version pushed on `master` is published as a release, a branch named `preview/*` as a pre-release.

## Credits

Original application by [@sabaatworld](https://github.com/sabaatworld) and hanselb, under the MIT license.

Icons made by [mynamepong](https://www.flaticon.com/authors/mynamepong), [Good Ware](https://www.flaticon.com/authors/good-ware), [Freepik](https://www.flaticon.com/authors/freepik)
and [Kiranshastry](https://www.flaticon.com/authors/kiranshastry) from [www.flaticon.com](https://www.flaticon.com/)
