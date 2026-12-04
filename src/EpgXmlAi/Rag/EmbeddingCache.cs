using System.Text.Json;

namespace EpgXmlAi.Rag;

public sealed class EmbeddingCache
{
  private readonly string _path;
  private Dictionary<string, float[]> _vectors = new(StringComparer.Ordinal);
  private bool _dirty;

  public EmbeddingCache(string path)
  {
    _path = path;
  }

  public int Count => _vectors.Count;

  public async Task LoadAsync(CancellationToken ct = default)
  {
    if (!File.Exists(_path)) return;
    try
    {
      var json = await File.ReadAllTextAsync(_path, ct);
      var parsed = JsonSerializer.Deserialize<Dictionary<string, float[]>>(json);
      if (parsed is not null) _vectors = new Dictionary<string, float[]>(parsed, StringComparer.Ordinal);
    }
    catch
    {
      _vectors = new Dictionary<string, float[]>(StringComparer.Ordinal);
    }
  }

  public bool TryGet(string key, out float[] vector) => _vectors.TryGetValue(key, out vector!);

  public void Set(string key, float[] vector)
  {
    _vectors[key] = vector;
    _dirty = true;
  }

  private const int MaxEntries = 400;

  public async Task SaveAsync(CancellationToken ct = default)
  {
    if (!_dirty) return;
    if (_vectors.Count > MaxEntries)
    {
      var keep = _vectors.Skip(_vectors.Count - MaxEntries).ToDictionary(k => k.Key, v => v.Value, StringComparer.Ordinal);
      _vectors = keep;
    }
    var dir = Path.GetDirectoryName(_path);
    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    var json = JsonSerializer.Serialize(_vectors);
    await File.WriteAllTextAsync(_path, json, ct);
    _dirty = false;
  }
}
