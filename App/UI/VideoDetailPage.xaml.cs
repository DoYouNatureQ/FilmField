using FilmField.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;

namespace FilmField.Views;

public sealed partial class VideoDetailPage : Page
{
    private LibraryEntry _entry = new() { Kind = LibraryEntryKind.Video };

    public VideoDetailPage()
    {
        InitializeComponent();
    }

    internal string L(string key) => LocalizationService.L(key);

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        var path = e.Parameter as string ?? "";
        _entry = LibraryService.Instance.EntryOf(path);
        BackButton.Visibility = Frame.CanGoBack ? Visibility.Visible : Visibility.Collapsed;
        TitleText.Text = _entry.Name;
        NameText.Text = _entry.Name;
        KindText.Text = LocalizationService.L("视频 · {0}", FormatSize(_entry.SizeBytes));

        var exists = File.Exists(_entry.Path);
        PlayButton.IsEnabled = exists;
        ToolTipService.SetToolTip(PlayButton, exists ? null : L("文件不存在或已移动"));

        BuildInfoRows();
        _ = LoadPosterAsync();
    }

    private void BuildInfoRows()
    {
        InfoRows.Children.Clear();
        InfoRows.Children.Add(InfoRow(L("位置"), _entry.Path));
        if (SubtitlePathOf(_entry) is { } subtitlePath)
        {
            InfoRows.Children.Add(InfoRow(L("字幕"), subtitlePath));
        }
        InfoRows.Children.Add(InfoRow(L("大小"), FormatSize(_entry.SizeBytes)));
        InfoRows.Children.Add(InfoRow(L("时长"), _entry.DurationSeconds > 1
            ? FormatDuration(TimeSpan.FromSeconds(_entry.DurationSeconds))
            : L("未知")));
        InfoRows.Children.Add(InfoRow(L("观看"), _entry.PlayCount > 0 ? LocalizationService.L("{0} 次", _entry.PlayCount) : L("未播放")));
        InfoRows.Children.Add(InfoRow(L("上次"), FormatLastPlayed(_entry.LastPlayed)));
        InfoRows.Children.Add(InfoRow(L("进度"), _entry.ProgressRatio > 0
            ? $"{_entry.ProgressRatio * 100:0}%"
            : L("未开始")));
    }

    private async Task LoadPosterAsync()
    {
        var cachePath = await LibraryService.GetPosterPathAsync(_entry);
        if (cachePath is null)
        {
            return;
        }
        try
        {
            PosterImage.Source = new BitmapImage
            {
                DecodePixelWidth = 424,
                UriSource = new Uri(cachePath)
            };
            PosterImage.Visibility = Visibility.Visible;
        }
        catch
        {
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
        }
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (MainWindow.Instance is { } window)
        {
            _ = window.PlayFromLibraryAsync(_entry.Path);
        }
    }

    private async void Rename_Click(object sender, RoutedEventArgs e)
    {
        var name = await PromptNameAsync(L("重命名视频"), _entry.Name, L("视频名称"));
        if (name is null || name.Trim() == _entry.Name)
        {
            return;
        }
        if (!await LibraryService.Instance.RenamePathAsync(_entry.Path, name))
        {
            return;
        }
        LibraryService.Instance.ResetPosterSearch(_entry.Path);
        _entry = LibraryService.Instance.EntryOf(_entry.Path);
        TitleText.Text = _entry.Name;
        NameText.Text = _entry.Name;
    }

    private async Task<string?> PromptNameAsync(string title, string value, string placeholder)
    {
        var nameBox = new TextBox { Text = value, PlaceholderText = placeholder };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ThemeService.Current,
            Title = title,
            Content = nameBox,
            PrimaryButtonText = L("确定"),
            CloseButtonText = L("取消"),
            DefaultButton = ContentDialogButton.Primary
        };
        nameBox.Loaded += (_, _) =>
        {
            nameBox.Focus(FocusState.Programmatic);
            nameBox.SelectAll();
        };
        var result = await dialog.ShowAsync();
        Focus(FocusState.Pointer);
        return result == ContentDialogResult.Primary ? nameBox.Text : null;
    }

    private static string? SubtitlePathOf(LibraryEntry entry)
    {
        if (SettingsService.Current.ExternalSubtitles.TryGetValue(entry.Path, out var saved))
        {
            if (saved.Length == 0)
            {
                return null;
            }
            if (File.Exists(saved))
            {
                return saved;
            }
        }
        return SubtitleService.FindMatchedPath(entry.Path);
    }

    private static Grid InfoRow(string label, string value)
    {
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var key = new TextBlock { Text = label, FontSize = 12, Opacity = 0.55 };
        var val = new TextBlock { Text = value, FontSize = 12, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        ToolTipService.SetToolTip(val, value);

        Grid.SetColumn(key, 0);
        Grid.SetColumn(val, 1);
        row.Children.Add(key);
        row.Children.Add(val);
        return row;
    }

    private static string FormatSize(long bytes)
    {
        if (bytes <= 0)
        {
            return LocalizationService.L("未知");
        }
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.#} {units[unit]}";
    }

    private static string FormatDuration(TimeSpan time) =>
        time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes}:{time.Seconds:00}";

    private static string FormatLastPlayed(DateTime time)
    {
        if (time == DateTime.MinValue)
        {
            return LocalizationService.L("从未播放");
        }
        var today = DateTime.Today;
        if (time.Date == today)
        {
            return LocalizationService.L("今天 {0}", time.ToString("HH:mm"));
        }
        if (time.Date == today.AddDays(-1))
        {
            return LocalizationService.L("昨天 {0}", time.ToString("HH:mm"));
        }
        return time.Year == today.Year
            ? time.ToString(LocalizationService.L("M月d日 HH:mm"))
            : time.ToString(LocalizationService.L("yyyy年M月d日 HH:mm"));
    }
}
