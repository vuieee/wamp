using System.Runtime.InteropServices;
using Wamp.Models;
using Windows.Media;
using WinRT;

namespace Wamp.Services;

public sealed class MediaKeysService : IDisposable
{
    private static readonly Guid SmtcInteropIid = new("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a");
    private static readonly Guid SmtcIid = new("99fa3ff4-1742-42a6-902e-087d41f965ec");

    private SystemMediaTransportControls? _smtc;

    public event EventHandler? PlayRequested;
    public event EventHandler? PauseRequested;
    public event EventHandler? NextRequested;
    public event EventHandler? PreviousRequested;

    public unsafe void Attach(nint hwnd)
    {
        if (hwnd == 0) return;

        try
        {
            var factory = SystemMediaTransportControls.As<IWinRTObject>();
            nint factoryPtr = factory.NativeObject.ThisPtr;
            Guid interopIid = SmtcInteropIid;

            if (Marshal.QueryInterface(factoryPtr, in interopIid, out nint interopPtr) != 0 || interopPtr == 0)
                return;

            try
            {
                // ISystemMediaTransportControlsInterop inherits IInspectable (slots 0..5); GetForWindow is slot 6.
                nint* vtable = *(nint**)interopPtr;
                var getForWindow = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)vtable[6];

                Guid smtcIid = SmtcIid;
                nint smtcPtr = 0;
                if (getForWindow(interopPtr, hwnd, &smtcIid, &smtcPtr) == 0 && smtcPtr != 0)
                {
                    try
                    {
                        _smtc = MarshalInterface<SystemMediaTransportControls>.FromAbi(smtcPtr);
                    }
                    finally
                    {
                        Marshal.Release(smtcPtr);
                    }
                }
            }
            finally
            {
                Marshal.Release(interopPtr);
            }

            if (_smtc is null) return;

            _smtc.IsEnabled = true;
            _smtc.IsPlayEnabled = true;
            _smtc.IsPauseEnabled = true;
            _smtc.IsNextEnabled = true;
            _smtc.IsPreviousEnabled = true;
            _smtc.PlaybackStatus = MediaPlaybackStatus.Stopped;
            _smtc.ButtonPressed += OnButtonPressed;
        }
        catch
        {
            // Media keys are optional; silently ignore if SMTC interop is unavailable.
            _smtc = null;
        }
    }

    public void UpdatePlaybackState(bool isPlaying, bool hasTrack)
    {
        if (_smtc is null) return;
        try
        {
            _smtc.PlaybackStatus = !hasTrack
                ? MediaPlaybackStatus.Stopped
                : isPlaying
                    ? MediaPlaybackStatus.Playing
                    : MediaPlaybackStatus.Paused;
        }
        catch { }
    }

    public void UpdateMetadata(TrackItem? track)
    {
        if (_smtc is null) return;
        try
        {
            var updater = _smtc.DisplayUpdater;
            updater.ClearAll();
            if (track is not null)
            {
                updater.Type = MediaPlaybackType.Music;
                updater.MusicProperties.Title = track.DisplayTitle;
                updater.MusicProperties.Artist = track.SpecLine;
            }
            updater.Update();
        }
        catch { }
    }

    private void OnButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        switch (args.Button)
        {
            case SystemMediaTransportControlsButton.Play:
                PlayRequested?.Invoke(this, EventArgs.Empty);
                break;
            case SystemMediaTransportControlsButton.Pause:
                PauseRequested?.Invoke(this, EventArgs.Empty);
                break;
            case SystemMediaTransportControlsButton.Next:
                NextRequested?.Invoke(this, EventArgs.Empty);
                break;
            case SystemMediaTransportControlsButton.Previous:
                PreviousRequested?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    public void Dispose()
    {
        if (_smtc is not null)
        {
            try
            {
                _smtc.ButtonPressed -= OnButtonPressed;
                _smtc.IsEnabled = false;
            }
            catch { }
            _smtc = null;
        }
    }
}
