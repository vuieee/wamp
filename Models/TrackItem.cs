using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Wamp.Models;

public sealed class TrackItem : INotifyPropertyChanged
{
    private int _index;
    private bool _isPlaying;
    private TimeSpan _duration;
    private int _bitrateKbps;

    public event PropertyChangedEventHandler? PropertyChanged;

    public int Index
    {
        get => _index;
        set
        {
            if (_index != value)
            {
                _index = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IndexText));
                OnPropertyChanged(nameof(IndexedName));
            }
        }
    }

    public required string FilePath { get; init; }
    public required string FileName { get; init; }
    public required string DisplayTitle { get; init; }
    public string Format { get; init; } = "AUDIO";
    public int SampleRateHz { get; init; }
    public int BitDepth { get; init; }
    public int Channels { get; init; }

    public int BitrateKbps
    {
        get => _bitrateKbps;
        set
        {
            if (_bitrateKbps != value)
            {
                _bitrateKbps = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SpecLine));
            }
        }
    }

    public TimeSpan Duration
    {
        get => _duration;
        set
        {
            if (_duration != value)
            {
                _duration = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(DurationText));
            }
        }
    }

    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            if (_isPlaying != value)
            {
                _isPlaying = value;
                OnPropertyChanged();
            }
        }
    }

    public string IndexText => $"{Index:D2}.";
    public string IndexedName => $"{Index:D2}. {FileName}";
    public string DurationText => FormatTime(Duration);

    public string SpecLine
    {
        get
        {
            var parts = new List<string>(3) { Format.ToUpperInvariant() };

            string srPart = FormatSampleRate(SampleRateHz);
            if (BitDepth > 0 && !string.IsNullOrEmpty(srPart))
            {
                parts.Add($"{BitDepth}-BIT / {srPart}");
            }
            else if (BitDepth > 0)
            {
                parts.Add($"{BitDepth}-BIT");
            }
            else if (!string.IsNullOrEmpty(srPart))
            {
                parts.Add(srPart);
            }

            if (BitrateKbps > 0)
            {
                parts.Add($"{BitrateKbps:N0} kbps");
            }

            return string.Join(" • ", parts);
        }
    }

    public static string FormatTime(TimeSpan time)
    {
        if (time < TimeSpan.Zero) time = TimeSpan.Zero;
        return time.TotalHours >= 1.0
            ? $"{(int)time.TotalHours}:{time.Minutes:D2}:{time.Seconds:D2}"
            : $"{time.Minutes:D2}:{time.Seconds:D2}";
    }

    private static string FormatSampleRate(int hz)
    {
        if (hz <= 0) return string.Empty;
        if (hz % 1000 == 0) return $"{hz / 1000}kHz";
        return $"{hz / 1000.0:0.#}kHz";
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
