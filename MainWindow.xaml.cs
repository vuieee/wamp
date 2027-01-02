using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;
using Wamp.Models;
using Wamp.Native;
using Wamp.Services;

namespace Wamp;

public partial class MainWindow : Window
{
    private enum ActiveView
    {
        Player,
        Tracklist,
        Settings
    }

    private readonly AppSettings _settings;
    private readonly AudioEngine _audio = new();
    private readonly SpectrumAnalyzer _analyzer;
    private readonly MediaKeysService _mediaKeys = new();
    private readonly float[] _sampleBuffer = new float[SpectrumAnalyzer.FftSize];
    private readonly Random _rng = new();
    private readonly List<TrackItem> _tracks = [];
    private readonly Stopwatch _frameClock = Stopwatch.StartNew();
    private readonly DispatcherTimer _toastTimer;

    private ActiveView _activeView = ActiveView.Player;
    private TrackItem? _currentTrack;
    private string _activeLibraryFolder = string.Empty;
    private bool _isDraggingSeek;
    private bool _isRenderingHooked;
    private TimeSpan _lastPositionUpdate;
    private TimeSpan _seekCooldownUntil;
    private TimeSpan _lastTrackSwitchTime;
    private double _lastFrameSeconds;
    private double _repeatAngle;
    private bool _lastVisualPlaying;
    private CancellationTokenSource? _scanCts;
    private readonly string[] _startupArgs;

    public MainWindow(string[] startupArgs)
    {
        _startupArgs = startupArgs;
        _settings = SettingsService.Load();
        _analyzer = new SpectrumAnalyzer(_settings.SpectrumBarCount);
        _analyzer.SetSensitivity(_settings.Sensitivity);

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.4) };
        _toastTimer.Tick += (_, _) => HideToast();

        InitializeComponent();

        ApplyThemeAndBackdrop(initial: true);
        ApplyFont();
        SyncControlsFromSettings();

        TitleBadge.SizeChanged += (_, _) => UpdateFrameCutouts();
        CaptionPanel.SizeChanged += (_, _) => UpdateFrameCutouts();
        CounterBadge.SizeChanged += (_, _) => UpdateFrameCutouts();
        StateChanged += OnWindowStateChanged;
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnClosing;
        IsVisibleChanged += (_, _) => UpdateRenderLoopState();

        WireEvents();
    }

    private void WireEvents()
    {
        _audio.TrackEnded += (_, _) => Dispatcher.InvokeAsync(OnTrackEnded);
        _audio.EngineError += (_, msg) => Dispatcher.InvokeAsync(() => ShowToast(msg, 3.2));

        _mediaKeys.PlayRequested += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            if (!_audio.IsPlaying && _currentTrack is not null) ResumePlayback();
        });
        _mediaKeys.PauseRequested += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            if (_audio.IsPlaying) PausePlayback();
        });
        _mediaKeys.NextRequested += (_, _) => Dispatcher.InvokeAsync(PlayNextTrack);
        _mediaKeys.PreviousRequested += (_, _) => Dispatcher.InvokeAsync(PlayPreviousTrack);

        TracklistView.TrackActivated += async (_, track) =>
        {
            if (ReferenceEquals(track, _currentTrack))
            {
                if (!_audio.IsPlaying)
                {
                    ResumePlayback();
                }
                else if ((_frameClock.Elapsed - _lastTrackSwitchTime).TotalMilliseconds >= 450)
                {
                    PausePlayback();
                }
                return;
            }

            await PlayTrackAsync(track, autoPlay: true);
        };
        TracklistView.AddFilesRequested += async (_, _) => await AddFilesViaDialogAsync();
        TracklistView.ChangeFolderRequested += async (_, _) => await OpenFolderViaDialogAsync();
        TracklistView.CloseRequested += (_, _) => SwitchView(ActiveView.Player);

        SettingsView.BackRequested += (_, _) => SwitchView(ActiveView.Player);
        SettingsView.ThemeChanged += (_, mode) =>
        {
            _settings.Theme = mode;
            ApplyThemeAndBackdrop(initial: false);
            SaveSettings();
        };
        SettingsView.FontChanged += (_, preset) =>
        {
            _settings.Font = preset;
            ApplyFont();
            Dispatcher.InvokeAsync(UpdateFrameCutouts, DispatcherPriority.Loaded);
            SaveSettings();
        };
        SettingsView.TitleBarChanged += (_, mode) =>
        {
            _settings.TitleBar = mode;
            UpdateTitleBadge();
            SaveSettings();
        };
        SettingsView.FolderPathChanged += (_, mode) =>
        {
            _settings.FolderPath = mode;
            UpdateLibraryDisplay(_activeLibraryFolder);
            SaveSettings();
        };
        SettingsView.TransparencyChanged += (_, enabled) =>
        {
            _settings.TransparencyEnabled = enabled;
            ApplyThemeAndBackdrop(initial: false);
            SaveSettings();
        };
        SettingsView.BackdropChanged += (_, style) =>
        {
            _settings.Backdrop = style;
            ApplyThemeAndBackdrop(initial: false);
            SaveSettings();
        };
        SettingsView.OutputDeviceChanged += async (_, deviceId) =>
        {
            _settings.AudioDeviceId = deviceId;
            await _audio.InitializeAsync(deviceId);
            UpdateRenderLoopState();
            SaveSettings();
        };
        SettingsView.BrowseLibraryRequested += async (_, _) => await OpenFolderViaDialogAsync();
        SettingsView.ScanSubfoldersChanged += async (_, scan) =>
        {
            _settings.ScanSubfolders = scan;
            SaveSettings();
            if (!string.IsNullOrEmpty(_activeLibraryFolder))
            {
                await LoadFolderAsync(_activeLibraryFolder, autoPlayFirst: false, preferredTrackPath: _currentTrack?.FilePath);
            }
        };
        SettingsView.RememberSessionChanged += (_, remember) =>
        {
            _settings.RememberSession = remember;
            SaveSettings();
        };
        SettingsView.BarCountChanged += (_, count) =>
        {
            _settings.SpectrumBarCount = count;
            _analyzer.Configure(count, _audio.SampleRate);
            SaveSettings();
        };
        SettingsView.GhostBarsChanged += (_, show) =>
        {
            _settings.ShowGhostBars = show;
            SaveSettings();
        };
        SettingsView.SensitivityChanged += (_, sens) =>
        {
            _settings.Sensitivity = sens;
            _analyzer.SetSensitivity(sens);
            SaveSettings();
        };
        SettingsView.SetDefaultAppRequested += (_, _) =>
        {
            FileAssociationService.RegisterAndOpenDefaultApps();
            ShowToast("Opened Windows Default apps");
        };
        SettingsView.ShortcutsRequested += (_, _) => ShowShortcutsModal();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        ApplyThemeAndBackdrop(initial: true);
        var hwnd = new WindowInteropHelper(this).Handle;
        _mediaKeys.Attach(hwnd);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateFrameCutouts();
        UpdateRenderLoopState();

        _audio.SetVolume(_settings.Volume, _settings.IsMuted);
        _ = _audio.InitializeAsync(_settings.AudioDeviceId);

        // Populate audio output devices in Settings asynchronously.
        _ = LoadAudioDevicesAsync();

        // Handle startup file/folder CLI args first.
        if (_startupArgs.Length > 0 && await HandleExternalPathsAsync(_startupArgs, autoPlay: true))
            return;

        // Otherwise restore remembered library folder or default user Music folder.
        string initialFolder = string.Empty;
        if (_settings.RememberSession && !string.IsNullOrWhiteSpace(_settings.LibraryFolder) && Directory.Exists(_settings.LibraryFolder))
        {
            initialFolder = _settings.LibraryFolder;
        }
        else
        {
            string musicDir = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (Directory.Exists(musicDir))
            {
                initialFolder = musicDir;
            }
        }

        if (!string.IsNullOrEmpty(initialFolder))
        {
            string? preferred = _settings.RememberSession ? _settings.LastTrackPath : null;
            await LoadFolderAsync(initialFolder, autoPlayFirst: false, preferredTrackPath: preferred);
        }
        else
        {
            UpdateLibraryDisplay(string.Empty);
            UpdateEmptyState();
        }
    }

    private async Task LoadAudioDevicesAsync()
    {
        var devices = await AudioEngine.GetOutputDevicesAsync();
        SettingsView.SetAudioDevices(devices, _settings.AudioDeviceId);
    }

    private void ApplyThemeAndBackdrop(bool initial)
    {
        bool isDark = DwmHelper.IsDarkThemeActive(_settings.Theme);
        App.ApplyTheme(isDark);

        RootContainer.SetResourceReference(
            Panel.BackgroundProperty,
            _settings.TransparencyEnabled ? "WindowAcrylicTintBrush" : "WindowOpaqueBgBrush");

        if (!initial || PresentationSource.FromVisual(this) is not null)
        {
            DwmHelper.ApplyWindowBackdrop(this, isDark, _settings.TransparencyEnabled, _settings.Backdrop);
        }

        // Refresh active button highlights after theme swap.
        UpdateToggleButtonHighlight(ShuffleBtn, _settings.ShuffleEnabled);
        UpdateToggleButtonHighlight(RepeatBtn, _settings.Repeat != RepeatMode.Off);
        UpdateToolbarActiveStates();
    }

    private void ApplyFont()
    {
        App.ApplyFont(_settings.Font);
    }

    private void SyncControlsFromSettings()
    {
        VolumeBars.Volume = _settings.Volume;
        VolumeBars.IsMuted = _settings.IsMuted;
        UpdateVolumeUI();
        UpdateToggleButtonHighlight(ShuffleBtn, _settings.ShuffleEnabled);
        ShuffleBtn.ToolTip = _settings.ShuffleEnabled ? "Shuffle: On (S)" : "Shuffle: Off (S)";
        UpdateRepeatUI();
        UpdatePlayPauseIcons(animate: false);
        UpdateTitleBadge();
        UpdateLibraryDisplay(_activeLibraryFolder);
        SettingsView.BindSettings(_settings, _activeLibraryFolder);
    }

    private void UpdateFrameCutouts()
    {
        ChromeFrame.TopLeftGapVisible = _settings.TitleBar != TitleBarMode.Minimal;
        ChromeFrame.TopLeftGapWidth = Math.Max(36, TitleBadge.ActualWidth + 3);
        ChromeFrame.TopRightGapWidth = Math.Max(80, CaptionPanel.ActualWidth + 7);
        ChromeFrame.BottomRightGapVisible = true;
        ChromeFrame.BottomRightGapWidth = Math.Max(64, CounterBadge.ActualWidth + 3);
    }

    private void UpdateTitleBadge()
    {
        switch (_settings.TitleBar)
        {
            case TitleBarMode.Minimal:
                TitleBadge.Visibility = Visibility.Collapsed;
                TitleBadgeText.Text = string.Empty;
                break;
            case TitleBarMode.Track:
                TitleBadge.Visibility = Visibility.Visible;
                TitleBadgeText.Text = _currentTrack is not null
                    ? $"wamp · {_currentTrack.DisplayTitle}"
                    : "wamp";
                break;
            default:
                TitleBadge.Visibility = Visibility.Visible;
                TitleBadgeText.Text = "wamp";
                break;
        }

        Title = _currentTrack is not null ? $"{_currentTrack.DisplayTitle} — wamp" : "wamp";
        Dispatcher.InvokeAsync(UpdateFrameCutouts, DispatcherPriority.Loaded);
    }

    private void UpdateLibraryDisplay(string path)
    {
        SettingsView.UpdateLibraryPath(path);

        if (_settings.FolderPath == FolderPathMode.Hidden)
        {
            FolderPathBtn.Visibility = Visibility.Collapsed;
            return;
        }

        FolderPathBtn.Visibility = Visibility.Visible;
        FolderPathText.ToolTip = null;

        if (string.IsNullOrWhiteSpace(path))
        {
            FolderPathText.Text = "Open music folder...";
        }
        else if (_settings.FolderPath == FolderPathMode.FolderName)
        {
            string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string name = Path.GetFileName(trimmed);
            FolderPathText.Text = string.IsNullOrEmpty(name) ? trimmed : name;
        }
        else
        {
            FolderPathText.Text = path.Replace('\\', '/');
            FolderPathText.ToolTip = path;
        }
    }

    private void UpdateCounter()
    {
        int total = _tracks.Count;
        int current = _currentTrack?.Index ?? 0;
        TrackCounterText.Text = $"{current:D2} / {total:D2}";
        Dispatcher.InvokeAsync(UpdateFrameCutouts, DispatcherPriority.Loaded);
    }

    private void UpdateEmptyState()
    {
        bool empty = _tracks.Count == 0 && _activeView == ActiveView.Player;
        EmptyLibraryOverlay.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdatePlayPauseIcons(bool animate = true)
    {
        bool playing = _audio.IsPlaying;
        bool changed = playing != _lastVisualPlaying;
        _lastVisualPlaying = playing;

        PlayIcon.Visibility = playing ? Visibility.Collapsed : Visibility.Visible;
        PauseIcon.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
        PlayPauseBtn.ToolTip = playing ? "Pause (Space)" : "Play (Space)";
        _mediaKeys.UpdatePlaybackState(playing, _currentTrack is not null);

        if (animate && changed)
        {
            var incoming = playing ? PauseIcon : PlayIcon;
            var scale = playing ? PauseIconScale : PlayIconScale;
            var spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.65 };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.68, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = spring });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.68, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = spring });
            incoming.BeginAnimation(OpacityProperty, new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(140)));
        }
    }

    private void UpdateVolumeUI()
    {
        int pct = (int)Math.Round((_settings.IsMuted ? 0 : _settings.Volume) * 100);
        VolumePercentText.Text = $"{pct}%";
        VolumeBars.Volume = _settings.Volume;
        VolumeBars.IsMuted = _settings.IsMuted;
        bool mutedVisual = _settings.IsMuted || _settings.Volume <= 0.001;
        VolumeOnIcon.Visibility = mutedVisual ? Visibility.Collapsed : Visibility.Visible;
        VolumeMuteIcon.Visibility = mutedVisual ? Visibility.Visible : Visibility.Collapsed;
        MuteBtn.ToolTip = mutedVisual ? "Unmute (M)" : "Mute (M)";
    }

    private void UpdateToggleButtonHighlight(Button btn, bool active)
    {
        btn.SetResourceReference(
            Control.ForegroundProperty,
            active ? "TextPrimaryBrush" : "TextMutedBrush");
        btn.Opacity = active ? 1.0 : 0.72;
    }

    private void UpdateRepeatUI()
    {
        UpdateToggleButtonHighlight(RepeatBtn, _settings.Repeat != RepeatMode.Off);
        RepeatOneBadge.Visibility = _settings.Repeat == RepeatMode.One ? Visibility.Visible : Visibility.Collapsed;
        RepeatBtn.ToolTip = _settings.Repeat switch
        {
            RepeatMode.All => "Repeat: All (R)",
            RepeatMode.One => "Repeat: One (R)",
            _ => "Repeat: Off (R)"
        };
    }

    private void UpdateToolbarActiveStates()
    {
        PlaylistToggleBtn.SetResourceReference(
            Control.BackgroundProperty,
            _activeView == ActiveView.Tracklist ? "ButtonActiveBgBrush" : "ButtonBgBrush");
        PlaylistToggleBtn.SetResourceReference(
            Control.ForegroundProperty,
            _activeView == ActiveView.Tracklist ? "ButtonActiveFgBrush" : "TextPrimaryBrush");

        SettingsToggleBtn.SetResourceReference(
            Control.BackgroundProperty,
            _activeView == ActiveView.Settings ? "ButtonActiveBgBrush" : "ButtonBgBrush");
        SettingsToggleBtn.SetResourceReference(
            Control.ForegroundProperty,
            _activeView == ActiveView.Settings ? "ButtonActiveFgBrush" : "TextPrimaryBrush");
    }

    private void SwitchView(ActiveView target)
    {
        if (_activeView == target) return;
        _activeView = target;
        UpdateToolbarActiveStates();
        UpdateEmptyState();
        UpdateRenderLoopState();

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(170);

        if (target == ActiveView.Settings)
        {
            SettingsView.UpdateLibraryPath(_activeLibraryFolder);
            SettingsViewHost.Visibility = Visibility.Visible;
            SettingsViewHost.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });
            SettingsViewShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, dur) { EasingFunction = ease });

            var hidePlayer = new DoubleAnimation(0.0, dur) { EasingFunction = ease };
            hidePlayer.Completed += (_, _) =>
            {
                if (_activeView == ActiveView.Settings) PlayerShell.Visibility = Visibility.Collapsed;
            };
            PlayerShell.BeginAnimation(OpacityProperty, hidePlayer);
        }
        else
        {
            PlayerShell.Visibility = Visibility.Visible;
            PlayerShell.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, dur) { EasingFunction = ease });

            if (SettingsViewHost.Visibility == Visibility.Visible)
            {
                var hideSettings = new DoubleAnimation(0.0, dur) { EasingFunction = ease };
                hideSettings.Completed += (_, _) =>
                {
                    if (_activeView != ActiveView.Settings) SettingsViewHost.Visibility = Visibility.Collapsed;
                };
                SettingsViewHost.BeginAnimation(OpacityProperty, hideSettings);
                SettingsViewShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 12, dur) { EasingFunction = ease });
            }

            if (target == ActiveView.Tracklist)
            {
                TracklistView.SetTracks(_tracks, _currentTrack);
                TracklistHost.Visibility = Visibility.Visible;
                var dropEase = new CubicEase { EasingMode = EasingMode.EaseOut };
                TracklistHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = dropEase });
                TracklistShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-20, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = dropEase });

                if (VisualizerHost.Effect is not BlurEffect blur)
                {
                    blur = new BlurEffect
                    {
                        Radius = 0,
                        KernelType = KernelType.Gaussian,
                        RenderingBias = RenderingBias.Performance
                    };
                    VisualizerHost.Effect = blur;
                }
                blur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(blur.Radius, 16.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = dropEase });
                VisualizerHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0.45, TimeSpan.FromMilliseconds(240)) { EasingFunction = dropEase });
            }
            else
            {
                var closeEase = new CubicEase { EasingMode = EasingMode.EaseIn };
                var hideList = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = closeEase };
                hideList.Completed += (_, _) =>
                {
                    if (_activeView != ActiveView.Tracklist) TracklistHost.Visibility = Visibility.Collapsed;
                };
                TracklistHost.BeginAnimation(OpacityProperty, hideList);
                TracklistShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -14, TimeSpan.FromMilliseconds(150)) { EasingFunction = closeEase });

                if (VisualizerHost.Effect is BlurEffect blur)
                {
                    var unblur = new DoubleAnimation(blur.Radius, 0.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
                    unblur.Completed += (_, _) =>
                    {
                        if (_activeView == ActiveView.Player) VisualizerHost.Effect = null;
                    };
                    blur.BeginAnimation(BlurEffect.RadiusProperty, unblur);
                }
                VisualizerHost.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            }
        }
    }

    private async Task LoadFolderAsync(string folderPath, bool autoPlayFirst, string? preferredTrackPath = null)
    {
        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        var token = _scanCts.Token;

        _activeLibraryFolder = folderPath;
        _settings.LibraryFolder = folderPath;
        UpdateLibraryDisplay(folderPath);
        SaveSettings();

        try
        {
            var found = await AudioMetadataReader.ScanFolderAsync(folderPath, _settings.ScanSubfolders, token);
            if (token.IsCancellationRequested) return;

            _tracks.Clear();
            _tracks.AddRange(found);
            TracklistView.SetTracks(_tracks, null);
            UpdateEmptyState();
            UpdateCounter();

            if (_tracks.Count == 0)
            {
                _currentTrack = null;
                TrackTitleText.Text = "No audio files in folder";
                TrackSpecText.Text = "Drop files or choose another folder";
                TimeText.Text = "00:00 / 00:00";
                UpdateTitleBadge();
                return;
            }

            TrackItem toSelect = _tracks[0];
            if (!string.IsNullOrEmpty(preferredTrackPath))
            {
                var match = _tracks.FirstOrDefault(t => string.Equals(t.FilePath, preferredTrackPath, StringComparison.OrdinalIgnoreCase));
                if (match is not null) toSelect = match;
            }

            await PlayTrackAsync(toSelect, autoPlay: autoPlayFirst);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer folder scan.
        }
    }

    public async Task HandleIncomingPathsAsync(string[] paths)
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();

        if (paths.Length > 0)
        {
            await HandleExternalPathsAsync(paths, autoPlay: true);
        }
    }

    private async Task<bool> HandleExternalPathsAsync(string[] paths, bool autoPlay)
    {
        if (paths.Length == 0) return false;

        string first = paths[0];
        if (Directory.Exists(first))
        {
            await LoadFolderAsync(first, autoPlayFirst: autoPlay);
            return true;
        }

        var files = paths.Where(p => File.Exists(p) && AudioMetadataReader.IsSupportedFile(p)).ToList();
        if (files.Count == 0) return false;

        if (files.Count == 1)
        {
            string? dir = Path.GetDirectoryName(files[0]);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                await LoadFolderAsync(dir, autoPlayFirst: autoPlay, preferredTrackPath: files[0]);
                return true;
            }
        }

        _tracks.Clear();
        for (int i = 0; i < files.Count; i++)
        {
            _tracks.Add(AudioMetadataReader.ReadBasicMetadata(files[i], i + 1));
        }

        string? commonDir = Path.GetDirectoryName(files[0]);
        _activeLibraryFolder = commonDir ?? string.Empty;
        UpdateLibraryDisplay(_activeLibraryFolder);
        TracklistView.SetTracks(_tracks, null);
        UpdateEmptyState();
        await PlayTrackAsync(_tracks[0], autoPlay: autoPlay);
        return true;
    }

    private async Task PlayTrackAsync(TrackItem track, bool autoPlay)
    {
        if (_currentTrack is not null) _currentTrack.IsPlaying = false;
        _currentTrack = track;
        _currentTrack.IsPlaying = true;
        _lastTrackSwitchTime = _frameClock.Elapsed;
        _settings.LastTrackPath = track.FilePath;

        TrackTitleText.Text = track.IndexedName;
        TrackSpecText.Text = track.SpecLine;
        UpdateCounter();
        UpdateTitleBadge();
        TracklistView.HighlightActiveTrack(track);
        _mediaKeys.UpdateMetadata(track);

        _ = EnrichTrackMetadataAsync(track);

        bool loaded = await _audio.LoadTrackAsync(track.FilePath, autoPlay);
        if (loaded)
        {
            var dur = _audio.GetDuration();
            if (dur > TimeSpan.Zero && track.Duration == TimeSpan.Zero)
            {
                track.Duration = dur;
            }
            UpdateSeekUI(TimeSpan.Zero, track.Duration > TimeSpan.Zero ? track.Duration : dur);
        }

        UpdatePlayPauseIcons();
        UpdateRenderLoopState();
        SaveSettings();
    }

    private async Task EnrichTrackMetadataAsync(TrackItem track)
    {
        await AudioMetadataReader.EnrichFallbackMetadataAsync(track);
        if (_currentTrack == track)
        {
            TrackSpecText.Text = track.SpecLine;
        }
    }

    private void ResumePlayback()
    {
        if (_currentTrack is null)
        {
            if (_tracks.Count > 0)
            {
                _ = PlayTrackAsync(_tracks[0], autoPlay: true);
            }
            return;
        }

        _audio.Play();
        UpdatePlayPauseIcons();
        UpdateRenderLoopState();
    }

    private void PausePlayback()
    {
        _audio.Pause();
        UpdatePlayPauseIcons();
        UpdateRenderLoopState();
    }

    private void TogglePlayPause()
    {
        if (_audio.IsPlaying)
        {
            PausePlayback();
            ShowToast("Paused");
        }
        else if (_currentTrack is not null || _tracks.Count > 0)
        {
            ResumePlayback();
            ShowToast("Playing");
        }
    }

    private void OnTrackEnded()
    {
        if (_tracks.Count == 0)
        {
            UpdatePlayPauseIcons();
            return;
        }

        if (_settings.Repeat == RepeatMode.One && _currentTrack is not null)
        {
            _audio.Seek(TimeSpan.Zero);
            _audio.Play();
            var dur = _audio.GetDuration();
            if (dur <= TimeSpan.Zero) dur = _currentTrack.Duration;
            UpdateSeekUI(TimeSpan.Zero, dur);
            UpdatePlayPauseIcons();
            UpdateRenderLoopState();
            return;
        }

        int currentIdx = _currentTrack is not null ? _tracks.IndexOf(_currentTrack) : -1;
        if (_settings.ShuffleEnabled && _tracks.Count > 1)
        {
            int nextIdx;
            do { nextIdx = _rng.Next(_tracks.Count); } while (nextIdx == currentIdx);
            _ = PlayTrackAsync(_tracks[nextIdx], autoPlay: true);
            return;
        }

        int targetIdx = currentIdx + 1;
        if (targetIdx < _tracks.Count)
        {
            _ = PlayTrackAsync(_tracks[targetIdx], autoPlay: true);
        }
        else if (_settings.Repeat == RepeatMode.All)
        {
            _ = PlayTrackAsync(_tracks[0], autoPlay: true);
        }
        else
        {
            _audio.Stop();
            UpdateSeekUI(TimeSpan.Zero, _currentTrack?.Duration ?? TimeSpan.Zero);
            UpdatePlayPauseIcons();
        }
    }

    private void PlayNextTrack()
    {
        if (_tracks.Count == 0) return;
        int currentIdx = _currentTrack is not null ? _tracks.IndexOf(_currentTrack) : -1;
        int nextIdx;
        if (_settings.ShuffleEnabled && _tracks.Count > 1)
        {
            do { nextIdx = _rng.Next(_tracks.Count); } while (nextIdx == currentIdx);
        }
        else
        {
            nextIdx = (currentIdx + 1) % _tracks.Count;
        }
        _ = PlayTrackAsync(_tracks[nextIdx], autoPlay: true);
    }

    private void PlayPreviousTrack()
    {
        if (_tracks.Count == 0) return;
        if (_audio.GetPosition() > TimeSpan.FromSeconds(3.0))
        {
            _audio.Seek(TimeSpan.Zero);
            return;
        }

        int currentIdx = _currentTrack is not null ? _tracks.IndexOf(_currentTrack) : 0;
        int prevIdx = currentIdx - 1 < 0 ? _tracks.Count - 1 : currentIdx - 1;
        _ = PlayTrackAsync(_tracks[prevIdx], autoPlay: true);
    }

    private void UpdateSeekUI(TimeSpan pos, TimeSpan dur)
    {
        if (_isDraggingSeek) return;
        TimeText.Text = $"{TrackItem.FormatTime(pos)} / {TrackItem.FormatTime(dur)}";
        SeekBar.Progress = dur.TotalSeconds > 0.01
            ? Math.Clamp(pos.TotalSeconds / dur.TotalSeconds, 0.0, 1.0)
            : 0.0;
    }

    private void SeekToProgress(double progress)
    {
        var dur = _audio.GetDuration();
        if (dur <= TimeSpan.Zero && _currentTrack is not null) dur = _currentTrack.Duration;
        if (dur <= TimeSpan.Zero) return;

        double clamped = Math.Clamp(progress, 0.0, 1.0);
        var target = TimeSpan.FromSeconds(dur.TotalSeconds * clamped);
        _audio.Seek(target);
        _seekCooldownUntil = _frameClock.Elapsed + TimeSpan.FromMilliseconds(280);
        SeekBar.Progress = clamped;
        TimeText.Text = $"{TrackItem.FormatTime(target)} / {TrackItem.FormatTime(dur)}";
    }

    private void SeekBy(TimeSpan delta)
    {
        if (_currentTrack is null) return;
        var dur = _audio.GetDuration();
        if (dur <= TimeSpan.Zero) dur = _currentTrack.Duration;
        if (dur <= TimeSpan.Zero) return;

        var target = _audio.GetPosition() + delta;
        if (target < TimeSpan.Zero) target = TimeSpan.Zero;
        if (target > dur) target = dur;

        _audio.Seek(target);
        _seekCooldownUntil = _frameClock.Elapsed + TimeSpan.FromMilliseconds(280);
        SeekBar.Progress = target.TotalSeconds / dur.TotalSeconds;
        TimeText.Text = $"{TrackItem.FormatTime(target)} / {TrackItem.FormatTime(dur)}";

        string prefix = delta >= TimeSpan.Zero ? $"+{(int)delta.TotalSeconds}s" : $"{(int)delta.TotalSeconds}s";
        ShowToast($"{prefix} · {TrackItem.FormatTime(target)}", 0.9);
    }

    // Native refresh-rate visualizer render loop (0% CPU when paused, minimized, or in Settings).
    private void UpdateRenderLoopState()
    {
        bool viewShowsViz = IsVisible && WindowState != WindowState.Minimized && _activeView != ActiveView.Settings;
        _audio.SetVisualizerActive(viewShowsViz);

        bool shouldRun = viewShowsViz && (_audio.IsPlaying || !_analyzer.IsSettled);
        if (shouldRun && !_isRenderingHooked)
        {
            _lastFrameSeconds = _frameClock.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += OnRenderTick;
            _isRenderingHooked = true;
        }
        else if (!shouldRun && _isRenderingHooked)
        {
            CompositionTarget.Rendering -= OnRenderTick;
            _isRenderingHooked = false;
        }
    }

    private void OnRenderTick(object? sender, EventArgs e)
    {
        double nowSeconds = _frameClock.Elapsed.TotalSeconds;
        float dt = (float)(nowSeconds - _lastFrameSeconds);
        _lastFrameSeconds = nowSeconds;

        bool playing = _audio.IsPlaying;
        if (playing)
        {
            _audio.CopyLatestSamples(_sampleBuffer);
        }

        _analyzer.Update(_sampleBuffer, _audio.SampleRate, dt, playing);
        if (_activeView != ActiveView.Settings)
        {
            Visualizer.UpdateFrame(_analyzer.Bars, _analyzer.GhostBars, _analyzer.BarCount, _settings.ShowGhostBars);
        }

        if (!playing && _analyzer.IsSettled && _isRenderingHooked)
        {
            CompositionTarget.Rendering -= OnRenderTick;
            _isRenderingHooked = false;
            return;
        }

        // Lightweight throttled position/time readout update (~5 Hz).
        var elapsed = _frameClock.Elapsed;
        if (playing && !_isDraggingSeek && elapsed >= _seekCooldownUntil && (elapsed - _lastPositionUpdate).TotalMilliseconds >= 180)
        {
            _lastPositionUpdate = elapsed;
            var pos = _audio.GetPosition();
            var dur = _audio.GetDuration();
            if (dur <= TimeSpan.Zero && _currentTrack is not null) dur = _currentTrack.Duration;
            UpdateSeekUI(pos, dur);
        }
    }

    private async Task OpenFolderViaDialogAsync()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select music folder",
            Multiselect = false
        };
        if (Directory.Exists(_activeLibraryFolder))
        {
            dialog.InitialDirectory = _activeLibraryFolder;
        }

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            await LoadFolderAsync(dialog.FolderName, autoPlayFirst: true);
        }
    }

    private async Task AddFilesViaDialogAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Add audio files",
            Multiselect = true,
            Filter = "Audio Files|*.flac;*.mp3;*.wav;*.m4a;*.aac;*.wma;*.ogg;*.opus;*.aiff;*.aif|All Files|*.*"
        };

        if (dialog.ShowDialog(this) == true && dialog.FileNames.Length > 0)
        {
            bool wasEmpty = _tracks.Count == 0;
            int nextIndex = _tracks.Count + 1;
            var existingPaths = _tracks.Select(t => t.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (string file in dialog.FileNames)
            {
                if (existingPaths.Add(file) && AudioMetadataReader.IsSupportedFile(file))
                {
                    _tracks.Add(AudioMetadataReader.ReadBasicMetadata(file, nextIndex++));
                }
            }

            TracklistView.SetTracks(_tracks, _currentTrack);
            UpdateCounter();
            UpdateEmptyState();

            if (wasEmpty && _tracks.Count > 0)
            {
                await PlayTrackAsync(_tracks[0], autoPlay: true);
            }
        }
    }

    private void ShowToast(string message, double durationSeconds = 1.4)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        ToastText.Text = message;
        ToastBorder.Visibility = Visibility.Visible;
        ToastBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
        ToastScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        ToastScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(durationSeconds);
        _toastTimer.Start();
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease };
        fade.Completed += (_, _) => ToastBorder.Visibility = Visibility.Collapsed;
        ToastBorder.BeginAnimation(OpacityProperty, fade);
        ToastScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.96, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        ToastScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.96, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    private void ShowShortcutsModal()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        ShortcutsOverlay.Visibility = Visibility.Visible;
        ShortcutsOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
        ShortcutsCardShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    private void HideShortcutsModal()
    {
        if (ShortcutsOverlay.Visibility != Visibility.Visible) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease };
        fade.Completed += (_, _) => ShortcutsOverlay.Visibility = Visibility.Collapsed;
        ShortcutsOverlay.BeginAnimation(OpacityProperty, fade);
        ShortcutsCardShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 10, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
    }

    private void OnShortcutsBackdropClick(object sender, MouseButtonEventArgs e)
        => HideShortcutsModal();

    private void OnShortcutsCardClick(object sender, MouseButtonEventArgs e)
        => e.Handled = true;

    private void OnCloseShortcutsClick(object sender, RoutedEventArgs e)
        => HideShortcutsModal();

    private void SaveSettings() => SettingsService.Save(_settings);

    // --- UI Event Handlers ---

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject src && IsInsideButton(src)) return;

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
        }
        else if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private static bool IsInsideButton(DependencyObject element)
    {
        DependencyObject? curr = element;
        while (curr is not null)
        {
            if (curr is Button) return true;
            curr = VisualTreeHelper.GetParent(curr);
        }
        return false;
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        // Compensate Windows invisible resize border when maximized so framed chrome stays crisp.
        RootContainer.Margin = WindowState == WindowState.Maximized
            ? new Thickness(7)
            : new Thickness(0);
        UpdateRenderLoopState();
    }

    private async void OnOpenFolderClick(object sender, RoutedEventArgs e)
        => await OpenFolderViaDialogAsync();

    private void OnTogglePlaylistClick(object sender, RoutedEventArgs e)
        => SwitchView(_activeView == ActiveView.Tracklist ? ActiveView.Player : ActiveView.Tracklist);

    private void OnOpenSettingsClick(object sender, RoutedEventArgs e)
        => SwitchView(_activeView == ActiveView.Settings ? ActiveView.Player : ActiveView.Settings);

    private void OnSettingsBtnMouseEnter(object sender, MouseEventArgs e)
    {
        SettingsGearRotate.BeginAnimation(
            RotateTransform.AngleProperty,
            new DoubleAnimation(45.0, TimeSpan.FromMilliseconds(260))
            {
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 }
            });
    }

    private void OnSettingsBtnMouseLeave(object sender, MouseEventArgs e)
    {
        SettingsGearRotate.BeginAnimation(
            RotateTransform.AngleProperty,
            new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(240))
            {
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 }
            });
    }

    private static void AnimateNudge(TranslateTransform transform, double offset)
    {
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(offset, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(65)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(295)),
            new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.7 }));
        transform.BeginAnimation(TranslateTransform.XProperty, anim);
    }

    private void OnPlayPauseClick(object sender, RoutedEventArgs e) => TogglePlayPause();
    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        AnimateNudge(NextIconShift, 4.0);
        PlayNextTrack();
    }
    private void OnPreviousClick(object sender, RoutedEventArgs e)
    {
        AnimateNudge(PrevIconShift, -4.0);
        PlayPreviousTrack();
    }

    private void OnShuffleClick(object sender, RoutedEventArgs e)
    {
        _settings.ShuffleEnabled = !_settings.ShuffleEnabled;
        UpdateToggleButtonHighlight(ShuffleBtn, _settings.ShuffleEnabled);
        ShuffleBtn.ToolTip = _settings.ShuffleEnabled ? "Shuffle: On (S)" : "Shuffle: Off (S)";

        var spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.72 };
        ShuffleIconScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.78, 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = spring });
        ShuffleIconScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.78, 1.0, TimeSpan.FromMilliseconds(240)) { EasingFunction = spring });

        ShowToast(_settings.ShuffleEnabled ? "Shuffle: On" : "Shuffle: Off");
        SaveSettings();
    }

    private void OnRepeatClick(object sender, RoutedEventArgs e)
    {
        _settings.Repeat = _settings.Repeat switch
        {
            RepeatMode.Off => RepeatMode.All,
            RepeatMode.All => RepeatMode.One,
            _ => RepeatMode.Off
        };
        UpdateRepeatUI();

        _repeatAngle += 180.0;
        RepeatIconRotate.BeginAnimation(
            RotateTransform.AngleProperty,
            new DoubleAnimation(_repeatAngle, TimeSpan.FromMilliseconds(300))
            {
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 }
            });

        ShowToast(_settings.Repeat switch
        {
            RepeatMode.All => "Repeat: All",
            RepeatMode.One => "Repeat: One",
            _ => "Repeat: Off"
        });
        SaveSettings();
    }

    private void OnMuteClick(object sender, RoutedEventArgs e)
    {
        _settings.IsMuted = !_settings.IsMuted;
        _audio.SetVolume(_settings.Volume, _settings.IsMuted);
        UpdateVolumeUI();
        int pct = (int)Math.Round(_settings.Volume * 100);
        ShowToast(_settings.IsMuted ? "Muted" : $"Unmuted ({pct}%)");
        SaveSettings();
    }

    private void OnVolumeBarChanged(object? sender, double newVolume)
    {
        _settings.Volume = Math.Clamp(newVolume, 0.0, 1.0);
        if (_settings.Volume > 0.001) _settings.IsMuted = false;
        _audio.SetVolume(_settings.Volume, _settings.IsMuted);
        UpdateVolumeUI();
        SaveSettings();
    }

    private void OnSeekStarted(object? sender, EventArgs e) => _isDraggingSeek = true;

    private void OnSeekPreview(object? sender, double progress)
    {
        var dur = _audio.GetDuration();
        if (dur <= TimeSpan.Zero && _currentTrack is not null) dur = _currentTrack.Duration;
        if (dur > TimeSpan.Zero)
        {
            var preview = TimeSpan.FromSeconds(dur.TotalSeconds * Math.Clamp(progress, 0.0, 1.0));
            TimeText.Text = $"{TrackItem.FormatTime(preview)} / {TrackItem.FormatTime(dur)}";
        }
    }

    private void OnSeekCommitted(object? sender, double progress)
    {
        _isDraggingSeek = false;
        SeekToProgress(progress);
    }

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnWindowDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
        {
            await HandleExternalPathsAsync(paths, autoPlay: true);
        }
    }

    private async void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Don't hijack typing inside the tracklist filter search box.
        if (Keyboard.FocusedElement is TextBox)
        {
            if (e.Key == Key.Escape)
            {
                SwitchView(ActiveView.Player);
                e.Handled = true;
            }
            return;
        }

        // Let open ComboBox popups handle navigation keys naturally.
        if (Keyboard.FocusedElement is DependencyObject focused && IsInsideOpenComboBox(focused))
        {
            return;
        }

        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;

        switch (e.Key)
        {
            case Key.Space:
                TogglePlayPause();
                e.Handled = true;
                break;
            case Key.Left when ctrl:
                PlayPreviousTrack();
                e.Handled = true;
                break;
            case Key.Right when ctrl:
                PlayNextTrack();
                e.Handled = true;
                break;
            case Key.Left:
                SeekBy(TimeSpan.FromSeconds(-5));
                e.Handled = true;
                break;
            case Key.Right:
                SeekBy(TimeSpan.FromSeconds(5));
                e.Handled = true;
                break;
            case Key.Up:
                OnVolumeBarChanged(this, _settings.Volume + 0.05);
                e.Handled = true;
                break;
            case Key.Down:
                OnVolumeBarChanged(this, _settings.Volume - 0.05);
                e.Handled = true;
                break;
            case Key.M:
                OnMuteClick(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.S:
                OnShuffleClick(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.R:
                OnRepeatClick(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.L:
                OnTogglePlaylistClick(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.OemComma when ctrl:
                OnOpenSettingsClick(this, new RoutedEventArgs());
                e.Handled = true;
                break;
            case Key.O when ctrl:
                await OpenFolderViaDialogAsync();
                e.Handled = true;
                break;
            case Key.Escape when ShortcutsOverlay.Visibility == Visibility.Visible:
                HideShortcutsModal();
                e.Handled = true;
                break;
            case Key.Escape when _activeView != ActiveView.Player:
                SwitchView(ActiveView.Player);
                e.Handled = true;
                break;
        }
    }

    private static bool IsInsideOpenComboBox(DependencyObject element)
    {
        DependencyObject? curr = element;
        while (curr is not null)
        {
            if (curr is ComboBox cb && cb.IsDropDownOpen) return true;
            curr = VisualTreeHelper.GetParent(curr);
        }
        return false;
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _scanCts?.Cancel();
        if (_isRenderingHooked)
        {
            CompositionTarget.Rendering -= OnRenderTick;
            _isRenderingHooked = false;
        }

        // Hide immediately so the window disappears in <10ms while audio/COM tears down off-thread.
        Hide();
        SaveSettings();

        var audio = _audio;
        var mediaKeys = _mediaKeys;
        audio.Pause();
        Task.Run(() =>
        {
            try { mediaKeys.Dispose(); } catch { }
            try { audio.Dispose(); } catch { }
        });
    }
}
