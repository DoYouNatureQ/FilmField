using FilmField.Services;
using FFmpegInteropX;
using LibVLCSharp.Shared.Structures;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.DirectX;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Hosting;
using System.Numerics;
using System.Threading;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.Storage.Pickers;
using WinRT.Interop;
using System.Runtime.InteropServices;

namespace FilmField.Views;

public sealed partial class PlayerPage : Page
{
    private const double SeekDragThreshold = 4;
    private const int BarSampleWidth = 640;
    private const int BarSampleHeight = 360;
    private const int PointerExitGraceMs = 200;

    private static string _title = "";

    private List<SubtitleCue> _cues = [];
    private SubtitleCue? _renderedCue;
    private double? _pendingResumeSeconds;
    private double _lastSavedResume;
    private bool _isSeeking;
    private bool _seekDragUnlocked;
    private double _seekPressX;
    private double _seekAnchorValue;
    private bool _resumeAfterSeek;
    private bool _suppressRestore;
    private string[]? _previewFrames;
    private BitmapImage?[]? _previewBitmaps;
    private int _previewFrameIndex = -1;
    private double _previewRatio;
    private double _previewPageX;
    private bool _pointerOnSlider;
    private bool _tapTogglePending;
    private bool _playingBeforeTap;
    private long _tapToggleTick;
    private long _doubleTapTick;
    private CancellationTokenSource? _previewCts;
    private FrameGrabber? _previewGrabber;
    private string? _previewGrabberPath;
    private CancellationTokenSource? _exactCts;
    private readonly SemaphoreSlim _exactGate = new(1, 1);
    private readonly Dictionary<int, BitmapImage> _exactCache = [];
    private int _embeddedTrackIndex = -1;
    private bool _overlayShown = true;
    private int _loadGen;
    private int _switchCoverGen;
    private Storyboard? _switchCoverStoryboard;

    private readonly DispatcherQueueTimer _positionTimer;
    private readonly DispatcherQueueTimer _hideTimer;
    private readonly DispatcherQueueTimer _previewShowTimer;
    private readonly DispatcherQueueTimer _previewExactTimer;
    private readonly DispatcherQueueTimer _osdTimer;
    private readonly DispatcherQueueTimer _volumeOsdTimer;
    private readonly DispatcherQueueTimer _toastTimer;
    private readonly DispatcherQueueTimer _switchCoverDelayTimer;
    private readonly DispatcherQueueTimer _switchCoverFallbackTimer;

    private PlaybackService Playback => PlaybackService.Instance;
    private PlaylistService Playlist => PlaylistService.Instance;

    internal string L(string key) => LocalizationService.L(key);

    private SpriteVisual? _barBlurVisual;
    private CompositionRoundedRectangleGeometry? _barBlurClip;
    private CompositionEffectBrush? _barBackdropBrush;
    private CompositionEffectBrush? _barSampleEffectBrush;
    private CompositionSurfaceBrush? _barSampleSurfaceBrush;
    private CompositionDrawingSurface? _barSampleSurface;
    private SpriteVisual? _barFrozenVisual;
    private CompositionRoundedRectangleGeometry? _barFrozenClip;
    private CompositionEffectBrush? _barFrozenEffectBrush;
    private CompositionSurfaceBrush? _barFrozenSurfaceBrush;
    private CompositionDrawingSurface? _barFrozenSurface;
    private CompositionGraphicsDevice? _barGraphicsDevice;
    private CanvasDevice? _barCanvasDevice;

    private SpriteVisual? _videoVisual;
    private CompositionSurfaceBrush? _videoBrush;
    private CompositionDrawingSurface? _videoSurface;
    private CompositionGraphicsDevice? _videoGraphicsDevice;
    private CanvasDevice? _videoCanvasDevice;
    private Windows.Foundation.Rect _contentBox;
    private bool _contentBoxPending = true;
    private readonly List<Windows.Foundation.Rect> _contentBoxSamples = [];
    private double _frameScale;
    private Windows.Foundation.Point _frameOrigin;
    private double _contentBottomScreen;
    private double _contentCenterScreen;
    private double _pgsRenderScale;
    private CompositionGeometricClip? _videoClip;
    private CompositionRoundedRectangleGeometry? _videoClipGeometry;
    private readonly object _videoFrameGate = new();
    private byte[]? _videoReadyFrame;
    private int _videoFrameWidth;
    private int _videoFrameHeight;
    private int _videoDrawPosted;
    private int _barFrameTick;
    private bool _barSampleDirty = true;

    private long _lastPointerMoveTick;

    public PlayerPage()
    {
        InitializeComponent();

        SetupVideoSurface();
        ApplyZoomMode();
        SyncVideoVisibility();
        SetupBarBlur();

        Playback.StateChanged += OnPlaybackStateChanged;
        Playback.MediaOpened += OnMediaOpened;
        Playback.MediaEnded += OnMediaEnded;
        Playback.MediaFailed += OnMediaFailed;
        Playback.VideoFrameArrived += OnVideoFrameArrived;
        Playback.VideoSizeChanged += OnVideoSizeChanged;

        Playlist.QueueChanged += OnPlaylistQueueChanged;
        Playlist.CurrentIndexChanged += OnPlaylistCurrentIndexChanged;

        _positionTimer = DispatcherQueue.CreateTimer();
        _positionTimer.Interval = TimeSpan.FromMilliseconds(200);
        _positionTimer.Tick += (_, _) =>
        {
            UpdatePositionUI();
            UpdateSubtitle();
            SaveResumeProgress();
        };

        ProgressSlider.AddHandler(PointerPressedEvent, new PointerEventHandler(ProgressSlider_PointerPressed), true);
        ProgressSlider.AddHandler(PointerReleasedEvent, new PointerEventHandler(ProgressSlider_PointerReleased), true);
        ProgressSlider.AddHandler(PointerCaptureLostEvent, new PointerEventHandler(ProgressSlider_PointerCaptureLost), true);
        ProgressSlider.AddHandler(PointerMovedEvent, new PointerEventHandler(ProgressSlider_PointerMoved), true);

        Root.AddHandler(PointerPressedEvent, new PointerEventHandler(Root_PointerPressed), true);
        Root.AddHandler(PointerMovedEvent, new PointerEventHandler(Root_PointerMoved), true);
        Root.AddHandler(PointerExitedEvent, new PointerEventHandler(Root_PointerExited), true);

        _hideTimer = DispatcherQueue.CreateTimer();
        _hideTimer.Interval = TimeSpan.FromSeconds(2.5);
        _hideTimer.IsRepeating = false;
        _hideTimer.Tick += (_, _) => HideOverlay();

        _previewShowTimer = DispatcherQueue.CreateTimer();
        _previewShowTimer.Interval = TimeSpan.FromMilliseconds(300);
        _previewShowTimer.IsRepeating = false;
        _previewShowTimer.Tick += (_, _) =>
        {
            if (_pointerOnSlider)
            {
                ShowPreview();
            }
        };

        _previewExactTimer = DispatcherQueue.CreateTimer();
        _previewExactTimer.Interval = TimeSpan.FromMilliseconds(200);
        _previewExactTimer.IsRepeating = false;
        _previewExactTimer.Tick += (_, _) =>
        {
            if (_pointerOnSlider || _isSeeking)
            {
                _ = LoadExactPreviewAsync();
            }
        };

        _osdTimer = DispatcherQueue.CreateTimer();
        _osdTimer.Interval = TimeSpan.FromMilliseconds(1200);
        _osdTimer.IsRepeating = false;
        _osdTimer.Tick += (_, _) => RateOsd.Visibility = Visibility.Collapsed;

        _volumeOsdTimer = DispatcherQueue.CreateTimer();
        _volumeOsdTimer.Interval = TimeSpan.FromMilliseconds(1200);
        _volumeOsdTimer.IsRepeating = false;
        _volumeOsdTimer.Tick += (_, _) => VolumeOsd.Visibility = Visibility.Collapsed;

        _toastTimer = DispatcherQueue.CreateTimer();
        _toastTimer.Interval = TimeSpan.FromSeconds(3.5);
        _toastTimer.IsRepeating = false;
        _toastTimer.Tick += (_, _) => TitleHost.Visibility = Visibility.Collapsed;

        _switchCoverDelayTimer = DispatcherQueue.CreateTimer();
        _switchCoverDelayTimer.Interval = TimeSpan.FromMilliseconds(70);
        _switchCoverDelayTimer.IsRepeating = false;
        _switchCoverDelayTimer.Tick += (_, _) => FadeOutSwitchCover();

        _switchCoverFallbackTimer = DispatcherQueue.CreateTimer();
        _switchCoverFallbackTimer.Interval = TimeSpan.FromSeconds(3);
        _switchCoverFallbackTimer.IsRepeating = false;
        _switchCoverFallbackTimer.Tick += (_, _) => FadeOutSwitchCover();

        Root.AddHandler(TappedEvent, new TappedEventHandler(Root_Tapped), true);
        Root.SizeChanged += (_, _) => UpdateSubtitleLayout();
        VideoHost.SizeChanged += (_, _) => UpdateVideoLayout();

        Unloaded += OnPageUnloaded;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        SyncVolumeUI();
        SyncRateUI();
        SyncModeButtons();
        RefreshTransportButtons();
        SyncPlayState();
        BackButton.Visibility = Frame.CanGoBack ? Visibility.Visible : Visibility.Collapsed;
        if (MainWindow.Instance is { } main)
        {
            main.WindowModeChanged -= SyncWindowMode;
            main.WindowModeChanged += SyncWindowMode;
        }
        SyncWindowMode();
        SyncMaterial(MainWindow.Instance is not { } window ||
            window.IsImmersive ||
            window.ActiveBackdropMode == AppSettings.BackdropOff);
        ShowTitle(_title);
        _positionTimer.Start();
        ShowOverlay();
        _ = RestorePlaybackAsync();
    }

    private static void PDiag(string message)
    {
        DiagLog.Write($"PAGE {message}");
    }

    private async Task RestorePlaybackAsync()
    {
        PDiag($"RestorePlayback enter suppress={_suppressRestore} listCount={Playlist.Count}");
        if (_suppressRestore ||
            (MainWindow.Instance is { } main &&
             (main.HasLaunchVideo || main.HasPendingLaunch || main.SuppressPlayerRestore)))
        {
            PDiag("RestorePlayback early return");
            return;
        }
        try
        {
            var restored = await Playlist.RestoreAsync();
            PDiag($"RestoreAsync result={restored} count={Playlist.Count}");
            if (restored)
            {
                _suppressRestore = true;
                await PlayCurrentAsync(false);
                return;
            }
        }
        catch (Exception ex)
        {
            PDiag($"RestoreAsync EX {ex.Message}");
        }
        await TryRestoreLastFileAsync();
    }

    private void OnPageUnloaded(object sender, RoutedEventArgs e)
    {
        SaveResumeProgress();
        Playback.StateChanged -= OnPlaybackStateChanged;
        Playback.MediaOpened -= OnMediaOpened;
        Playback.MediaEnded -= OnMediaEnded;
        Playback.MediaFailed -= OnMediaFailed;
        Playback.VideoFrameArrived -= OnVideoFrameArrived;
        Playback.VideoSizeChanged -= OnVideoSizeChanged;
        Playlist.QueueChanged -= OnPlaylistQueueChanged;
        Playlist.CurrentIndexChanged -= OnPlaylistCurrentIndexChanged;
        if (MainWindow.Instance is { } main)
        {
            main.WindowModeChanged -= SyncWindowMode;
        }
        _positionTimer.Stop();
        _hideTimer.Stop();
        _previewShowTimer.Stop();
        _previewExactTimer.Stop();
        _osdTimer.Stop();
        _volumeOsdTimer.Stop();
        _toastTimer.Stop();
        _switchCoverFallbackTimer.Stop();
        _switchCoverDelayTimer.Stop();
        StopSwitchCoverAnimation();
        _loadGen++;
        _previewCts?.Cancel();
        DisposeVideoSurface();
        DisposeBarSampler();
    }

    public async Task LoadFilesAsync(IReadOnlyList<StorageFile> files, bool autoplay = true, int startIndex = 0)
    {
        if (files.Count == 0)
        {
            return;
        }
        _suppressRestore = true;
        Playlist.SetQueue(files, startIndex);
        await PlayCurrentAsync(autoplay);
    }

    private async Task PlayCurrentAsync(bool autoplay = true)
    {
        var gen = ++_loadGen;
        var file = Playlist.Current;
        PDiag($"PlayCurrent gen={gen} autoplay={autoplay} file={file?.Path}");
        if (file is null)
        {
            return;
        }
        var sameMedia = Playback.HasMedia &&
            string.Equals(Playback.CurrentPath, file.Path, StringComparison.OrdinalIgnoreCase) &&
            Playback.State is not MediaPlaybackState.None;
        if (!sameMedia && Playback.HasMedia)
        {
            ShowSwitchCover(gen);
        }
        _lastSavedResume = 0;
        ShowVideoTitle(file.Path);
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = new CancellationTokenSource();
        _exactCts?.Cancel();
        _exactCts?.Dispose();
        _exactCts = new CancellationTokenSource();
        _previewFrames = PreviewService.GetFramePaths(file.Path);
        _previewBitmaps = null;
        _previewFrameIndex = -1;
        _exactCache.Clear();
        try
        {
            if (gen != _loadGen)
            {
                return;
            }
            if (sameMedia)
            {
                SyncVideoVisibility();
                try
                {
                    _embeddedTrackIndex = Playback.SelectedSubtitleTrack;
                }
                catch
                {
                    _embeddedTrackIndex = -1;
                }
                ResizeVideoSurfaceToStream();
            }
            else
            {
                await Playback.Open(file.Path);
                PDiag($"PlayCurrent gen={gen} after Open loadGen={_loadGen}");
                if (gen != _loadGen)
                {
                    PDiag($"PlayCurrent gen={gen} STALE skip");
                    return;
                }
                SyncVideoVisibility();
                PrepareResumePosition(file);
                if (autoplay)
                {
                    Playback.Play();
                }
                var resume = _pendingResumeSeconds;
                if (!autoplay)
                {
                    _ = ApplyResumeWhenReadyAsync(gen, resume);
                }
            }
            SyncPlayState();
            _barSampleDirty = true;
            EnsureBarSampleBrush();
            if (_barBlurVisual is not null && _barSampleEffectBrush is not null)
            {
                _barBlurVisual.Brush = _barSampleEffectBrush;
            }
            _cues = LoadCuesFor(file.Path);
            _renderedCue = null;
            SubtitleText.Text = "";
            BuildSubtitleMenu();
            SettingsService.Current.LastFile = file.Path;
            SettingsService.Save();
            RefreshTransportButtons();
            ShowOverlay();
            if (sameMedia && _previewFrames is { Length: > 0 } frames && frames.Any(f => !File.Exists(f)))
            {
                _ = PreviewService.EnsureFramesAsync(
                    file.Path, Playback.Duration.TotalSeconds, _previewCts?.Token ?? CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            HideSwitchCoverInstant();
            ShowTitle(LocalizationService.L("无法打开：{0}", ex.Message));
            ShowOverlay();
        }
    }

    private async Task TryRestoreLastFileAsync()
    {
        if (_suppressRestore || Playlist.Count > 0)
        {
            return;
        }
        var last = SettingsService.Current.LastFile;
        if (string.IsNullOrEmpty(last) || !File.Exists(last) ||
            !LibraryService.Instance.IsKnown(last))
        {
            return;
        }
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(last);
            if (_suppressRestore || Playlist.Count > 0)
            {
                return;
            }
            await LoadFilesAsync([file], autoplay: false);
        }
        catch
        {
        }
    }

    private void OnPlaylistCurrentIndexChanged(int index)
    {
        DispatcherQueue.TryEnqueue(() => _ = PlayCurrentAsync());
    }

    private void OnPlaylistQueueChanged()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            SyncVideoVisibility();
            RefreshTransportButtons();
        });
    }

    private void OnPlaybackStateChanged(MediaPlaybackState state)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (state is MediaPlaybackState.Playing or MediaPlaybackState.Paused or MediaPlaybackState.None)
            {
                SetPlayIcon(state == MediaPlaybackState.Playing);
            }
            UpdatePositionUI();
            ShowOverlay();
        });
    }

    private void OnMediaOpened()
    {
        PDiag("OnMediaOpened");
        DispatcherQueue.TryEnqueue(() =>
        {
            _contentBox = Windows.Foundation.Rect.Empty;
            _contentBoxPending = true;
            _contentBoxSamples.Clear();
            if (_switchCoverGen == _loadGen)
            {
                _switchCoverDelayTimer.Stop();
                _switchCoverDelayTimer.Start();
            }
            ApplyPendingResume();
            var file = Playlist.Current;
            if (file is not null)
            {
                LibraryService.Instance.RecordPlayed(file.Path, Playback.Duration.TotalSeconds);
                _ = PreviewService.EnsureFramesAsync(
                    file.Path, Playback.Duration.TotalSeconds, _previewCts?.Token ?? CancellationToken.None);
            }
        });
    }

    private void OnMediaEnded()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            var file = Playlist.Current;
            if (file is not null && SettingsService.Current.ResumePositions.Remove(file.Path))
            {
                SettingsService.Save();
            }
            if (Playlist.Repeat == PlaylistRepeatMode.One)
            {
                Playback.Play();
            }
            else if (!Playlist.MoveNext())
            {
                Playback.Pause();
                ShowOverlay();
            }
        });
    }

    private void OnMediaFailed(string message)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_switchCoverGen == _loadGen)
            {
                HideSwitchCoverInstant();
            }
            ShowTitle(LocalizationService.L("解码失败：{0}", message));
            ShowOverlay();
        });
    }

    private void SyncVideoVisibility()
    {
        var hasMedia = Playlist.Count > 0;
        EmptyHint.Visibility = hasMedia ? Visibility.Collapsed : Visibility.Visible;
    }

    private void PrepareResumePosition(StorageFile file)
    {
        if (!SettingsService.Current.ResumeEnabled ||
            !SettingsService.Current.ResumePositions.TryGetValue(file.Path, out var seconds))
        {
            _pendingResumeSeconds = null;
            return;
        }
        _pendingResumeSeconds = seconds;
    }

    private async Task ApplyResumeWhenReadyAsync(int gen, double? seconds)
    {
        for (var i = 0; i < 100; i++)
        {
            await Task.Delay(100);
            if (gen != _loadGen)
            {
                return;
            }
            if (_pendingResumeSeconds is null)
            {
                PDiag($"ApplyResumeWhenReady gen={gen} skipped, consumed by OnMediaOpened");
                return;
            }
            _pendingResumeSeconds = null;
            var duration = Playback.Duration;
            if (duration.TotalSeconds <= 5 ||
                Playback.State is not (MediaPlaybackState.Paused or MediaPlaybackState.Playing))
            {
                continue;
            }
            if (seconds is { } value && value > 5 && value < duration.TotalSeconds * 0.95)
            {
                PDiag($"ApplyResumeWhenReady SEEK to {value:F1}s gen={gen} state={Playback.State}");
                Playback.Seek(TimeSpan.FromSeconds(value));
                PDiag($"ApplyResumeWhenReady after seek pos={Playback.Position.TotalSeconds:F1}s state={Playback.State}");
                UpdatePositionUI();
            }
            else
            {
                PDiag($"ApplyResumeWhenReady NO SEEK seconds={seconds} duration={duration.TotalSeconds:F1} state={Playback.State}");
            }
            return;
        }
    }

    private void ApplyPendingResume()
    {
        var file = Playlist.Current;
        if (file is null || _pendingResumeSeconds is not { } seconds)
        {
            return;
        }
        var duration = Playback.Duration;
        PDiag($"ApplyPendingResume seconds={seconds} duration={duration.TotalSeconds:F1} state={Playback.State}");
        if (duration.TotalSeconds > 0 && seconds > 5 && seconds < duration.TotalSeconds * 0.95)
        {
            _pendingResumeSeconds = null;
            Playback.Seek(TimeSpan.FromSeconds(seconds));
            PDiag($"ApplyPendingResume after seek pos={Playback.Position.TotalSeconds:F1}s state={Playback.State}");
            UpdatePositionUI();
        }
    }

    private void SaveResumeProgress()
    {
        if (!SettingsService.Current.ResumeEnabled ||
            Playback.State != MediaPlaybackState.Playing)
        {
            return;
        }
        var file = Playlist.Current;
        if (file is null)
        {
            return;
        }
        var duration = Playback.Duration;
        var position = Playback.Position;
        if (duration.TotalSeconds <= 0 || position.TotalSeconds < 5)
        {
            return;
        }
        if (position / duration >= 0.95)
        {
            if (SettingsService.Current.ResumePositions.Remove(file.Path))
            {
                SettingsService.Save();
            }
            return;
        }
        if (Math.Abs(position.TotalSeconds - _lastSavedResume) < 5)
        {
            return;
        }
        _lastSavedResume = position.TotalSeconds;
        SettingsService.Current.ResumePositions[file.Path] = position.TotalSeconds;
        SettingsService.Save();
    }

    private void PlayButton_Click(object sender, RoutedEventArgs e)
    {
        Playback.Toggle();
        SyncPlayState();
    }

    private void PrevButton_Click(object sender, RoutedEventArgs e)
    {
        Playlist.MovePrevious();
    }

    private void NextButton_Click(object sender, RoutedEventArgs e)
    {
        Playlist.MoveNext();
    }

    private void MuteButton_Click(object sender, RoutedEventArgs e)
    {
        Playback.IsMuted = !Playback.IsMuted;
        SettingsService.Current.Muted = Playback.IsMuted;
        SettingsService.Save();
        SyncVolumeUI();
    }

    private void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        _ = PickAndPlayAsync();
    }

    private async Task PickAndPlayAsync()
    {
        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.VideosLibrary,
            ViewMode = PickerViewMode.List
        };
        foreach (var ext in MediaTypes.VideoExtensions)
        {
            picker.FileTypeFilter.Add(ext);
        }

        if (MainWindow.Instance is not null)
        {
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(MainWindow.Instance));
        }

        var files = await picker.PickMultipleFilesAsync();
        if (files.Count > 0)
        {
            await LoadFilesAsync(files.ToList());
        }
    }

    private void FullscreenButton_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance?.ToggleWindowFullscreen();
    }

    private void BarFullscreenButton_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance?.ToggleFullscreen();
    }

    public void SyncMaterial(bool materialOn)
    {
        var main = MainWindow.Instance;
        if (main is null)
        {
            return;
        }
        Root.Background = materialOn
            ? main.ThemedBrush("AppBackdropTintBrush")
            : new SolidColorBrush(Colors.Black);
        PageBackdrop.Background = materialOn
            ? new SolidColorBrush(Colors.Transparent)
            : main.ThemedBrush("AppBackgroundBrush");
        ControlBarBorder.Background = CreateBarBrush(main);
    }

    private static Brush CreateBarBrush(MainWindow main)
    {
        var color = main.ThemedBrush("LibraryCardFillBrush") is SolidColorBrush solid
            ? solid.Color
            : Colors.Black;
        return new SolidColorBrush(new Windows.UI.Color { A = 0xA8, R = color.R, G = color.G, B = color.B });
    }

    private void SetupBarBlur()
    {
        try
        {
            var compositor = ElementCompositionPreview.GetElementVisual(ControlBarBorder).Compositor;
            var backdropBlur = new GaussianBlurEffect
            {
                Name = "Blur",
                BlurAmount = 24,
                BorderMode = EffectBorderMode.Hard,
                Source = new CompositionEffectSourceParameter("backdrop")
            };
            _barBackdropBrush = compositor.CreateEffectFactory(backdropBlur).CreateBrush();
            _barBackdropBrush.SetSourceParameter("backdrop", compositor.CreateBackdropBrush());

            var sampleBlur = new GaussianBlurEffect
            {
                Name = "Blur",
                BlurAmount = 24,
                BorderMode = EffectBorderMode.Hard,
                Source = new CompositionEffectSourceParameter("sampled")
            };
            var sampleFactory = compositor.CreateEffectFactory(sampleBlur);
            _barSampleEffectBrush = sampleFactory.CreateBrush();
            _barFrozenEffectBrush = sampleFactory.CreateBrush();

            _barBlurClip = compositor.CreateRoundedRectangleGeometry();
            _barBlurClip.CornerRadius = new Vector2(10, 10);
            _barFrozenClip = compositor.CreateRoundedRectangleGeometry();
            _barFrozenClip.CornerRadius = new Vector2(10, 10);
            _barBlurVisual = compositor.CreateSpriteVisual();
            _barBlurVisual.Brush = _barBackdropBrush;
            _barBlurVisual.Clip = compositor.CreateGeometricClip(_barBlurClip);
            _barFrozenVisual = compositor.CreateSpriteVisual();
            _barFrozenVisual.Brush = _barBackdropBrush;
            _barFrozenVisual.Clip = compositor.CreateGeometricClip(_barFrozenClip);
            _barFrozenVisual.Opacity = 0;
            var container = compositor.CreateContainerVisual();
            container.Children.InsertAtTop(_barBlurVisual);
            container.Children.InsertAtTop(_barFrozenVisual);
            ElementCompositionPreview.SetElementChildVisual(BarGlassHost, container);
            ControlBarBorder.SizeChanged += (_, _) => UpdateBarGlassLayout();
            Root.SizeChanged += (_, _) => UpdateBarGlassLayout();
            UpdateBarGlassLayout();
        }
        catch
        {
        }
    }

    private void UpdateBarGlassLayout()
    {
        if (_barBlurVisual is null || _barBlurClip is null)
        {
            return;
        }
        var origin = ControlBarBorder.TransformToVisual(BarGlassHost).TransformPoint(new Windows.Foundation.Point(0, 0));
        var size = new Vector2((float)ControlBarBorder.ActualWidth, (float)ControlBarBorder.ActualHeight);
        _barBlurVisual.Offset = new Vector3((float)origin.X, (float)origin.Y, 0);
        _barBlurVisual.Size = size;
        _barBlurClip.Size = size;
        if (_barFrozenVisual is not null && _barFrozenClip is not null)
        {
            _barFrozenVisual.Offset = new Vector3((float)origin.X, (float)origin.Y, 0);
            _barFrozenVisual.Size = size;
            _barFrozenClip.Size = size;
        }
    }

    private CompositionSurfaceBrush? EnsureBarSampleBrush()
    {
        if (_barSampleSurfaceBrush is not null)
        {
            return _barSampleSurfaceBrush;
        }
        try
        {
            var compositor = _barBlurVisual?.Compositor;
            if (compositor is null || _barSampleEffectBrush is null || _barFrozenEffectBrush is null || _barFrozenVisual is null)
            {
                return null;
            }
            _barCanvasDevice ??= CanvasDevice.GetSharedDevice();
            _barGraphicsDevice ??= CanvasComposition.CreateCompositionGraphicsDevice(compositor, _barCanvasDevice);
            _barSampleSurface ??= _barGraphicsDevice.CreateDrawingSurface(
                new Windows.Foundation.Size(BarSampleWidth, BarSampleHeight),
                DirectXPixelFormat.B8G8R8A8UIntNormalized,
                DirectXAlphaMode.Premultiplied);
            _barSampleSurfaceBrush = compositor.CreateSurfaceBrush(_barSampleSurface);
            _barSampleSurfaceBrush.Stretch = CompositionStretch.Fill;
            _barSampleEffectBrush.SetSourceParameter("sampled", _barSampleSurfaceBrush);
            _barFrozenSurface ??= _barGraphicsDevice.CreateDrawingSurface(
                new Windows.Foundation.Size(BarSampleWidth, BarSampleHeight),
                DirectXPixelFormat.B8G8R8A8UIntNormalized,
                DirectXAlphaMode.Premultiplied);
            _barFrozenSurfaceBrush = compositor.CreateSurfaceBrush(_barFrozenSurface);
            _barFrozenSurfaceBrush.Stretch = CompositionStretch.Fill;
            _barFrozenEffectBrush.SetSourceParameter("sampled", _barFrozenSurfaceBrush);
            _barFrozenVisual.Brush = _barFrozenEffectBrush;
            return _barSampleSurfaceBrush;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsFrameUsable(byte[]? frame, int width, int height)
    {
        if (frame is null || width <= 0 || height <= 0 || (long)width * height * 4 > frame.Length)
        {
            return false;
        }
        int rowStep = Math.Max(1, height / 16);
        int colStep = Math.Max(4, width / 16 / 4 * 4);
        for (int y = 0; y < height; y += rowStep)
        {
            int row = y * width * 4;
            for (int x = 0; x < width; x += colStep)
            {
                int i = row + x * 4;
                if (frame[i] != 0 || frame[i + 1] != 0 || frame[i + 2] != 0 || frame[i + 3] != 0)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private void RefreshBarSampleFromReadyFrame()
    {
        if (_barSampleSurface is null || _videoCanvasDevice is null)
        {
            return;
        }
        byte[]? frame;
        int width;
        int height;
        lock (_videoFrameGate)
        {
            frame = _videoReadyFrame;
            width = _videoFrameWidth;
            height = _videoFrameHeight;
        }
        if (!IsFrameUsable(frame, width, height))
        {
            ClearBarSampleSurface();
            return;
        }
        try
        {
            using var bitmap = CanvasBitmap.CreateFromBytes(
                _videoCanvasDevice, frame!, width, height,
                Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, width * 4);
            using var barSession = CanvasComposition.CreateDrawingSession(_barSampleSurface);
            barSession.Clear(Colors.Transparent);
            barSession.DrawImage(bitmap, new Windows.Foundation.Rect(0, 0, BarSampleWidth, BarSampleHeight));
            _barSampleDirty = false;
        }
        catch
        {
            ClearBarSampleSurface();
        }
    }

    private void ClearBarSampleSurface()
    {
        if (_barSampleSurface is null)
        {
            return;
        }
        try
        {
            using var session = CanvasComposition.CreateDrawingSession(_barSampleSurface);
            session.Clear(Colors.Transparent);
        }
        catch
        {
        }
        _barSampleDirty = true;
    }

    private void DisposeBarSampler()
    {
        _barSampleSurfaceBrush?.Dispose();
        _barSampleSurfaceBrush = null;
        _barSampleSurface?.Dispose();
        _barSampleSurface = null;
        _barFrozenSurfaceBrush?.Dispose();
        _barFrozenSurfaceBrush = null;
        _barFrozenSurface?.Dispose();
        _barFrozenSurface = null;
        _barFrozenEffectBrush?.Dispose();
        _barFrozenEffectBrush = null;
        _barFrozenVisual = null;
        _barFrozenClip = null;
        _barSampleEffectBrush?.Dispose();
        _barSampleEffectBrush = null;
        _barBackdropBrush?.Dispose();
        _barBackdropBrush = null;
        _barGraphicsDevice?.Dispose();
        _barGraphicsDevice = null;
        _barCanvasDevice = null;
        _barSampleDirty = true;
    }

    private void OnVideoFrameArrived(byte[] data, int width, int height)
    {
        if (width <= 0 || height <= 0 || data is null)
        {
            return;
        }
        lock (_videoFrameGate)
        {
            _videoReadyFrame = data;
            _videoFrameWidth = width;
            _videoFrameHeight = height;
        }
        if (Interlocked.Exchange(ref _videoDrawPosted, 1) == 0)
        {
            DispatcherQueue.TryEnqueue(DrawVideoFrame);
        }
    }

    private void OnVideoSizeChanged(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }
        DispatcherQueue.TryEnqueue(() =>
        {
            lock (_videoFrameGate)
            {
                if (_videoFrameWidth != width || _videoFrameHeight != height)
                {
                    _videoReadyFrame = null;
                }
            }
            _barSampleDirty = true;
            ClearBarSampleSurface();
            if (_videoSurface is null)
            {
                return;
            }
            _contentBox = Windows.Foundation.Rect.Empty;
            _contentBoxPending = true;
            _contentBoxSamples.Clear();
            try
            {
                _videoSurface.Resize(new Windows.Graphics.SizeInt32(width, height));
                PDiag($"OnVideoSizeChanged resize {width}x{height} host={VideoHost.ActualWidth:.0}x{VideoHost.ActualHeight:.0}");
                UpdateVideoLayout();
            }
            catch (Exception ex)
            {
                PDiag($"OnVideoSizeChanged EX {ex.Message}");
            }
        });
    }

    private void ResizeVideoSurfaceToStream()
    {
        if (_videoSurface is null || Playback.VideoWidth <= 0 || Playback.VideoHeight <= 0)
        {
            return;
        }
        try
        {
            _videoSurface.Resize(new Windows.Graphics.SizeInt32(Playback.VideoWidth, Playback.VideoHeight));
            UpdateVideoLayout();
        }
        catch
        {
        }
    }

    private void DrawVideoFrame()
    {
        Interlocked.Exchange(ref _videoDrawPosted, 0);
        if (_videoCanvasDevice is null || _videoSurface is null)
        {
            PDiag("DrawVideoFrame SKIP null device/surface");
            return;
        }
        bool layoutDirty = false;
        lock (_videoFrameGate)
        {
            var frame = _videoReadyFrame;
            var width = _videoFrameWidth;
            var height = _videoFrameHeight;
            if (frame is null || width <= 0 || height <= 0)
            {
                return;
            }
            if (_contentBoxPending)
            {
                var sample = DetectContentBox(frame, width, height);
                if (!sample.IsEmpty)
                {
                    _contentBoxSamples.Add(sample);
                    bool stable = _contentBoxSamples.Count >= 3 && IsContentStable(_contentBoxSamples);
                    if (stable || _contentBoxSamples.Count >= 10)
                    {
                        _contentBox = MergeContentSamples(_contentBoxSamples);
                        _contentBoxPending = false;
                        layoutDirty = true;
                    }
                }
            }
            try
            {
                using var bitmap = CanvasBitmap.CreateFromBytes(
                    _videoCanvasDevice, frame, width, height,
                    Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, width * 4);
                using (var session = CanvasComposition.CreateDrawingSession(_videoSurface))
                {
                    session.Clear(Colors.Transparent);
                    session.DrawImage(bitmap, new Windows.Foundation.Rect(0, 0, width, height));
                }
                if (_switchCoverGen == _loadGen && SwitchCover.Visibility == Visibility.Visible)
                {
                    HideSwitchCoverInstant();
                }
                _barFrameTick++;
                if (_overlayShown && _barSampleSurface is not null &&
                    (_barSampleDirty || _barFrameTick % 12 == 0) &&
                    IsFrameUsable(frame, width, height))
                {
                    try
                    {
                        using var barSession = CanvasComposition.CreateDrawingSession(_barSampleSurface);
                        barSession.Clear(Colors.Transparent);
                        barSession.DrawImage(bitmap, new Windows.Foundation.Rect(0, 0, BarSampleWidth, BarSampleHeight));
                        _barSampleDirty = false;
                    }
                    catch
                    {
                        _barSampleDirty = true;
                    }
                }
            }
            catch (Exception ex)
            {
                PDiag($"DrawVideoFrame DRAW EX {ex.GetType().Name}: {ex.Message}");
            }
        }
        if (layoutDirty)
        {
            UpdateVideoLayout();
        }
    }

    private static Windows.Foundation.Rect DetectContentBox(byte[] frame, int width, int height)
    {
        int x0 = width, y0 = height, x1 = -1, y1 = -1;
        for (int y = 0; y < height; y += 4)
        {
            int row = y * width * 4;
            for (int x = 0; x < width; x += 4)
            {
                int i = row + x * 4;
                if (frame[i] > 16 || frame[i + 1] > 16 || frame[i + 2] > 16)
                {
                    if (x < x0) x0 = x;
                    if (x > x1) x1 = x;
                    if (y < y0) y0 = y;
                    if (y > y1) y1 = y;
                }
            }
        }
        if (x1 < 0)
        {
            return Windows.Foundation.Rect.Empty;
        }
        var boxWidth = x1 - x0 + 4;
        var boxHeight = y1 - y0 + 4;
        if (boxWidth < width * 0.85 && boxHeight < height * 0.85)
        {
            return Windows.Foundation.Rect.Empty;
        }
        return new Windows.Foundation.Rect(x0, y0, boxWidth, boxHeight);
    }

    private static bool IsContentStable(List<Windows.Foundation.Rect> samples)
    {
        var last = samples[^1];
        foreach (var s in samples)
        {
            if (Math.Abs(s.X - last.X) > 6 || Math.Abs(s.Y - last.Y) > 6 ||
                Math.Abs(s.Right - last.Right) > 6 || Math.Abs(s.Bottom - last.Bottom) > 6)
            {
                return false;
            }
        }
        return true;
    }

    private static Windows.Foundation.Rect MergeContentSamples(List<Windows.Foundation.Rect> samples)
    {
        var xs0 = samples.Select(s => s.X).OrderBy(v => v).ToList();
        var ys0 = samples.Select(s => s.Y).OrderBy(v => v).ToList();
        var xs1 = samples.Select(s => s.Right).OrderBy(v => v).ToList();
        var ys1 = samples.Select(s => s.Bottom).OrderBy(v => v).ToList();
        double Pick(List<double> v, double ratio) => v[Math.Min(v.Count - 1, Math.Max(0, (int)(v.Count * ratio)))];
        double x0 = Pick(xs0, 0.75), y0 = Pick(ys0, 0.75);
        double x1 = Pick(xs1, 0.25), y1 = Pick(ys1, 0.25);
        if (x1 - x0 < 8 || y1 - y0 < 8)
        {
            return samples[0];
        }
        return new Windows.Foundation.Rect(x0, y0, x1 - x0, y1 - y0);
    }

    private void SetupVideoSurface()
    {
        try
        {
            var compositor = ElementCompositionPreview.GetElementVisual(VideoHost).Compositor;
            _videoCanvasDevice = CanvasDevice.GetSharedDevice();
            _videoGraphicsDevice = CanvasComposition.CreateCompositionGraphicsDevice(compositor, _videoCanvasDevice);
            _videoSurface = _videoGraphicsDevice.CreateDrawingSurface(
                new Windows.Foundation.Size(1920, 1080),
                DirectXPixelFormat.B8G8R8A8UIntNormalized,
                DirectXAlphaMode.Premultiplied);
            _videoBrush = compositor.CreateSurfaceBrush(_videoSurface);
            _videoVisual = compositor.CreateSpriteVisual();
            _videoVisual.Brush = _videoBrush;
            ElementCompositionPreview.SetElementChildVisual(VideoHost, _videoVisual);
        }
        catch
        {
        }
    }

    private void UpdateVideoLayout()
    {
        if (_videoVisual is null || _videoBrush is null || _videoSurface is null)
        {
            PDiag("UpdateVideoLayout SKIP null visual/brush/surface");
            return;
        }
        double vw = VideoHost.ActualWidth;
        double vh = VideoHost.ActualHeight;
        if (vw <= 0 || vh <= 0)
        {
            return;
        }
        var surfaceSize = _videoSurface.Size;
        double fw = surfaceSize.Width;
        double fh = surfaceSize.Height;
        if (fw <= 0 || fh <= 0)
        {
            return;
        }
        var box = _contentBox;
        if (box.IsEmpty || box.Width < fw * 0.35 || box.Height < fh * 0.35 ||
            (box.Width >= fw - 4 && box.Height >= fh - 4))
        {
            box = new Windows.Foundation.Rect(0, 0, fw, fh);
        }
        double k = Math.Min(vw / fw, vh / fh);
        double m = SettingsService.Current.ZoomFill
            ? Math.Max(vw / (box.Width * k), vh / (box.Height * k))
            : Math.Min(vw / (box.Width * k), vh / (box.Height * k));
        double ccx = (box.X + box.Width / 2) / fw - 0.5;
        double ccy = (box.Y + box.Height / 2) / fh - 0.5;
        double dx = vw / 2 - m * vw / 2 - ccx * fw * k * m;
        double dy = vh / 2 - m * vh / 2 - ccy * fh * k * m;
        _videoVisual.Size = new Vector2((float)(vw * m), (float)(vh * m));
        _videoVisual.Offset = new Vector3((float)dx, (float)dy, 0);
        if (_videoClip is null || _videoClipGeometry is null)
        {
            var compositor = ElementCompositionPreview.GetElementVisual(VideoHost).Compositor;
            _videoClipGeometry = compositor.CreateRoundedRectangleGeometry();
            _videoClipGeometry.CornerRadius = new Vector2(0, 0);
            _videoClip = compositor.CreateGeometricClip(_videoClipGeometry);
            _videoVisual.Clip = _videoClip;
        }
        _videoClipGeometry.Offset = new Vector2((float)-dx, (float)-dy);
        _videoClipGeometry.Size = new Vector2((float)vw, (float)vh);
        _videoBrush.Stretch = CompositionStretch.Uniform;
        double s = Math.Min(vw * m / fw, vh * m / fh);
        _frameScale = s;
        _frameOrigin = new Windows.Foundation.Point(
            dx + (vw * m - fw * s) / 2,
            dy + (vh * m - fh * s) / 2);
        _contentBottomScreen = _frameOrigin.Y + box.Bottom * s;
        _contentCenterScreen = _frameOrigin.X + (box.X + box.Width / 2) * s;
        UpdateSubtitleLayout();
    }

    private void UpdateSubtitleLayout()
    {
        var rw = Root.ActualWidth;
        var rh = Root.ActualHeight;
        if (rw <= 0 || rh <= 0)
        {
            return;
        }
        var scale = _frameScale;
        if (scale <= 0)
        {
            SubtitleText.Margin = new Thickness(24, 0, 24, 96);
            return;
        }
        var bar = rh - _contentBottomScreen;
        var bottom = bar < 24 ? 96 : Math.Max(12, bar - 12);
        var shift = _contentCenterScreen - rw / 2;
        SubtitleText.Margin = new Thickness(
            Math.Max(24, 24 + shift * 2), 0,
            Math.Max(24, 24 - shift * 2), bottom);
        if (_renderedCue?.Image is { } image)
        {
            SubtitleImage.Width = image.Width * scale;
            SubtitleImage.Height = image.Height * scale;
            SubtitleImage.Margin = new Thickness(
                _frameOrigin.X + image.OffsetX * scale,
                _frameOrigin.Y + image.OffsetY * scale, 0, 0);
            if (_pgsRenderScale <= 0 || Math.Abs(_pgsRenderScale - scale) / scale > 0.02)
            {
                _ = RenderPgsAsync(image, _renderedCue);
            }
        }
    }

    private void ApplyZoomMode()
    {
        var fill = SettingsService.Current.ZoomFill;
        ZoomFitItem.IsChecked = !fill;
        ZoomFillItem.IsChecked = fill;
        UpdateVideoLayout();
    }

    private void ZoomFitItem_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Current.ZoomFill = false;
        SettingsService.Save();
        ApplyZoomMode();
    }

    private void ZoomFillItem_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Current.ZoomFill = true;
        SettingsService.Save();
        ApplyZoomMode();
    }

    private void DisposeVideoSurface()
    {
        _videoBrush?.Dispose();
        _videoBrush = null;
        _videoSurface?.Dispose();
        _videoSurface = null;
        _videoGraphicsDevice?.Dispose();
        _videoGraphicsDevice = null;
        _videoCanvasDevice = null;
        _videoClip = null;
        _videoClipGeometry = null;
        _videoVisual = null;
        _frameScale = 0;
        _pgsRenderScale = 0;
        lock (_videoFrameGate)
        {
            _videoReadyFrame = null;
        }
    }

    public void BeginWindowModeChange()
    {
    }

    private void ShowSwitchCover(int gen)
    {
        _switchCoverGen = gen;
        _switchCoverFallbackTimer.Stop();
        _switchCoverDelayTimer.Stop();
        StopSwitchCoverAnimation();
        SwitchCover.Opacity = 1;
        SwitchCover.Visibility = Visibility.Visible;
        _switchCoverFallbackTimer.Start();
    }

    private void FadeOutSwitchCover()
    {
        if (SwitchCover.Visibility != Visibility.Visible)
        {
            return;
        }
        _switchCoverFallbackTimer.Stop();
        _switchCoverDelayTimer.Stop();
        StopSwitchCoverAnimation();
        var animation = new DoubleAnimation
        {
            From = SwitchCover.Opacity,
            To = 0,
            Duration = new Duration(TimeSpan.FromMilliseconds(260)),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(animation, SwitchCover);
        Storyboard.SetTargetProperty(animation, "Opacity");
        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Completed += (_, _) =>
        {
            if (ReferenceEquals(_switchCoverStoryboard, storyboard))
            {
                SwitchCover.Visibility = Visibility.Collapsed;
                _switchCoverStoryboard = null;
            }
        };
        _switchCoverStoryboard = storyboard;
        storyboard.Begin();
    }

    private void HideSwitchCoverInstant()
    {
        _switchCoverFallbackTimer.Stop();
        _switchCoverDelayTimer.Stop();
        StopSwitchCoverAnimation();
        SwitchCover.Opacity = 0;
        SwitchCover.Visibility = Visibility.Collapsed;
    }

    private void StopSwitchCoverAnimation()
    {
        var storyboard = _switchCoverStoryboard;
        _switchCoverStoryboard = null;
        storyboard?.Stop();
    }

    private void SyncWindowMode()
    {
        var main = MainWindow.Instance;
        var fullscreen = main?.IsFullscreen == true;
        var windowFullscreen = main?.IsWindowFullscreen == true;
        var immersive = fullscreen || windowFullscreen;
        PageBackdrop.Visibility = immersive ? Visibility.Collapsed : Visibility.Visible;
        FullscreenIcon.Glyph = windowFullscreen ? "\uE73F" : "\uE9A6";
        ToolTipService.SetToolTip(FullscreenButton, windowFullscreen ? L("退出窗口全屏") : L("窗口全屏"));
        BarFullscreenIcon.Glyph = fullscreen ? "\uE73F" : "\uE740";
        ToolTipService.SetToolTip(BarFullscreenButton, fullscreen ? L("退出全屏") : L("全屏"));
    }

    private void Root_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        _doubleTapTick = Environment.TickCount64;
        if (_tapTogglePending && _doubleTapTick - _tapToggleTick < 600)
        {
            _tapTogglePending = false;
            if (Playback.IsPlaying != _playingBeforeTap)
            {
                Playback.Toggle();
                SyncPlayState();
            }
        }
        if (e.OriginalSource is DependencyObject source &&
            (IsDescendantOf(source, OverlayHost) || IsDescendantOf(source, PreviewPopup)))
        {
            return;
        }
        MainWindow.Instance?.ToggleFullscreen();
    }

    private void Root_Tapped(object sender, TappedRoutedEventArgs e)
    {
        _tapTogglePending = false;
        if (Environment.TickCount64 - _doubleTapTick < 400)
        {
            return;
        }
        if (!SettingsService.Current.ClickVideoToToggle || !Playback.HasMedia)
        {
            return;
        }
        if (e.OriginalSource is DependencyObject source &&
            (IsDescendantOf(source, OverlayHost) || IsDescendantOf(source, PreviewPopup) || IsDescendantOf(source, TitleHost)))
        {
            return;
        }
        _playingBeforeTap = Playback.IsPlaying;
        Playback.Toggle();
        SyncPlayState();
        _tapTogglePending = true;
        _tapToggleTick = Environment.TickCount64;
    }

    public void SyncPlayState()
    {
        SetPlayIcon(Playback.IsPlaying);
    }

    private void SetPlayIcon(bool playing)
    {
        PlayIcon.Glyph = playing ? "\uE769" : "\uE768";
    }

    private static bool IsDescendantOf(DependencyObject node, DependencyObject ancestor)
    {
        while (node is not null)
        {
            if (node == ancestor)
            {
                return true;
            }
            node = VisualTreeHelper.GetParent(node);
        }
        return false;
    }

    private void RepeatButton_Click(object sender, RoutedEventArgs e)
    {
        Playlist.Repeat = Playlist.Repeat switch
        {
            PlaylistRepeatMode.Off => PlaylistRepeatMode.All,
            PlaylistRepeatMode.All => PlaylistRepeatMode.One,
            _ => PlaylistRepeatMode.Off
        };
        SettingsService.Current.Repeat = (int)Playlist.Repeat;
        SettingsService.Save();
        SyncModeButtons();
    }

    private void ShuffleButton_Click(object sender, RoutedEventArgs e)
    {
        Playlist.IsShuffle = !Playlist.IsShuffle;
        SettingsService.Current.Shuffle = Playlist.IsShuffle;
        SettingsService.Save();
        SyncModeButtons();
    }

    private void SyncModeButtons()
    {
        RepeatIcon.Glyph = Playlist.Repeat == PlaylistRepeatMode.One ? "\uE8ED" : "\uE8EE";
        RepeatButton.Opacity = Playlist.Repeat == PlaylistRepeatMode.Off ? 0.5 : 1.0;
        ToolTipService.SetToolTip(RepeatButton, Playlist.Repeat switch
        {
            PlaylistRepeatMode.All => L("循环全部"),
            PlaylistRepeatMode.One => L("单曲循环"),
            _ => L("循环关闭")
        });
        ShuffleButton.Opacity = Playlist.IsShuffle ? 1.0 : 0.5;
    }

    private async void LoadSubtitleItem_Click(object sender, RoutedEventArgs e)
    {
        if (_embeddedTrackIndex >= 0)
        {
            SetEmbeddedTrack(-1);
        }
        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        foreach (var ext in SubtitleService.SubtitleExtensions)
        {
            picker.FileTypeFilter.Add(ext);
        }

        if (MainWindow.Instance is not null)
        {
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(MainWindow.Instance));
        }

        var file = await picker.PickSingleFileAsync();
        if (file is null)
        {
            return;
        }
        LoadSubtitlePath(file.Path);
    }

    private static List<SubtitleCue> LoadCuesFor(string videoPath)
    {
        if (!SettingsService.Current.ExternalSubtitles.TryGetValue(videoPath, out var saved))
        {
            return SubtitleService.TryLoadMatched(videoPath) ?? [];
        }
        if (saved.Length == 0)
        {
            return [];
        }
        if (!File.Exists(saved))
        {
            return SubtitleService.TryLoadMatched(videoPath) ?? [];
        }
        try
        {
            return SubtitleService.LoadFromFile(saved);
        }
        catch
        {
            return [];
        }
    }

    public void LoadSubtitlePath(string path)
    {
        try
        {
            _cues = SubtitleService.LoadFromFile(path);
            _renderedCue = null;
            SubtitleText.Text = "";
            if (Playlist.Current is { } current)
            {
                SettingsService.Current.ExternalSubtitles[current.Path] = path;
                SettingsService.Save();
            }
        }
        catch (Exception ex)
        {
            ShowTitle(LocalizationService.L("字幕加载失败：{0}", ex.Message));
        }
    }

    private void CloseSubtitleItem_Click(object sender, RoutedEventArgs e)
    {
        if (_embeddedTrackIndex >= 0)
        {
            SetEmbeddedTrack(-1);
            return;
        }
        _cues = [];
        SubtitleText.Text = "";
        if (Playlist.Current is { } current)
        {
            SettingsService.Current.ExternalSubtitles[current.Path] = "";
            SettingsService.Save();
        }
    }

    private void ResetEmbeddedTracks()
    {
        _embeddedTrackIndex = -1;
        try
        {
            Playback.SelectedSubtitleTrack = -1;
        }
        catch
        {
        }
    }

    private void BuildSubtitleMenu()
    {
        var menu = new MenuFlyout();
        var load = new MenuFlyoutItem { Text = L("加载字幕文件...") };
        load.Click += LoadSubtitleItem_Click;
        menu.Items.Add(load);

        TrackDescription[] tracks = [];
        try
        {
            tracks = Playback.SubtitleTracks;
        }
        catch
        {
        }
        if (tracks.Length > 0)
        {
            foreach (var track in tracks)
            {
                var label = string.IsNullOrWhiteSpace(track.Name)
                    ? LocalizationService.L("内封轨道 {0}", track.Id)
                    : track.Name;
                var entry = new ToggleMenuFlyoutItem { Text = label, IsChecked = track.Id == _embeddedTrackIndex };
                var id = track.Id;
                entry.Click += (_, _) => SetEmbeddedTrack(id == _embeddedTrackIndex ? -1 : id);
                menu.Items.Add(entry);
            }
        }

        var close = new MenuFlyoutItem { Text = L("关闭字幕") };
        close.Click += CloseSubtitleItem_Click;
        menu.Items.Add(close);
        SubtitleButton.Flyout = menu;
    }

    private void SetEmbeddedTrack(int index)
    {
        _embeddedTrackIndex = index;
        _cues = [];
        SubtitleText.Text = "";
        _renderedCue = null;
        SubtitleImage.Visibility = Visibility.Collapsed;
        try
        {
            Playback.SelectedSubtitleTrack = index;
        }
        catch
        {
        }
        BuildSubtitleMenu();
    }

    private void RateItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string tag && double.TryParse(tag, out var rate))
        {
            Playback.Rate = rate;
            SettingsService.Current.Rate = rate;
            SettingsService.Save();
            SyncRateUI();
        }
    }

    public void SyncVolumeUI()
    {
        VolumeSlider.Value = Playback.Volume * 100;
        VolumeIcon.Glyph = Playback.IsMuted || Playback.Volume <= 0 ? "\uE74F" : "\uE767";
    }

    private void SyncRateUI()
    {
        RateText.Text = $"{Playback.Rate:0.0#}\u00D7";
    }

    public void ShowRateOsd(double rate)
    {
        RateOsdText.Text = $"{rate:0.0#}\u00D7";
        RateOsd.Visibility = Visibility.Visible;
        _osdTimer.Stop();
    }

    public void HideRateOsd()
    {
        _osdTimer.Stop();
        RateOsd.Visibility = Visibility.Collapsed;
    }

    public void ShowVolumeOsd(int percent, bool muted)
    {
        if (VolumeOsd is null)
        {
            return;
        }
        VolumeOsdText.Text = $"{percent}%";
        VolumeOsdIcon.Glyph = muted || percent <= 0 ? "\uE74F" : "\uE767";
        VolumeOsd.Visibility = Visibility.Visible;
        _volumeOsdTimer.Stop();
        _volumeOsdTimer.Start();
    }

    private void RefreshTransportButtons()
    {
        PrevButton.IsEnabled = Playlist.CurrentIndex > 0;
        NextButton.IsEnabled = Playlist.CurrentIndex < Playlist.Count - 1;
        EpisodeButton.Visibility = Playlist.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (EpisodeFlyout.IsOpen)
        {
            BuildEpisodePanel();
        }
    }

    private void EpisodeFlyout_Opened(object? sender, object e) => BuildEpisodePanel();

    private void BuildEpisodePanel()
    {
        EpisodeList.Children.Clear();
        var items = Playlist.Items;
        EpisodeHeader.Text = LocalizationService.L("播放列表 · {0} 集", items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            EpisodeList.Children.Add(BuildEpisodeRow(items[i], i));
        }
    }

    private Button BuildEpisodeRow(StorageFile file, int index)
    {
        var current = index == Playlist.CurrentIndex;
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icon = new FontIcon
        {
            Glyph = "\uE768",
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = current ? Visibility.Visible : Visibility.Collapsed
        };
        var label = new TextBlock
        {
            Text = LibraryService.Instance.DisplayNameOf(file.Path),
            FontSize = 13,
            FontFamily = (FontFamily)Application.Current.Resources[current ? "AppUiFontBold" : "AppUiFont"],
            FontWeight = current ? FontWeights.Bold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(icon, 0);
        Grid.SetColumn(label, 1);
        row.Children.Add(icon);
        row.Children.Add(label);

        var button = new Button
        {
            Content = row,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 6, 8, 6),
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Colors.Transparent)
        };
        button.Click += (_, _) =>
        {
            EpisodeFlyout.Hide();
            Playlist.JumpTo(index);
        };
        return button;
    }

    private void VolumeSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (VolumeSlider is null)
        {
            return;
        }
        Playback.Volume = VolumeSlider.Value / 100.0;
        SettingsService.Current.Volume = Playback.Volume;
        SettingsService.Save();
        VolumeIcon.Glyph = VolumeSlider.Value <= 0 ? "\uE74F" : "\uE767";
    }

    private void VolumeSlider_KeyUp(object sender, KeyRoutedEventArgs e)
    {
        Root.Focus(FocusState.Programmatic);
    }

    private void UpdatePositionUI()
    {
        var duration = Playback.Duration;
        var position = Playback.Position;
        if (duration.TotalSeconds > 0)
        {
            ProgressSlider.Maximum = duration.TotalSeconds;
            if (!_isSeeking)
            {
                ProgressSlider.Value = position.TotalSeconds;
            }
        }
        CurrentTimeText.Text = FormatTime(position);
        DurationText.Text = FormatTime(duration);
    }

    private void UpdateSubtitle()
    {
        var position = Playback.Position;
        SubtitleCue? current = null;
        foreach (var cue in _cues)
        {
            if (cue.Start > position)
            {
                break;
            }
            if (cue.End > position)
            {
                current = cue;
                break;
            }
        }
        if (current?.Image is { } image)
        {
            if (!ReferenceEquals(current, _renderedCue))
            {
                _ = RenderPgsAsync(image, current);
            }
            SubtitleImage.Visibility = Visibility.Visible;
            SubtitleText.Text = "";
            return;
        }
        _renderedCue = null;
        SubtitleImage.Visibility = Visibility.Collapsed;
        var text = current?.Text ?? "";
        if (SubtitleText.Text != text)
        {
            SubtitleText.Text = text;
        }
    }

    private async Task RenderPgsAsync(PgsImage image, SubtitleCue cue)
    {
        var scale = _frameScale;
        double ox, oy;
        if (scale > 0)
        {
            ox = _frameOrigin.X;
            oy = _frameOrigin.Y;
        }
        else
        {
            var rw = Root.ActualWidth;
            var rh = Root.ActualHeight;
            if (rw <= 0 || rh <= 0)
            {
                return;
            }
            var vw = Playback.VideoWidth;
            var vh = Playback.VideoHeight;
            if (vw <= 0 || vh <= 0)
            {
                vw = image.VideoWidth;
                vh = image.VideoHeight;
            }
            if (vw <= 0 || vh <= 0)
            {
                return;
            }
            scale = Math.Min(rw / vw, rh / vh);
            ox = (rw - vw * scale) / 2;
            oy = (rh - vh * scale) / 2;
        }
        _pgsRenderScale = scale;
        var dpi = XamlRoot?.RasterizationScale ?? 1.0;
        if (dpi <= 0)
        {
            dpi = 1;
        }
        var targetWidth = Math.Max(1, (int)Math.Round(image.Width * scale * dpi));
        var targetHeight = Math.Max(1, (int)Math.Round(image.Height * scale * dpi));
        try
        {
            var buffer = new byte[targetWidth * targetHeight * 4];
            for (var y = 0; y < targetHeight; y++)
            {
                var sy = (int)((long)y * image.Height / targetHeight);
                var srcRow = sy * image.Width;
                for (var x = 0; x < targetWidth; x++)
                {
                    var sx = (int)((long)x * image.Width / targetWidth);
                    var color = image.Palette[image.Indices[srcRow + sx]];
                    if (color is null || color[3] == 0)
                    {
                        continue;
                    }
                    var a = color[3];
                    var dst = (y * targetWidth + x) * 4;
                    buffer[dst] = (byte)(color[0] * a / 255);
                    buffer[dst + 1] = (byte)(color[1] * a / 255);
                    buffer[dst + 2] = (byte)(color[2] * a / 255);
                    buffer[dst + 3] = a;
                }
            }
            using var writer = new DataWriter();
            writer.WriteBytes(buffer);
            var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
                writer.DetachBuffer(),
                BitmapPixelFormat.Bgra8,
                targetWidth,
                targetHeight,
                BitmapAlphaMode.Premultiplied);
            var source = new SoftwareBitmapSource();
            await source.SetBitmapAsync(bitmap);
            _renderedCue = cue;
            SubtitleImage.Width = image.Width * scale;
            SubtitleImage.Height = image.Height * scale;
            SubtitleImage.Margin = new Thickness(
                ox + image.OffsetX * scale,
                oy + image.OffsetY * scale, 0, 0);
            SubtitleImage.Source = source;
        }
        catch
        {
            SubtitleImage.Visibility = Visibility.Collapsed;
        }
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found)
            {
                return found;
            }
            var nested = FindDescendant<T>(child);
            if (nested is not null)
            {
                return nested;
            }
        }
        return null;
    }

    private static string FormatTime(TimeSpan t)
    {
        t = t < TimeSpan.Zero ? TimeSpan.Zero : t;
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes}:{t.Seconds:00}";
    }

    private void ProgressSlider_PointerEntered(object sender, PointerRoutedEventArgs e) => QueuePreview(e);

    private void ProgressSlider_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        HoldSeekAnchor(e);
        QueuePreview(e);
    }

    private void HoldSeekAnchor(PointerRoutedEventArgs e)
    {
        if (!_isSeeking || _seekDragUnlocked)
        {
            return;
        }
        var x = e.GetCurrentPoint(ProgressSlider).Position.X;
        if (Math.Abs(x - _seekPressX) >= SeekDragThreshold)
        {
            _seekDragUnlocked = true;
            return;
        }
        if (ProgressSlider.Value != _seekAnchorValue)
        {
            ProgressSlider.Value = _seekAnchorValue;
        }
    }

    private void ProgressSlider_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        _pointerOnSlider = false;
        _previewShowTimer.Stop();
        if (!_isSeeking)
        {
            HidePreview();
        }
    }

    private void QueuePreview(PointerRoutedEventArgs e)
    {
        _pointerOnSlider = true;
        CapturePreviewPoint(e);
        if (_isSeeking || PreviewPopup.Visibility == Visibility.Visible)
        {
            ShowPreview();
            return;
        }
        _previewShowTimer.Stop();
        _previewShowTimer.Start();
    }

    private void CapturePreviewPoint(PointerRoutedEventArgs e)
    {
        var sliderPoint = e.GetCurrentPoint(ProgressSlider).Position;
        var x = _isSeeking && !_seekDragUnlocked ? _seekPressX : sliderPoint.X;
        var thumb = FindDescendant<Thumb>(ProgressSlider);
        var inset = thumb?.ActualWidth / 2 ?? 12;
        _previewRatio = ProgressSlider.ActualWidth > inset * 2
            ? Math.Clamp((x - inset) / (ProgressSlider.ActualWidth - inset * 2), 0, 1)
            : Math.Clamp(x / ProgressSlider.ActualWidth, 0, 1);
        _previewPageX = e.GetCurrentPoint(this).Position.X;
    }

    private void ShowPreview()
    {
        var duration = Playback.Duration;
        if (duration.TotalSeconds <= 0)
        {
            return;
        }

        PreviewTime.Text = FormatTime(TimeSpan.FromSeconds(Math.Round(duration.TotalSeconds * _previewRatio)));

        if (_previewFrames is { Length: > 0 } frames)
        {
            var index = Math.Clamp((int)Math.Round(_previewRatio * frames.Length - 0.5), 0, frames.Length - 1);
            ShowPreviewFrame(frames, index);
        }

        _previewExactTimer.Stop();
        _previewExactTimer.Start();

        var hostWidth = OverlayHost.ActualWidth;
        var barRight = 14 + (hostWidth > 0 ? hostWidth : 600);
        var left = Math.Clamp(_previewPageX - 86, 14, Math.Max(14, barRight - 174));
        PreviewPopup.Margin = new Thickness(left, 0, 0, 14 + OverlayHost.ActualHeight + 6);
        PreviewPopup.Visibility = Visibility.Visible;
    }

    private void ShowPreviewFrame(string[] frames, int index)
    {
        _previewFrameIndex = index;
        if (_previewBitmaps is null || _previewBitmaps.Length != frames.Length)
        {
            _previewBitmaps = new BitmapImage?[frames.Length];
        }

        var actual = NearestFrame(frames, index);
        if (actual < 0)
        {
            PreviewImage.Source = null;
            PreviewImage.Visibility = Visibility.Collapsed;
            return;
        }
        if (_previewBitmaps[actual] is { } cached)
        {
            PreviewImage.Source = cached;
            PreviewImage.Visibility = Visibility.Visible;
            return;
        }

        PreviewImage.Source = null;
        PreviewImage.Visibility = Visibility.Collapsed;
        _ = LoadPreviewFrameAsync(frames, actual);
    }

    private static int NearestFrame(string[] frames, int index)
    {
        for (var offset = 0; offset < frames.Length; offset++)
        {
            var left = index - offset;
            if (left >= 0 && File.Exists(frames[left]))
            {
                return left;
            }
            var right = index + offset;
            if (right < frames.Length && right != left && File.Exists(frames[right]))
            {
                return right;
            }
        }
        return -1;
    }

    private async Task LoadPreviewFrameAsync(string[] frames, int index)
    {
        try
        {
            using var stream = File.OpenRead(frames[index]);
            var bitmap = new BitmapImage { DecodePixelWidth = PreviewService.FrameWidth };
            await bitmap.SetSourceAsync(stream.AsRandomAccessStream());
            if (_previewBitmaps is null || _previewBitmaps.Length != frames.Length)
            {
                return;
            }
            _previewBitmaps[index] = bitmap;
            if (PreviewPopup.Visibility == Visibility.Visible &&
                _previewFrameIndex >= 0 &&
                NearestFrame(frames, _previewFrameIndex) == index)
            {
                var seconds = Playback.Duration.TotalSeconds * _previewRatio;
                if (_exactCache.ContainsKey((int)Math.Round(seconds * 2)))
                {
                    return;
                }
                PreviewImage.Source = bitmap;
                PreviewImage.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex)
        {
            PreviewService.Log($"load frame {index} failed: {ex.GetType().Name} {ex.Message}");
        }
    }

    private void HidePreview()
    {
        _previewShowTimer.Stop();
        _previewExactTimer.Stop();
        _exactCts?.Cancel();
        PreviewPopup.Visibility = Visibility.Collapsed;
    }

    private async Task LoadExactPreviewAsync()
    {
        var duration = Playback.Duration;
        var seconds = duration.TotalSeconds * _previewRatio;
        if (seconds <= 0 || duration.TotalSeconds <= 0)
        {
            return;
        }
        if (seconds >= duration.TotalSeconds)
        {
            seconds = duration.TotalSeconds - 0.1;
            if (seconds <= 0)
            {
                return;
            }
        }

        var key = (int)Math.Round(seconds * 2);
        if (_exactCache.TryGetValue(key, out var cached))
        {
            ApplyExactPreview(cached);
            return;
        }

        _exactCts?.Cancel();
        _exactCts?.Dispose();
        _exactCts = new CancellationTokenSource();
        var token = _exactCts.Token;
        var file = Playlist.Current;
        if (file is null)
        {
            return;
        }

        var locked = false;
        try
        {
            await _exactGate.WaitAsync(token);
            locked = true;
            if (_exactCache.TryGetValue(key, out cached))
            {
                token.ThrowIfCancellationRequested();
                ApplyExactPreview(cached);
                return;
            }
            if (_previewGrabber is null || _previewGrabberPath != file.Path)
            {
                _previewGrabber?.Dispose();
                _previewGrabber = await PreviewService.OpenGrabberAsync(file.Path);
                _previewGrabberPath = file.Path;
            }
            var bytes = await PreviewService.ExtractExactFrameAsync(_previewGrabber, seconds, token);
            var image = new BitmapImage();
            using var stream = new MemoryStream(bytes);
            await image.SetSourceAsync(stream.AsRandomAccessStream());
            token.ThrowIfCancellationRequested();
            if (_exactCache.Count > 40)
            {
                _exactCache.Clear();
            }
            _exactCache[key] = image;
            ApplyExactPreview(image);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            PreviewService.Log($"exact preview failed @{seconds:0.0}: {ex.GetType().Name} {ex.Message}");
        }
        finally
        {
            if (locked)
            {
                _exactGate.Release();
            }
        }
    }

    private void ApplyExactPreview(BitmapImage image)
    {
        if (PreviewPopup.Visibility != Visibility.Visible)
        {
            return;
        }
        PreviewImage.Source = image;
        PreviewImage.Visibility = Visibility.Visible;
    }

    private void ProgressSlider_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _isSeeking = true;
        _seekDragUnlocked = false;
        _seekPressX = e.GetCurrentPoint(ProgressSlider).Position.X;
        _seekAnchorValue = ProgressSlider.Value;
        _resumeAfterSeek = Playback.State == MediaPlaybackState.Playing;
        if (_resumeAfterSeek)
        {
            Playback.Pause();
        }
    }

    private void ProgressSlider_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        FinishSeek();
    }

    private void ProgressSlider_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        FinishSeek();
    }

    private void FinishSeek()
    {
        if (!_isSeeking)
        {
            return;
        }
        _isSeeking = false;
        _seekDragUnlocked = false;
        Playback.Seek(TimeSpan.FromSeconds(ProgressSlider.Value));
        if (_resumeAfterSeek)
        {
            Playback.Play();
        }
        else
        {
            Playback.StepFrame();
        }
        _resumeAfterSeek = false;
        UpdatePositionUI();
        HidePreview();
        Root.Focus(FocusState.Programmatic);
    }

    private async void ScreenshotButton_Click(object sender, RoutedEventArgs e)
    {
        var file = Playlist.Current;
        if (file is null || Playback.Duration <= TimeSpan.Zero)
        {
            return;
        }
        ScreenshotButton.IsEnabled = false;
        try
        {
            var position = Playback.Position;
            var subtitleText = SubtitleText.Text;
            var pgs = SnapshotPgsBitmap();
            string? path = null;
            var png = await ScreenshotService.RenderFrameAsync(file.Path, position);
            if (png is not null)
            {
                if (SettingsService.Current.ScreenshotSubtitle &&
                    (pgs is not null || !string.IsNullOrWhiteSpace(subtitleText)))
                {
                    png = await ComposeSubtitleAsync(png, subtitleText, pgs) ?? png;
                }
                path = await ScreenshotService.SaveAsync(LibraryService.Instance.DisplayNameOf(file.Path), png);
            }
            ShowToast(path is null ? L("截图失败") : LocalizationService.L("已保存截图：{0}", path));
        }
        finally
        {
            ScreenshotButton.IsEnabled = true;
        }
    }

    private sealed record PgsSnapshot(SoftwareBitmap Bitmap, double X, double Y, double Width, double Height);

    private PgsSnapshot? SnapshotPgsBitmap()
    {
        if (SubtitleImage.Visibility != Visibility.Visible || _renderedCue?.Image is not { } image)
        {
            return null;
        }
        try
        {
            var buffer = new byte[image.Width * image.Height * 4];
            for (var i = 0; i < image.Width * image.Height; i++)
            {
                var color = image.Palette[image.Indices[i]];
                if (color is null || color[3] == 0)
                {
                    continue;
                }
                var a = color[3];
                buffer[i * 4] = (byte)(color[0] * a / 255);
                buffer[i * 4 + 1] = (byte)(color[1] * a / 255);
                buffer[i * 4 + 2] = (byte)(color[2] * a / 255);
                buffer[i * 4 + 3] = a;
            }
            using var writer = new DataWriter();
            writer.WriteBytes(buffer);
            var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
                writer.DetachBuffer(),
                BitmapPixelFormat.Bgra8,
                image.Width,
                image.Height,
                BitmapAlphaMode.Premultiplied);
            return new PgsSnapshot(
                bitmap,
                image.OffsetX / (double)image.VideoWidth,
                image.OffsetY / (double)image.VideoHeight,
                image.Width / (double)image.VideoWidth,
                image.Height / (double)image.VideoHeight);
        }
        catch
        {
            return null;
        }
    }

    private async Task<byte[]?> ComposeSubtitleAsync(byte[] framePng, string subtitle, PgsSnapshot? pgs)
    {
        try
        {
            var scale = XamlRoot.RasterizationScale;
            using var frameStream = new MemoryStream(framePng).AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(frameStream);
            var frameWidth = (int)decoder.PixelWidth;
            var frameHeight = (int)decoder.PixelHeight;
            if (frameWidth <= 0 || frameHeight <= 0 || scale <= 0)
            {
                return null;
            }
            var width = frameWidth / scale;
            var height = frameHeight / scale;

            var source = new SoftwareBitmapSource();
            await source.SetBitmapAsync(await decoder.GetSoftwareBitmapAsync(
                BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied));

            var host = new Grid { Width = width, Height = height };
            host.Children.Add(new Image
            {
                Source = source,
                Width = width,
                Height = height,
                Stretch = Stretch.Fill
            });
            if (pgs is not null)
            {
                var pgsSource = new SoftwareBitmapSource();
                await pgsSource.SetBitmapAsync(pgs.Bitmap);
                host.Children.Add(new Image
                {
                    Source = pgsSource,
                    Width = pgs.Width * width,
                    Height = pgs.Height * height,
                    Margin = new Thickness(pgs.X * width, pgs.Y * height, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Stretch = Stretch.Fill
                });
            }
            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                host.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    FontSize = Math.Max(14, height * 0.033),
                    Foreground = new SolidColorBrush(Colors.White),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = width * 0.92,
                    Margin = new Thickness(0, 0, 0, height * 0.12)
                });
            }

            var container = new Grid
            {
                IsHitTestVisible = false,
                Children =
                {
                    host,
                    new Border { Background = new SolidColorBrush(Colors.Black) }
                }
            };

            Root.Children.Insert(0, container);
            try
            {
                container.UpdateLayout();
                var bitmap = new RenderTargetBitmap();
                await bitmap.RenderAsync(host);
                var pixels = await bitmap.GetPixelsAsync();
                var pixelBytes = new byte[pixels.Length];
                DataReader.FromBuffer(pixels).ReadBytes(pixelBytes);
                using var output = new InMemoryRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
                encoder.SetPixelData(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied,
                    (uint)bitmap.PixelWidth,
                    (uint)bitmap.PixelHeight,
                    96, 96,
                    pixelBytes);
                await encoder.FlushAsync();
                return await ScreenshotService.ReadStreamAsync(output);
            }
            finally
            {
                Root.Children.Remove(container);
                source.Dispose();
            }
        }
        catch
        {
            return null;
        }
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance?.ExitImmersive();
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
        }
    }

    private void ShowToast(string text)
    {
        TitleText.Text = text;
        TitleHost.Visibility = Visibility.Visible;
        TitleHost.IsHitTestVisible = _overlayShown;
        FadeTo(TitleHost, _overlayShown ? 1 : 0);
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void ShowTitle(string text)
    {
        _title = text;
        _toastTimer.Stop();
        TitleText.Text = text;
        TitleHost.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
        TitleHost.IsHitTestVisible = _overlayShown;
        if (TitleHost.Visibility == Visibility.Visible)
        {
            FadeTo(TitleHost, _overlayShown ? 1 : 0);
        }
    }

    private void ShowVideoTitle(string path)
    {
        ShowTitle(BuildVideoTitle(path));
    }

    private static string BuildVideoTitle(string path)
    {
        var library = LibraryService.Instance;
        var name = library.DisplayNameOf(path);
        if (!library.IsInFolder(path))
        {
            return name;
        }
        var folder = Path.GetDirectoryName(path);
        var folderName = folder is null ? "" : library.DisplayNameOf(folder);
        return string.IsNullOrEmpty(folderName) ? name : $"{folderName}-{name}";
    }

    private static void FadeTo(FrameworkElement element, double opacity)
    {
        var animation = new DoubleAnimation
        {
            To = opacity,
            Duration = new Duration(TimeSpan.FromSeconds(0.2))
        };
        Storyboard.SetTarget(animation, element);
        Storyboard.SetTargetProperty(animation, "Opacity");
        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Begin();
    }

    private void ShowOverlay()
    {
        if (!_overlayShown)
        {
            _overlayShown = true;
            TitleHost.IsHitTestVisible = true;
            if (_barSampleDirty)
            {
                RefreshBarSampleFromReadyFrame();
            }
            FadeTo(OverlayHost, 1);
            FadeTo(BarGlassHost, 1);
            if (TitleHost.Visibility == Visibility.Visible)
            {
                FadeTo(TitleHost, 1);
            }
        }
        if (Playback.HasMedia)
        {
            RestartHideTimer();
        }
        else
        {
            _hideTimer.Stop();
        }
    }

    private void HideOverlay()
    {
        if (_overlayShown)
        {
            _overlayShown = false;
            _barSampleDirty = true;
            TitleHost.IsHitTestVisible = false;
            FadeTo(OverlayHost, 0);
            FadeTo(BarGlassHost, 0);
            if (TitleHost.Visibility == Visibility.Visible)
            {
                FadeTo(TitleHost, 0);
            }
        }
        HidePreview();
    }

    private void RestartHideTimer()
    {
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void Root_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        _lastPointerMoveTick = Environment.TickCount64;
        ShowOverlay();
    }

    private void Root_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        ShowOverlay();
    }

    private void Root_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (Environment.TickCount64 - _lastPointerMoveTick > PointerExitGraceMs)
        {
            return;
        }
        HideOverlay();
    }
}
