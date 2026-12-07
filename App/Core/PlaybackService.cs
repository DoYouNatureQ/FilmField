using System.Runtime.InteropServices;
using System.Text;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;
using Windows.Media.Playback;

namespace FilmField.Services;

public sealed class PlaybackService : IDisposable
{
    public static PlaybackService Instance { get; } = new();

    private readonly object _engineGate = new();
    private Task? _engineTask;
    private long _openSeq;
    private LibVLC? _libvlc;
    private LibVLCSharp.Shared.MediaPlayer? _player;
    private double _pendingVolume = 1.0;
    private bool _pendingMuted;
    private double _pendingRate = 1.0;

    private bool _openedNotified;
    private bool _playRequested;
    private bool _mediaEnded;
    private string? _currentPath;
    private byte[]? _outA;
    private byte[]? _outB;
    private bool _outFlip;
    private IntPtr _framePtr;
    private int _frameWidth;
    private int _frameHeight;
    internal static void Diag(string message)
    {
        DiagLog.Write(message);
    }

    public event Action<MediaPlaybackState>? StateChanged;
    public event Action? MediaOpened;
    public event Action? MediaEnded;
    public event Action<string>? MediaFailed;
    public event Action<byte[], int, int>? VideoFrameArrived;
    public event Action<int, int>? VideoSizeChanged;

    private PlaybackService()
    {
    }

    public Task Prepare()
    {
        lock (_engineGate)
        {
            Diag($"Prepare enter, task={( _engineTask is null ? "new" : "existing" )}");
            return _engineTask ??= Task.Run(InitializeEngine);
        }
    }

    private void InitializeEngine()
    {
        Diag("Init begin");
        var nativeDir = Path.Combine(AppContext.BaseDirectory, "libvlc", "win-x64");
        Core.Initialize(nativeDir);
        Diag("Core.Initialize done");
        var pluginDir = Path.Combine(nativeDir, "plugins");
        _libvlc = new LibVLC(
            $"--plugin-path={pluginDir}",
            "--no-video-title-show",
            "--no-sub-autodetect-file",
            "--avcodec-hw=none");
        Diag("LibVLC created");
        _player = new LibVLCSharp.Shared.MediaPlayer(_libvlc);
        Diag("MediaPlayer created");

        _player.Playing += (_, _) =>
        {
            Diag("VLC event Playing");
            if (!_openedNotified)
            {
                _openedNotified = true;
                MediaOpened?.Invoke();
            }
            StateChanged?.Invoke(MediaPlaybackState.Playing);
        };
        _player.Paused += (_, _) =>
        {
            Diag("VLC event Paused");
            StateChanged?.Invoke(MediaPlaybackState.Paused);
        };
        _player.Stopped += (_, _) =>
        {
            Diag("VLC event Stopped");
            StateChanged?.Invoke(MediaPlaybackState.None);
        };
        _player.Opening += (_, _) =>
        {
            Diag("VLC event Opening");
            StateChanged?.Invoke(MediaPlaybackState.Opening);
        };
        _player.Buffering += (_, _) => StateChanged?.Invoke(MediaPlaybackState.Buffering);
        _player.EndReached += (_, _) =>
        {
            Diag("VLC event EndReached");
            _mediaEnded = true;
            MediaEnded?.Invoke();
        };
        _player.EncounteredError += (_, _) =>
        {
            Diag("VLC event EncounteredError");
            MediaFailed?.Invoke("播放失败");
        };

        _player.SetVideoFormatCallbacks(VideoFormatCb, VideoCleanupCb);
        _player.SetVideoCallbacks(VideoLockCb, VideoUnlockCb, VideoDisplayCb);

        _player.Volume = (int)Math.Clamp(Math.Round(_pendingVolume * 100), 0, 200);
        _player.Mute = _pendingMuted;
        _player.SetRate((float)Math.Clamp(_pendingRate, 0.25, 3.0));
    }

    public string? CurrentPath => _currentPath;

    public bool HasMedia => _currentPath is not null;

    public MediaPlaybackState State => _player is null
        ? MediaPlaybackState.None
        : _player.State switch
        {
            VLCState.Playing => MediaPlaybackState.Playing,
            VLCState.Paused => MediaPlaybackState.Paused,
            VLCState.Opening => MediaPlaybackState.Opening,
            VLCState.Buffering => MediaPlaybackState.Buffering,
            _ => MediaPlaybackState.None
        };

    public int VideoWidth => _frameWidth;
    public int VideoHeight => _frameHeight;

    public TimeSpan Position
    {
        get => _player is null
            ? TimeSpan.Zero
            : _mediaEnded ? Duration : TimeSpan.FromMilliseconds(_player.Time);
        set
        {
            if (_player is not null)
            {
                _player.Time = (long)Math.Clamp(value.TotalMilliseconds, 0, Duration.TotalMilliseconds);
            }
        }
    }

    public TimeSpan Duration => _player is null
        ? TimeSpan.Zero
        : TimeSpan.FromMilliseconds(Math.Max(0, _player.Length));

    public double Volume
    {
        get => _player is null ? _pendingVolume : _player.Volume / 100.0;
        set
        {
            _pendingVolume = value;
            if (_player is not null)
            {
                _player.Volume = (int)Math.Clamp(Math.Round(value * 100), 0, 200);
            }
        }
    }

    public bool IsMuted
    {
        get => _player is null ? _pendingMuted : _player.Mute;
        set
        {
            _pendingMuted = value;
            if (_player is not null)
            {
                _player.Mute = value;
            }
        }
    }

    public double Rate
    {
        get => _player is null ? _pendingRate : _player.Rate;
        set
        {
            _pendingRate = value;
            if (_player is not null)
            {
                _player.SetRate((float)Math.Clamp(value, 0.25, 3.0));
            }
        }
    }

    public bool IsPlaying => _playRequested;

    public async Task Open(string path)
    {
        var seq = Interlocked.Increment(ref _openSeq);
        Diag($"Open seq={seq} path={Path.GetFileName(path)}");
        await Prepare();
        Diag($"Open seq={seq} after prepare current={Volatile.Read(ref _openSeq)}");
        if (seq != Volatile.Read(ref _openSeq))
        {
            Diag($"Open seq={seq} STALE skip");
            return;
        }
        _openedNotified = false;
        _mediaEnded = false;
        _currentPath = path;
        using var media = new Media(_libvlc!, path, FromType.FromPath);
        Diag($"Open seq={seq} set Media, state={_player!.State}");
        _player.Media = media;
        _player.Play();
        Diag($"Open seq={seq} Play called, state={_player.State} isPlaying={_player.IsPlaying}");
        _playRequested = true;
    }

    public void Stop()
    {
        _playRequested = false;
        _mediaEnded = false;
        _currentPath = null;
        if (_player is not null)
        {
            _player.Stop();
        }
    }

    public void Play()
    {
        _playRequested = true;
        if (_player is null)
        {
            return;
        }
        try
        {
            if (_mediaEnded || _player.State == VLCState.Ended)
            {
                _mediaEnded = false;
                _player.Stop();
                _player.Time = 0;
                _player.Play();
            }
            else if (_player.State == VLCState.Paused)
            {
                _player.SetPause(false);
            }
            else if (!_player.IsPlaying)
            {
                _player.Play();
            }
        }
        catch
        {
        }
    }

    public void Pause()
    {
        _playRequested = false;
        if (_player is null)
        {
            return;
        }
        try
        {
            _player.SetPause(true);
        }
        catch
        {
        }
    }

    public void Toggle()
    {
        if (_playRequested)
        {
            Pause();
        }
        else
        {
            Play();
        }
    }

    public void Seek(TimeSpan target)
    {
        if (_player is null)
        {
            return;
        }
        _mediaEnded = false;
        if (target < TimeSpan.Zero)
        {
            target = TimeSpan.Zero;
        }
        var duration = Duration;
        if (duration > TimeSpan.Zero && target > duration)
        {
            target = duration;
        }
        _player.Time = (long)target.TotalMilliseconds;
    }

    public void Skip(double seconds) => Seek(Position + TimeSpan.FromSeconds(seconds));

    public void StepFrame()
    {
        if (HasMedia && _player is not null && _player.State == VLCState.Paused)
        {
            _player.NextFrame();
        }
    }

    public TrackDescription[] SubtitleTracks => _player?.SpuDescription ?? [];

    public int SelectedSubtitleTrack
    {
        get => _player?.Spu ?? -1;
        set => _player?.SetSpu(value);
    }

    private uint VideoFormatCb(
        ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
    {
        PerformanceGuard.LockHotModules();
        var fourcc = Encoding.ASCII.GetBytes("RV32");
        Marshal.Copy(fourcc, 0, chroma, 4);
        var pitch = width * 4;
        pitches = pitch;
        lines = height;

        _frameWidth = (int)width;
        _frameHeight = (int)height;
        var size = (int)(pitch * height);
        _outA = new byte[size];
        _outB = new byte[size];
        _outFlip = false;
        if (_framePtr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_framePtr);
        }
        _framePtr = Marshal.AllocHGlobal((int)(pitch * height));
        Diag($"VideoFormatCb {width}x{height} pitch={pitch} ptr={_framePtr}");
        VideoSizeChanged?.Invoke(_frameWidth, _frameHeight);
        return 1;
    }

    private void VideoCleanupCb(ref IntPtr opaque)
    {
        if (_framePtr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_framePtr);
            _framePtr = IntPtr.Zero;
        }
    }

    private IntPtr VideoLockCb(IntPtr opaque, IntPtr planes)
    {
        Marshal.WriteIntPtr(planes, _framePtr);
        return IntPtr.Zero;
    }

    private void VideoUnlockCb(IntPtr opaque, IntPtr picture, IntPtr planes)
    {
    }

    private void VideoDisplayCb(IntPtr opaque, IntPtr picture)
    {
        if (_framePtr == IntPtr.Zero || _outA is null || _outB is null)
        {
            return;
        }
        var buffer = _outFlip ? _outB : _outA;
        Marshal.Copy(_framePtr, buffer, 0, buffer.Length);
        _outFlip = !_outFlip;
        VideoFrameArrived?.Invoke(buffer, _frameWidth, _frameHeight);
    }

    public void Dispose()
    {
        if (_player is null)
        {
            return;
        }
        _player.SetVideoCallbacks(VideoLockCb, null, null);
        _player.Stop();
        _player.Dispose();
        _libvlc!.Dispose();
        if (_framePtr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_framePtr);
            _framePtr = IntPtr.Zero;
        }
    }
}
