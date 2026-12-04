using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EpgXmlAi.Infrastructure;
using EpgXmlAi.Llm;
using EpgXmlAi.Models;
using Microsoft.Extensions.AI;

namespace EpgXmlAi.Rag;

public sealed class NewsIndexer
{
  private const int ChunkSize = 800;
  private const int ChunkOverlap = 120;
  private const int EmbeddingBatchSize = 20;
  private const int MaxNewEmbeddingsPerRun = 80;

  private readonly IEmbeddingGenerator<string, Embedding<float>>? _embedder;
  private readonly EmbeddingCache _cache;
  private readonly string _embeddingModel;
  private readonly UsageTracker _usage;
  private readonly NewsroomTrace _trace;

  public NewsIndexer(
      IEmbeddingGenerator<string, Embedding<float>>? embedder,
      EmbeddingCache cache,
      string embeddingModel,
      UsageTracker usage,
      NewsroomTrace trace)
  {
    _embedder = embedder;
    _cache = cache;
    _embeddingModel = embeddingModel;
    _usage = usage;
    _trace = trace;
  }

  public async Task<VectorIndex> BuildIndexAsync(IReadOnlyList<NewsArticle> articles, CancellationToken ct = default)
  {
    await _cache.LoadAsync(ct);

    var chunks = new List<NewsChunk>();
    foreach (var article in articles)
    {
      var fullText = BuildArticleText(article);
      var pieces = ChunkText(fullText, ChunkSize, ChunkOverlap);
      for (int i = 0; i < pieces.Count; i++)
      {
        var piece = pieces[i];
        var hash = Hash($"{_embeddingModel}\n{piece}");
        chunks.Add(new NewsChunk(
            ChunkId: $"{article.Id}#{i}",
            ArticleId: article.Id,
            Headline: article.Headline,
            Text: piece,
            PublishedUtc: article.PublishedUtc,
            SourceUrl: article.SourceUrl,
            TeamIds: article.TeamIds,
            ContentHash: hash));
      }
    }

    var index = new VectorIndex();
    int cacheHits = 0;
    var toEmbed = new List<NewsChunk>();

    foreach (var c in chunks)
    {
      if (_cache.TryGet(c.ContentHash, out var vec))
      {
        index.Add(c, vec);
        cacheHits++;
      }
      else
      {
        toEmbed.Add(c);
      }
    }

    int embeddedNow = 0;
    int embeddingCalls = 0;
    long embeddedChars = 0;
    if (_embedder is not null && toEmbed.Count > 0)
    {
      var capped = toEmbed.Take(MaxNewEmbeddingsPerRun).ToList();
      for (int i = 0; i < capped.Count; i += EmbeddingBatchSize)
      {
        if (i > 0) await Task.Delay(350, ct);
        var batch = capped.Skip(i).Take(EmbeddingBatchSize).ToList();
        try
        {
          embeddingCalls++;
          var results = await _embedder.GenerateAsync(batch.Select(b => b.Text), cancellationToken: ct);
          for (int j = 0; j < batch.Count; j++)
          {
            var vec = results[j].Vector.ToArray();
            _cache.Set(batch[j].ContentHash, vec);
            index.Add(batch[j], vec);
            embeddedNow++;
            embeddedChars += batch[j].Text.Length;
          }
        }
        catch (Exception ex)
        {
          _trace.Warn($"Embedding batch failed ({ex.Message}); indexing remaining chunks for lexical search.");
          foreach (var remaining in capped.Skip(i))
            index.Add(remaining, null);
          break;
        }
      }
      foreach (var overflow in toEmbed.Skip(MaxNewEmbeddingsPerRun))
        index.Add(overflow, null);
      await _cache.SaveAsync(ct);
    }
    else
    {
      foreach (var c in toEmbed) index.Add(c, null);
    }

    long corpusChars = chunks.Sum(c => (long)c.Text.Length);
    _usage.RecordIndexing(articles.Count, chunks.Count, corpusChars, cacheHits, embeddedNow, embeddingCalls, embeddedChars);

    var mode = index.HasVectors ? $"vector ({embeddedNow} new, {cacheHits} cached)" : "lexical fallback (no API key)";
    _trace.Info($"Indexed {articles.Count} news articles into {chunks.Count} chunks (~{corpusChars / 4:N0} est. tokens) — {mode}.");
    return index;
  }

  public async Task<IReadOnlyList<RetrievedChunk>> SearchAsync(
      VectorIndex index,
      string query,
      IReadOnlyCollection<int>? teamIds = null,
      int topK = 4,
      CancellationToken ct = default)
  {
    float[]? qVec = null;
    bool embeddedQuery = false;
    if (_embedder is not null && index.HasVectors)
    {
      var qHash = Hash($"{_embeddingModel}\nq:{query}");
      if (_cache.TryGet(qHash, out var cachedVec))
      {
        qVec = cachedVec;
      }
      else
      {
        try
        {
          var res = await _embedder.GenerateAsync([query], cancellationToken: ct);
          qVec = res[0].Vector.ToArray();
          _cache.Set(qHash, qVec);
          embeddedQuery = true;
        }
        catch (Exception ex)
        {
          _trace.Warn($"Query embedding failed ({ex.Message}); falling back to lexical retrieval.");
        }
      }
    }

    var hits = index.Search(query, qVec, teamIds, topK);
    long retrievedChars = hits.Sum(h => (long)h.Chunk.Text.Length);
    _usage.RecordRagQuery(retrievedChars, embeddedQuery, query.Length);
    return hits;
  }

  private static string BuildArticleText(NewsArticle a)
  {
    var sb = new StringBuilder();
    sb.Append(a.Headline.Trim());
    if (!string.IsNullOrWhiteSpace(a.Description))
      sb.Append(". ").Append(a.Description.Trim());
    if (!string.IsNullOrWhiteSpace(a.Body))
    {
      var plain = Regex.Replace(a.Body, "<[^>]+>", " ");
      plain = Regex.Replace(plain, @"\s+", " ").Trim();
      if (plain.Length > 0) sb.Append('\n').Append(plain);
    }
    return sb.ToString();
  }

  private static List<string> ChunkText(string text, int maxLen, int overlap)
  {
    if (text.Length <= maxLen) return [text];
    var chunks = new List<string>();
    int pos = 0;
    while (pos < text.Length)
    {
      int len = Math.Min(maxLen, text.Length - pos);
      int end = pos + len;
      if (end < text.Length)
      {
        int breakAt = text.LastIndexOf(' ', end, Math.Min(120, len));
        if (breakAt > pos + maxLen / 2) end = breakAt;
      }
      chunks.Add(text[pos..end].Trim());
      if (end >= text.Length) break;
      pos = Math.Max(pos + 1, end - overlap);
    }
    return chunks;
  }

  private static string Hash(string s) =>
      Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s.Replace("\r\n", "\n"))))[..16];
}
