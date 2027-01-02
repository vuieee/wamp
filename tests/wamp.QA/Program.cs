using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using Wamp.Controls;
using Wamp.Models;
using Wamp.Services;

namespace Wamp.QA;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    [STAThread]
    private static int Main()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"wamp-qa-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            Console.WriteLine("wamp QA Suite");
            Console.WriteLine(new string('-', 44));

            Run("WAV metadata parser (24-bit / 48kHz / 2s)", () => TestWavMetadata(tempDir));
            Run("FLAC metadata parser (24-bit / 96kHz / 4s)", () => TestFlacMetadata(tempDir));
            Run("MP3 metadata parser (44.1kHz / 320 kbps)", () => TestMp3Metadata(tempDir));
            Run("SpectrumAnalyzer FFT, ghost lag & sensitivity", TestSpectrumAnalyzer);
            Run("AppSettings JSON round-trip & TrackItem time", TestSettingsAndFormatting);
            Run("WPF theme parity & custom control templates", TestWpfThemesAndControls);

            Console.WriteLine(new string('-', 44));
            Console.WriteLine($"Result: {_passed} passed, {_failed} failed");
            return _failed == 0 ? 0 : 1;
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
            catch { }
        }
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}");
            Console.WriteLine($"       {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void TestWavMetadata(string dir)
    {
        string path = Path.Combine(dir, "sample.wav");
        const int sampleRate = 48000;
        const int channels = 2;
        const int bitsPerSample = 24;
        const int seconds = 2;
        int blockAlign = channels * (bitsPerSample / 8);
        int byteRate = sampleRate * blockAlign;
        int dataSize = sampleRate * seconds * blockAlign;

        using (var fs = File.Create(path))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write("RIFF"u8);
            bw.Write(36 + dataSize);
            bw.Write("WAVE"u8);
            bw.Write("fmt "u8);
            bw.Write(16);
            bw.Write((ushort)1);
            bw.Write((ushort)channels);
            bw.Write(sampleRate);
            bw.Write(byteRate);
            bw.Write((ushort)blockAlign);
            bw.Write((ushort)bitsPerSample);
            bw.Write("data"u8);
            bw.Write(dataSize);
            bw.Write(new byte[dataSize]);
        }

        var track = AudioMetadataReader.ReadBasicMetadata(path, 1);
        Assert(track.Format == "WAV", $"Expected WAV format, got {track.Format}");
        Assert(track.BitDepth == 24, $"Expected 24-bit, got {track.BitDepth}");
        Assert(track.SampleRateHz == 48000, $"Expected 48000 Hz, got {track.SampleRateHz}");
        Assert(track.BitrateKbps == 2304, $"Expected 2304 kbps, got {track.BitrateKbps}");
        Assert(Math.Abs(track.Duration.TotalSeconds - 2.0) < 0.01, $"Expected 2.0s duration, got {track.Duration.TotalSeconds}");
        Assert(track.SpecLine == "WAV • 24-BIT / 48kHz • 2,304 kbps", $"Unexpected SpecLine: {track.SpecLine}");
    }

    private static void TestFlacMetadata(string dir)
    {
        string path = Path.Combine(dir, "sample.flac");
        // Minimal 42-byte fLaC + STREAMINFO block: 96000 Hz, 2 channels, 24-bit, 384000 total samples (4.0s).
        byte[] header = new byte[42];
        header[0] = (byte)'f';
        header[1] = (byte)'L';
        header[2] = (byte)'a';
        header[3] = (byte)'C';
        header[4] = 0x80; // Last metadata block + STREAMINFO (0)
        header[5] = 0;
        header[6] = 0;
        header[7] = 34;   // STREAMINFO length

        const int sampleRate = 96000;
        const int channelsMinus1 = 1;
        const int bpsMinus1 = 23;
        const long totalSamples = 384000; // 4.0s @ 96kHz

        header[18] = (byte)((sampleRate >> 12) & 0xFF);
        header[19] = (byte)((sampleRate >> 4) & 0xFF);
        header[20] = (byte)(((sampleRate & 0x0F) << 4) | ((channelsMinus1 & 0x07) << 1) | ((bpsMinus1 >> 4) & 0x01));
        header[21] = (byte)(((bpsMinus1 & 0x0F) << 4) | (int)((totalSamples >> 32) & 0x0F));
        header[22] = (byte)((totalSamples >> 24) & 0xFF);
        header[23] = (byte)((totalSamples >> 16) & 0xFF);
        header[24] = (byte)((totalSamples >> 8) & 0xFF);
        header[25] = (byte)(totalSamples & 0xFF);

        File.WriteAllBytes(path, header);

        var track = AudioMetadataReader.ReadBasicMetadata(path, 2);
        Assert(track.Format == "FLAC", $"Expected FLAC format, got {track.Format}");
        Assert(track.BitDepth == 24, $"Expected 24-bit, got {track.BitDepth}");
        Assert(track.SampleRateHz == 96000, $"Expected 96000 Hz, got {track.SampleRateHz}");
        Assert(track.DurationText == "00:04", $"Expected 00:04, got {track.DurationText}");
        Assert(track.SpecLine.StartsWith("FLAC • 24-BIT / 96kHz", StringComparison.Ordinal), $"Unexpected SpecLine: {track.SpecLine}");
    }

    private static void TestMp3Metadata(string dir)
    {
        string path = Path.Combine(dir, "sample.mp3");
        // MPEG1 Layer III, 320 kbps (idx 14), 44100 Hz (idx 0), stereo (mode 0).
        byte[] data = new byte[4176];
        data[0] = 0xFF;
        data[1] = 0xFB; // Sync + MPEG1 + Layer III + no CRC
        data[2] = 0xE0; // 320 kbps + 44.1kHz
        data[3] = 0x00; // Stereo
        File.WriteAllBytes(path, data);

        var track = AudioMetadataReader.ReadBasicMetadata(path, 3);
        Assert(track.Format == "MP3", $"Expected MP3 format, got {track.Format}");
        Assert(track.SampleRateHz == 44100, $"Expected 44100 Hz, got {track.SampleRateHz}");
        Assert(track.BitrateKbps == 320, $"Expected 320 kbps, got {track.BitrateKbps}");
        Assert(track.SpecLine == "MP3 • 44.1kHz • 320 kbps", $"Unexpected SpecLine: {track.SpecLine}");
    }

    private static void TestSpectrumAnalyzer()
    {
        const int sr = 48000;
        float[] pcm = new float[SpectrumAnalyzer.FftSize];
        for (int i = 0; i < pcm.Length; i++)
        {
            double t = (double)i / sr;
            pcm[i] = (float)(
                0.35 * Math.Sin(2 * Math.PI * 120 * t) +
                0.30 * Math.Sin(2 * Math.PI * 1000 * t) +
                0.20 * Math.Sin(2 * Math.PI * 6000 * t));
        }

        var analyzer = new SpectrumAnalyzer(48, sr);
        for (int f = 0; f < 10; f++)
        {
            analyzer.Update(pcm, sr, 0.016f, isActive: true);
        }

        float[] activeBars = analyzer.Bars.ToArray();
        Assert(activeBars.Count(b => b > 0.35f) >= 3, "Expected >=3 active frequency peaks");
        Assert(activeBars.Max() > 0.5f, $"Expected max peak > 0.5, got {activeBars.Max():0.000}");

        // Verify ghost envelope decays slower than foreground bars.
        analyzer.Update(pcm, sr, 0.06f, isActive: false);
        bool ghostLags = analyzer.GhostBars.ToArray().Zip(analyzer.Bars.ToArray()).Any(p => p.First > p.Second + 0.05f);
        Assert(ghostLags, "Expected ghost bars to stay above active bars during decay");

        // Verify sensitivity ordering (Low < Normal < High).
        float PeakFor(VisualizerSensitivity sens)
        {
            var a = new SpectrumAnalyzer(48, sr);
            a.SetSensitivity(sens);
            float[] quiet = pcm.Select(s => s * 0.2f).ToArray();
            for (int f = 0; f < 12; f++) a.Update(quiet, sr, 0.016f, isActive: true);
            return a.Bars.ToArray().Max();
        }
        float low = PeakFor(VisualizerSensitivity.Low);
        float normal = PeakFor(VisualizerSensitivity.Normal);
        float high = PeakFor(VisualizerSensitivity.High);
        Assert(low < normal && normal < high, $"Expected Low < Normal < High, got {low:0.000}, {normal:0.000}, {high:0.000}");

        // Verify live bar count reconfiguration.
        foreach (int count in new[] { 32, 48, 64 })
        {
            analyzer.Configure(count, sr);
            Assert(analyzer.BarCount == count && analyzer.Bars.Length == count && analyzer.GhostBars.Length == count,
                $"Bar reconfiguration failed for {count}");
        }

        // Verify NaN / Infinity PCM samples never poison the analyzer permanently.
        float[] corrupt = pcm.ToArray();
        corrupt[10] = float.NaN;
        corrupt[200] = float.PositiveInfinity;
        corrupt[512] = float.NegativeInfinity;
        analyzer.Update(corrupt, sr, 0.016f, isActive: true);
        Assert(analyzer.Bars.ToArray().All(float.IsFinite) && analyzer.GhostBars.ToArray().All(float.IsFinite),
            "Analyzer produced non-finite bar values after NaN/Infinity input");

        for (int f = 0; f < 10; f++) analyzer.Update(pcm, sr, 0.016f, isActive: true);
        Assert(analyzer.Bars.ToArray().Max() > 0.4f,
            $"Analyzer failed to recover after NaN/Infinity input (max={analyzer.Bars.ToArray().Max():0.000})");

        // Verify settling on pause/outro and waking cleanly on loop restart.
        for (int f = 0; f < 120; f++) analyzer.Update(pcm, sr, 0.05f, isActive: false);
        Assert(analyzer.IsSettled, "Expected analyzer to settle after extended inactivity");

        for (int f = 0; f < 6; f++) analyzer.Update(pcm, sr, 0.016f, isActive: true);
        Assert(!analyzer.IsSettled && analyzer.Bars.ToArray().Max() > 0.3f,
            "Expected analyzer to wake and animate after settling");
    }

    private static void TestSettingsAndFormatting()
    {
        var opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() }
        };

        Assert(new AppSettings().FolderPath == FolderPathMode.FolderName, "Expected default FolderPath to be FolderName");

        var original = new AppSettings
        {
            Theme = Wamp.Models.ThemeMode.Light,
            Font = FontPreset.SegoeUI,
            TitleBar = TitleBarMode.Track,
            FolderPath = FolderPathMode.Hidden,
            TransparencyEnabled = false,
            Backdrop = BackdropStyle.MicaAlt,
            SpectrumBarCount = 64,
            ShowGhostBars = false,
            Sensitivity = VisualizerSensitivity.High,
            Volume = 0.72
        };

        string json = JsonSerializer.Serialize(original, opts);
        var copy = JsonSerializer.Deserialize<AppSettings>(json, opts)!;

        Assert(copy.Theme == original.Theme, "Theme round-trip mismatch");
        Assert(copy.Font == original.Font, "Font round-trip mismatch");
        Assert(copy.TitleBar == original.TitleBar, "TitleBar round-trip mismatch");
        Assert(copy.FolderPath == FolderPathMode.Hidden, "FolderPath round-trip mismatch");
        Assert(copy.TransparencyEnabled == original.TransparencyEnabled, "Transparency round-trip mismatch");
        Assert(copy.Backdrop == original.Backdrop, "Backdrop round-trip mismatch");
        Assert(copy.SpectrumBarCount == 64, "SpectrumBarCount round-trip mismatch");
        Assert(copy.Sensitivity == VisualizerSensitivity.High, "Sensitivity round-trip mismatch");
        Assert(Math.Abs(copy.Volume - 0.72) < 0.001, "Volume round-trip mismatch");

        Assert(TrackItem.FormatTime(TimeSpan.FromSeconds(84)) == "01:24", "Expected 01:24");
        Assert(TrackItem.FormatTime(new TimeSpan(1, 2, 3)) == "1:02:03", "Expected 1:02:03");
        Assert(TrackItem.FormatTime(TimeSpan.FromSeconds(-5)) == "00:00", "Expected negative clamp to 00:00");
    }

    private static void TestWpfThemesAndControls()
    {
        // Ensure pack://application:,,, URI scheme is registered without showing a window.
        _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        var dark = new ResourceDictionary { Source = new Uri("pack://application:,,,/wamp;component/Themes/DarkTheme.xaml", UriKind.Absolute) };
        var light = new ResourceDictionary { Source = new Uri("pack://application:,,,/wamp;component/Themes/LightTheme.xaml", UriKind.Absolute) };
        var controls = new ResourceDictionary { Source = new Uri("pack://application:,,,/wamp;component/Themes/Controls.xaml", UriKind.Absolute) };

        var darkKeys = dark.Keys.Cast<object>().Select(k => k.ToString()!).OrderBy(k => k).ToList();
        var lightKeys = light.Keys.Cast<object>().Select(k => k.ToString()!).OrderBy(k => k).ToList();

        var missingInLight = darkKeys.Except(lightKeys).ToList();
        var missingInDark = lightKeys.Except(darkKeys).ToList();
        Assert(missingInLight.Count == 0, $"Keys missing in LightTheme: {string.Join(", ", missingInLight)}");
        Assert(missingInDark.Count == 0, $"Keys missing in DarkTheme: {string.Join(", ", missingInDark)}");
        Assert(controls.Count > 0, "Controls.xaml loaded empty");

        // Instantiate all custom controls and apply templates (catches FrameworkElementFactory bugs).
        _ = new FramedChromeBorder();
        _ = new SpectrumVisualizer();
        _ = new VolumeBarControl();

        var seek = new SeekBarControl { Progress = 1.5 };
        Assert(seek.Progress == 1.0, $"Expected SeekBarControl.Progress clamped to 1.0, got {seek.Progress}");
        seek.Progress = -0.5;
        Assert(seek.Progress == 0.0, $"Expected SeekBarControl.Progress clamped to 0.0, got {seek.Progress}");

        var fading = new FadingTextBlock
        {
            Text = "01. A Very Long Track Name That Should Fade Smoothly Instead Of Ellipsis.flac",
            FontSize = 14
        };
        fading.Measure(new Size(120, 30));
        fading.Arrange(new Rect(0, 0, 120, 30));
        var mask = fading.OpacityMask as LinearGradientBrush;
        Assert(mask is not null, "Expected FadingTextBlock to apply gradient OpacityMask when overflowing");
        Assert(mask!.MappingMode == BrushMappingMode.Absolute, "Expected Absolute MappingMode so fade sits at visible edge");
        Assert(Math.Abs(mask.EndPoint.X - 120.0) < 0.01, $"Expected mask EndPoint.X=120, got {mask.EndPoint.X}");

        fading.Measure(new Size(1600, 30));
        fading.Arrange(new Rect(0, 0, 1600, 30));
        Assert(fading.OpacityMask is null, "Expected FadingTextBlock to clear OpacityMask when text fits");

        // Verify ScrollEdgeFade mask generation (no scroll, both edges, bottom-only).
        Assert(ScrollEdgeFade.CreateMask(300, 0, 0) is null, "Expected null ScrollEdgeFade mask when no edge fades");

        var bothMask = ScrollEdgeFade.CreateMask(300, 36, 36);
        Assert(bothMask is not null && bothMask.IsFrozen, "Expected frozen ScrollEdgeFade mask for both edges");
        Assert(bothMask!.MappingMode == BrushMappingMode.Absolute, "Expected Absolute MappingMode on ScrollEdgeFade mask");
        Assert(Math.Abs(bothMask.EndPoint.Y - 300.0) < 0.01, $"Expected EndPoint.Y=300, got {bothMask.EndPoint.Y}");
        Assert(bothMask.GradientStops[0].Color.A == 0 && bothMask.GradientStops[^1].Color.A == 0,
            "Expected transparent top/bottom stops on both-edge ScrollEdgeFade mask");
        Assert(bothMask.GradientStops.Any(s => s.Color.A == 255),
            "Expected opaque interior stops on both-edge ScrollEdgeFade mask");

        var bottomOnlyMask = ScrollEdgeFade.CreateMask(300, 0, 36);
        Assert(bottomOnlyMask is not null && bottomOnlyMask.GradientStops[0].Color.A == 255 && bottomOnlyMask.GradientStops[^1].Color.A == 0,
            "Expected opaque top and transparent bottom on bottom-only ScrollEdgeFade mask");

        // Verify SmoothScroll wheel step math and bounds clamping.
        Assert(Math.Abs(SmoothScroll.ComputeNextTarget(0, -120, 400) - 86.0) < 0.01,
            "Expected SmoothScroll single wheel notch down to advance 86px");
        Assert(SmoothScroll.ComputeNextTarget(20, 120, 400) == 0.0,
            "Expected SmoothScroll target clamped to 0 at top");
        Assert(SmoothScroll.ComputeNextTarget(380, -120, 400) == 400.0,
            "Expected SmoothScroll target clamped to scrollableHeight at bottom");

        var toggle = new FluentToggleSwitch();
        Assert(toggle.ApplyTemplate(), "FluentToggleSwitch.ApplyTemplate() returned false");
        toggle.IsOn = true;

        // Verify every custom animated button style resolves and applies its template cleanly.
        string[] buttonStyles =
        [
            "IconButtonStyle",
            "ToolbarSquareButtonStyle",
            "PlayPauseButtonStyle",
            "CaptionButtonStyle",
            "CaptionCloseButtonStyle",
            "WampActionButtonStyle",
            "LinkButtonStyle"
        ];
        foreach (string key in buttonStyles)
        {
            var style = controls[key] as Style;
            Assert(style is not null, $"Missing button style: {key}");
            var btn = new System.Windows.Controls.Button { Style = style };
            Assert(btn.ApplyTemplate(), $"ApplyTemplate() failed for {key}");

            btn.Measure(new Size(40, 30));
            var arrangeSize = btn.DesiredSize.Width > 0 && btn.DesiredSize.Height > 0
                ? btn.DesiredSize
                : new Size(30, 24);
            btn.Arrange(new Rect(new Point(0, 0), arrangeSize));
            var hit = VisualTreeHelper.HitTest(btn, new Point(2, 2));
            Assert(hit?.VisualHit is not null, $"Empty corner (2,2) is not hit-testable for {key}");
        }
    }
}
