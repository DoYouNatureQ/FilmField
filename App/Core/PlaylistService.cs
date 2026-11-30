using System.Text.Encodings.Web;
using System.Text.Json;
using Windows.Storage;

namespace FilmField.Services;

public enum PlaylistRepeatMode
{
    Off,
    All,
    One
}

public sealed class PlaylistService
{
    private sealed class QueueStore
    {
        public List<string> Files { get; set; } = [];
        public string? Current { get; set; }
        public int Index { get; set; }
    }

    public static PlaylistService Instance { get; } = new();

    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FilmField");
    private static readonly string FilePath = Path.Combine(Dir, "queue.json");
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly List<StorageFile> _items = [];
    private readonly Random _random = new();
    private bool _restoreAttempted;

    public event Action? QueueChanged;
    public event Action<int>? CurrentIndexChanged;

    public IReadOnlyList<StorageFile> Items => _items;
    public int Count => _items.Count;
    public int CurrentIndex { get; private set; } = -1;
    public PlaylistRepeatMode Repeat { get; set; } = PlaylistRepeatMode.Off;
    public bool IsShuffle { get; set; }

    public StorageFile? Current =>
        CurrentIndex >= 0 && CurrentIndex < _items.Count ? _items[CurrentIndex] : null;

    public int IndexOf(StorageFile file) => _items.IndexOf(file);

    public void SetQueue(IEnumerable<StorageFile> files, int startIndex = 0)
    {
        _items.Clear();
        _items.AddRange(files);
        CurrentIndex = _items.Count > 0 ? Math.Clamp(startIndex, 0, _items.Count - 1) : -1;
        Save();
        QueueChanged?.Invoke();
    }

    public async Task<bool> RestoreAsync()
    {
        if (_restoreAttempted)
        {
            return _items.Count > 0;
        }
        _restoreAttempted = true;
        QueueStore? store = null;
        try
        {
            if (File.Exists(FilePath))
            {
                store = JsonSerializer.Deserialize<QueueStore>(File.ReadAllText(FilePath), Options);
            }
        }
        catch
        {
        }
        if (store is null || store.Files.Count == 0)
        {
            return false;
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<StorageFile>();
        var library = LibraryService.Instance;
        foreach (var path in store.Files)
        {
            if (string.IsNullOrWhiteSpace(path) || !seen.Add(path) || !File.Exists(path) ||
                !library.IsKnown(path))
            {
                continue;
            }
            try
            {
                files.Add(await StorageFile.GetFileFromPathAsync(path));
            }
            catch
            {
            }
        }
        if (files.Count == 0)
        {
            return false;
        }
        if (store.Current is { Length: > 0 } savedCurrent &&
            !files.Any(f => string.Equals(f.Path, savedCurrent, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }
        var index = store.Current is { Length: > 0 } current
            ? files.FindIndex(f => string.Equals(f.Path, current, StringComparison.OrdinalIgnoreCase))
            : -1;
        if (index < 0)
        {
            index = store.Index;
        }
        _items.AddRange(files);
        CurrentIndex = Math.Clamp(index, 0, _items.Count - 1);
        QueueChanged?.Invoke();
        return true;
    }

    public bool MoveNext()
    {
        if (_items.Count == 0)
        {
            return false;
        }
        if (IsShuffle && _items.Count > 1)
        {
            var picked = CurrentIndex;
            while (picked == CurrentIndex)
            {
                picked = _random.Next(_items.Count);
            }
            CurrentIndex = picked;
            Save();
            CurrentIndexChanged?.Invoke(CurrentIndex);
            return true;
        }
        if (CurrentIndex + 1 >= _items.Count)
        {
            if (Repeat != PlaylistRepeatMode.All)
            {
                return false;
            }
            CurrentIndex = 0;
            Save();
            CurrentIndexChanged?.Invoke(CurrentIndex);
            return true;
        }
        CurrentIndex++;
        Save();
        CurrentIndexChanged?.Invoke(CurrentIndex);
        return true;
    }

    public bool MovePrevious()
    {
        if (CurrentIndex <= 0)
        {
            return false;
        }
        CurrentIndex--;
        Save();
        CurrentIndexChanged?.Invoke(CurrentIndex);
        return true;
    }

    public void JumpTo(int index)
    {
        if (index < 0 || index >= _items.Count || index == CurrentIndex)
        {
            return;
        }
        CurrentIndex = index;
        Save();
        CurrentIndexChanged?.Invoke(CurrentIndex);
    }

    public void RemoveAt(int index)
    {
        if (index < 0 || index >= _items.Count)
        {
            return;
        }
        _items.RemoveAt(index);
        if (CurrentIndex >= _items.Count)
        {
            CurrentIndex = _items.Count - 1;
        }
        else if (index < CurrentIndex)
        {
            CurrentIndex--;
        }
        Save();
        QueueChanged?.Invoke();
    }

    private void Save()
    {
        try
        {
            var store = new QueueStore
            {
                Files = _items.Select(f => f.Path).ToList(),
                Current = Current?.Path,
                Index = CurrentIndex
            };
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(store, Options));
        }
        catch
        {
        }
    }
}
