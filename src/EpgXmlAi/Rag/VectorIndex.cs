using System.Numerics.Tensors;
using EpgXmlAi.Models;

namespace EpgXmlAi.Rag;

public sealed class VectorIndex
{
  private sealed record IndexedChunk(NewsChunk Chunk, float[]? Vector);

  private readonly List<IndexedChunk> _items = [];

  public int Count => _items.Count;
  public bool HasVectors => _items.Any(i => i.Vector is { Length: > 0 });

  public void Add(NewsChunk chunk, float[]? vector) => _items.Add(new IndexedChunk(chunk, vector));

  public IReadOnlyList<RetrievedChunk> Search(
      string queryText,
      float[]? queryVector,
      IReadOnlyCollection<int>? preferredTeamIds = null,
      int topK = 5)
  {
    if (_items.Count == 0) return [];

    var now = DateTimeOffset.UtcNow;
    var queryTokens = Tokenize(queryText);

    var scored = new List<RetrievedChunk>(_items.Count);
    foreach (var item in _items)
    {
      float baseSim = (queryVector is { Length: > 0 } && item.Vector is { Length: > 0 } && queryVector.Length == item.Vector.Length)
          ? CosineSimilarity(queryVector, item.Vector)
          : LexicalSimilarity(queryTokens, item.Chunk.Text);

      if (baseSim <= 0.01f) continue;

      // Team metadata boost: strongly prefer chunks tagged with the competing teams
      float teamBoost = 0f;
      if (preferredTeamIds is { Count: > 0 } && item.Chunk.TeamIds.Count > 0)
      {
        int overlap = item.Chunk.TeamIds.Count(id => preferredTeamIds.Contains(id));
        if (overlap >= 2) teamBoost = 0.22f;
        else if (overlap == 1) teamBoost = 0.12f;
      }

      // Gentle recency decay: fresher news edges out week-old articles
      double ageDays = Math.Max(0, (now - item.Chunk.PublishedUtc).TotalDays);
      float recencyFactor = (float)(1.0 / (1.0 + 0.06 * ageDays));

      float finalScore = (baseSim + teamBoost) * recencyFactor;
      scored.Add(new RetrievedChunk(item.Chunk, baseSim, finalScore));
    }

    // Deduplicate by article so one long article doesn't occupy all topK slots
    return scored
        .OrderByDescending(s => s.FinalScore)
        .GroupBy(s => s.Chunk.ArticleId)
        .Select(g => g.First())
        .Take(topK)
        .ToList();
  }

  public IReadOnlyList<string> GetTopArticleIdsForTeams(IReadOnlyCollection<int> teamIds, int limit = 3)
  {
    if (teamIds.Count == 0) return [];
    return _items
        .Where(i => i.Chunk.TeamIds.Any(id => teamIds.Contains(id)))
        .OrderByDescending(i => i.Chunk.PublishedUtc)
        .Select(i => i.Chunk.ArticleId)
        .Distinct()
        .Take(limit)
        .ToList();
  }

  private static float CosineSimilarity(float[] a, float[] b)
  {
    float dot = TensorPrimitives.Dot(a, b);
    float normA = MathF.Sqrt(TensorPrimitives.Dot(a, a));
    float normB = MathF.Sqrt(TensorPrimitives.Dot(b, b));
    return (normA > 0 && normB > 0) ? dot / (normA * normB) : 0f;
  }

  private static float LexicalSimilarity(HashSet<string> queryTokens, string text)
  {
    if (queryTokens.Count == 0) return 0f;
    var docTokens = Tokenize(text);
    int hits = queryTokens.Count(docTokens.Contains);
    return (float)hits / MathF.Sqrt(queryTokens.Count * MathF.Max(1, docTokens.Count));
  }

  private static HashSet<string> Tokenize(string text)
  {
    var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    int start = -1;
    for (int i = 0; i <= text.Length; i++)
    {
      bool isWord = i < text.Length && char.IsLetterOrDigit(text[i]);
      if (isWord && start < 0) start = i;
      else if (!isWord && start >= 0)
      {
        if (i - start >= 3) set.Add(text[start..i]);
        start = -1;
      }
    }
    return set;
  }
}
