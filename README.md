<p align="center">
  <img src="docs/banner.png" alt="FocusHaze – HazeOver-style focus tool for Windows 11" width="100%">
</p>

<p align="center">
  <a href="https://apps.microsoft.com/detail/9P3J7F0RK3RT"><img src="https://get.microsoft.com/images/en-us%20dark.svg" alt="Get it from Microsoft" width="200"></a>
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/github/license/pietruh00s/FocusHaze?style=for-the-badge&label=license&color=0078D4" alt="License: MIT"></a>
  <a href="https://pietruh00s.github.io/FocusHaze/"><img src="https://img.shields.io/badge/website-pietruh00s.github.io%2FFocusHaze-0078D4?style=for-the-badge" alt="Website"></a>
  <a href="https://buymeacoffee.com/piotrosika"><img src="https://img.shields.io/badge/Buy%20Me%20a%20Coffee-ffdd00?style=for-the-badge&logo=buymeacoffee&logoColor=black" alt="Buy Me a Coffee"></a>
</p>

<p align="center"><b>English</b> | <a href="README.pl.md">Polski</a></p>

A [HazeOver](https://hazeover.com/)-style focus tool for Windows 11, built with WinUI 3 (formerly **WinDimmer**). FocusHaze dims every window except the one you're working in, so the rest of the screen fades into the background.

<p align="center">
  <img src="docs/screenshot.png" alt="FocusHaze settings window" width="480">
</p>

## Download

FocusHaze is available on the **[Microsoft Store](https://apps.microsoft.com/detail/9P3J7F0RK3RT)**. It installs in one click and updates automatically, for both x64 and ARM64 PCs.

## Features

- Translucent haze under the active window; clicks go through it to the windows below
- Adjustable intensity and haze color
- Smooth fade when you switch windows, with an adjustable duration
- Dim all displays, only the display with the active window, or each display separately (every monitor keeps its most recently used window bright)
- Optional delay before dimming after you switch windows (up to 5 minutes)
- Optional taskbar dimming
- Excluded apps: windows of the apps you pick are never dimmed
- Light on memory: a few seconds after start-up, or after you close the settings or the menu, it uses only about 2–4 MB of RAM
- System tray icon: left-click opens settings, right-click opens a menu
- Global hotkey **Ctrl+Alt+H** to turn dimming on or off; change it to any combination or turn it off in the settings
- Optional start with Windows (straight to the tray)
- Single instance: launching it again opens the running app's settings
- 14 UI languages, switchable on the fly: English, Polish, German, French, Spanish, Italian, Portuguese, Dutch, Ukrainian, Russian, Turkish, Japanese, Korean and Simplified Chinese. The app follows your Windows display language by default.

## Requirements

- Windows 10 version 2004 (build 19041) or later; Windows 11 recommended
- To build from source: .NET 10 SDK

## Building

```bash
dotnet build -c Release
```

```bash
dotnet run
```

The app is unpackaged and bundles the Windows App SDK, so the build output folder can be copied anywhere. Pass `-p:Platform=ARM64` to build for ARM64.

See [CHANGELOG.md](CHANGELOG.md) for release history.

Settings are stored in `%LOCALAPPDATA%\FocusHaze\settings.json`.


## How it works

- `Core/DimOverlay.cs`: a native Win32 window (`WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`) filled with a solid color, with its opacity set through `SetLayeredWindowAttributes`.
- `Core/DimController.cs`: uses `SetWinEventHook` to watch foreground changes, minimizing, closing, hiding and showing of windows, then calls `SetWindowPos` to place the haze in the Z-order **directly beneath** the active window, so everything behind it is dimmed. With **each display separately**, every display gets its own haze (`Core/DimZone.cs`) beneath the highest window on that display. Windows of excluded apps stay bright through holes cut in the haze (`SetWindowRgn`), so the window order doesn't change. The haze disappears when the desktop is focused. The taskbar, the Alt+Tab switcher and the Start menu don't affect it.
- `Core/TrayHost.cs`: a hidden window that owns the tray icon, its context menu, the global hotkey and the signal from a second instance.
- `MainWindow.xaml`: the WinUI 3 settings window (Mica, custom title bar).

## Translations

UI strings live in `Localization/Strings.resx` (English, the fallback) and `Localization/Strings.<code>.resx`. To add a language:

1. Copy `Strings.resx` to `Strings.<code>.resx` (e.g. `Strings.cs.resx`) and translate the values.
2. Add the language code to `Loc.SupportedLanguages` in `Localization/Loc.cs`.

In XAML, bind text with `loc:Localize.Key="KeyName"`; in code, use `Loc.Get("KeyName")`.

Improvements to the existing translations are welcome too.

## Support

If FocusHaze helps you focus, you can buy me a coffee ☕

<a href="https://buymeacoffee.com/piotrosika"><img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy Me a Coffee" height="48"></a>

## Privacy

FocusHaze collects no data and makes no network connections. See [PRIVACY.md](PRIVACY.md).

## License

[MIT](LICENSE)
