# wamp

Minimalist Windows 11 Acrylic audio player built in native **C# / WPF (.NET 9)** with WinRT `AudioGraph` + WASAPI playback and zero external NuGet dependencies.

## Features

- **Windows 11 Acrylic / Mica / Mica Alt** backdrop with Dark, Light, and System themes
- **Floating real-time spectrum visualizer** — zero-allocation 2048-point Radix-2 FFT with dual-layer peak ghost bars at native refresh rate
- **Wide format support** — `.flac`, `.mp3`, `.wav`, `.m4a`, `.aac`, `.wma`, `.ogg`, `.opus`, `.aiff`
- **Fast header metadata parsing** — sample rate, bit depth, bitrate, and duration parsed directly for FLAC, WAV, and MP3
- **Single-instance Explorer integration** — register as default Windows audio player and open files directly into the running window
- **Hardware media keys** via Windows `SystemMediaTransportControls`
- **Fluent card-based Settings** — theme, font preset, title bar mode, backdrop material, output device, library folder, and visualizer tuning
- **Drag & drop** audio files or folders anywhere on the window

## Keyboard Shortcuts

| Shortcut | Action |
| --- | --- |
| `Space` | Play / Pause |
| `Left` / `Right` | Seek ±5 seconds |
| `Ctrl + Left` / `Right` | Previous / Next track |
| `Up` / `Down` | Volume ±5% |
| `M` | Mute / Unmute |
| `S` | Toggle Shuffle |
| `R` | Cycle Repeat (`Off` / `All` / `One`) |
| `L` | Toggle Playlist |
| `Ctrl + ,` | Open Settings |
| `Ctrl + O` | Open Music Folder |
| `Esc` | Return / Close overlay |

## Build & Run

Requires **.NET 9 SDK** on **Windows 10/11**.

```powershell
dotnet build -c Release
.\bin\Release\net9.0-windows10.0.26100.0\wamp.exe
```

Or run directly:

```powershell
dotnet run -c Release
```

## License

MIT © [vuieee](https://github.com/vuieee)
