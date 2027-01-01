using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Wamp.Models;

namespace Wamp.Views;

public partial class TracklistView : UserControl
{
    private IReadOnlyList<TrackItem> _allTracks = [];

    public event EventHandler<TrackItem>? TrackActivated;
    public event EventHandler? AddFilesRequested;
    public event EventHandler? ChangeFolderRequested;
    public event EventHandler? CloseRequested;

    public TracklistView()
    {
        InitializeComponent();
    }

    public void SetTracks(IReadOnlyList<TrackItem> tracks, TrackItem? activeTrack)
    {
        _allTracks = tracks;
        ApplyFilter();

        if (activeTrack is not null)
        {
            TrackListBox.SelectedItem = activeTrack;
            TrackListBox.ScrollIntoView(activeTrack);
        }
    }

    public void HighlightActiveTrack(TrackItem? activeTrack)
    {
        if (activeTrack is null) return;
        TrackListBox.SelectedItem = activeTrack;
        if (IsVisible)
        {
            TrackListBox.ScrollIntoView(activeTrack);
        }
    }

    private void ApplyFilter()
    {
        string query = SearchBox.Text?.Trim() ?? string.Empty;
        IEnumerable<TrackItem> filtered = string.IsNullOrEmpty(query)
            ? _allTracks
            : _allTracks.Where(t =>
                t.FileName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                t.Format.Contains(query, StringComparison.OrdinalIgnoreCase));

        var list = filtered.ToList();
        TrackListBox.ItemsSource = list;

        CountText.Text = string.IsNullOrEmpty(query)
            ? $"{_allTracks.Count} track{(_allTracks.Count == 1 ? "" : "s")}"
            : $"{list.Count} / {_allTracks.Count} shown";

        EmptyState.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
        => ApplyFilter();

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (TrackListBox.SelectedItem is TrackItem track)
        {
            TrackActivated?.Invoke(this, track);
        }
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && TrackListBox.SelectedItem is TrackItem track)
        {
            TrackActivated?.Invoke(this, track);
            e.Handled = true;
        }
    }

    private void OnAddFilesClick(object sender, RoutedEventArgs e)
        => AddFilesRequested?.Invoke(this, EventArgs.Empty);

    private void OnChangeFolderClick(object sender, RoutedEventArgs e)
        => ChangeFolderRequested?.Invoke(this, EventArgs.Empty);

    private void OnCloseClick(object sender, RoutedEventArgs e)
        => CloseRequested?.Invoke(this, EventArgs.Empty);
}
