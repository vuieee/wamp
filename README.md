# wamp

> [!NOTE]
> This is an early personal project for Windows 11. Expect rough edges.

# Preview

![wamp opened](Assets/preview-empty.jpg)

![wamp playing a sample track](Assets/preview.png)

# Features

- A fast, offline Windows 11 audio player built with **C# / WPF** — no ads, no accounts, no telemetry, true Acrylic backdrop, floating real-time 2048-point FFT spectrum visualizer with peak ghost bars, native WinRT `AudioGraph` + WASAPI playback, and support for `.flac`, `.mp3`, `.wav`, `.m4a`, `.aac`, `.wma`, `.ogg`, `.opus`, and `.aiff`.
- In-window **Tracklist** with instant search, drag-and-drop files or folders, single-instance Explorer integration, centered action toasts, hardware media key support, and full keyboard shortcuts (`Space`, `Left`/`Right`, `Ctrl+Left`/`Right`, `Up`/`Down`, `M`, `S`, `R`, `L`, `Ctrl+,`, `Ctrl+O`, `Esc`).
- In-window **Settings** page with Dark/Light/System theme, Font preset, Title bar mode (`Full`, `Track`, `Minimal`), Transparency toggle, Backdrop style (`Acrylic`, `Mica`, `Mica Alt`), Output device picker, Music library options, Visualizer tuning, and Default apps shortcut.

# Installation

**[Download WampSetup.exe](https://github.com/vuieee/wamp/releases/latest/download/WampSetup.exe)** from the [Releases page](https://github.com/vuieee/wamp/releases) *(self-contained — no .NET runtime required)*, or grab the portable `wamp-win-x64.zip`.

The setup is not code-signed, so Windows may warn you. Click **More info**, then **Run anyway**.

After installing, choose **wamp** for your audio types in **Settings > Apps > Default apps**. To remove it, uninstall **wamp** from **Installed apps**.

To build from source with the **.NET 9 SDK**:

```powershell
dotnet build -c Release
.\bin\Release\net9.0-windows10.0.26100.0\wamp.exe
```

## Support

If you find wamp helpful, please consider giving it a ⭐️ or sponsoring development:

[![Sponsor on GitHub Sponsors](https://img.shields.io/badge/Sponsor-vuieee-db61a2?logo=githubsponsors&logoColor=white)](https://github.com/sponsors/vuieee)

## Contributing

Contributions are welcome. Open an issue to report a bug or suggest a change, or send a pull request.

## Thanks to All Contributors

[![Contributors](https://contrib.rocks/image?repo=vuieee/wamp)](https://github.com/vuieee/wamp/graphs/contributors)
