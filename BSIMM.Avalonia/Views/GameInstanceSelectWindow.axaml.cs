using Avalonia.Controls;
using Avalonia.Interactivity;
using BeatSaberIndependentMapsManager.Services;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace BSIMM.Avalonia.Views;

internal partial class GameInstanceSelectWindow : Window
{
    private readonly List<GameInstanceItem> _items;

    /// <summary>Keys of instances confirmed for sync; only meaningful when the dialog closes via the confirm button.</summary>
    public List<string> SelectedKeys { get; private set; } = new();

    public bool RememberChoice { get; private set; }

    internal GameInstanceSelectWindow(IEnumerable<GameInstanceInfo> instances, IEnumerable<string> preselectedKeys)
    {
        InitializeComponent();
        var preselected = new HashSet<string>(preselectedKeys ?? Enumerable.Empty<string>());
        _items = instances
            .Select(i => new GameInstanceItem(i) { IsChecked = preselected.Contains(i.Key) })
            .ToList();
        InstanceList.ItemsSource = _items;
    }

    private void OnSelectAllClick(object? sender, RoutedEventArgs e)
    {
        foreach (var item in _items.Where(i => i.IsReady))
            item.IsChecked = true;
    }

    private void OnInvertClick(object? sender, RoutedEventArgs e)
    {
        foreach (var item in _items.Where(i => i.IsReady))
            item.IsChecked = !item.IsChecked;
    }

    private void OnConfirmClick(object? sender, RoutedEventArgs e)
    {
        SelectedKeys = _items.Where(i => i.IsChecked).Select(i => i.Key).ToList();
        RememberChoice = ChkRemember.IsChecked == true;
        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }

    private class GameInstanceItem : INotifyPropertyChanged
    {
        private bool _isChecked;

        public string Key { get; }
        public string Path { get; }
        public bool IsReady { get; }
        public string DisplayVersion { get; }
        public string StatusText { get; }

        public bool IsChecked
        {
            get => _isChecked;
            set
            {
                if (_isChecked == value) return;
                _isChecked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public GameInstanceItem(GameInstanceInfo info)
        {
            Key = info.Key;
            Path = info.GamePath;
            IsReady = info.SongCoreReady;
            DisplayVersion = "v" + info.Key;
            StatusText = info.ReadyLabel;
        }
    }
}
