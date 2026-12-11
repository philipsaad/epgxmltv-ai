using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EpgXmlAi.Models;

namespace EpgXmlAi.Agents;

public sealed record ValidationResult(bool IsValid, string CleanedText, IReadOnlyList<string> Issues);

public static class DescriptionValidator
{
  public const int MinLength = 50;
  public const int MaxLength = 320;

  public static string Sanitize(string? raw)
  {
    if (string.IsNullOrWhiteSpace(raw)) return "";
    var text = Regex.Replace(raw, @"</?[a-zA-Z][^>]*>", " ");
    text = Regex.Replace(text, @"&lt;/?desc&gt;", " ", RegexOptions.IgnoreCase);
    text = Regex.Replace(text, @"\s+", " ").Trim().Trim('"', '`', '*', '\u201C', '\u201D').Trim();
    return text;
  }

  public static ValidationResult Validate(
      string? raw,
      GameEntry game,
      IReadOnlySet<string>? verifiedPeople = null)
  {
    var text = Sanitize(raw);
    var issues = new List<string>();

    if (text.Length < MinLength)
      issues.Add($"Too short ({text.Length} chars; minimum is {MinLength}).");
    if (text.Length > MaxLength)
      issues.Add($"Too long ({text.Length} chars; maximum is {MaxLength} characters). Tighten to 1-2 punchy sentences.");

    if (!ContainsTeamName(text, game.Home.DisplayName))
      issues.Add($"Missing exact full home team name '{game.Home.DisplayName}'.");
    if (!ContainsTeamName(text, game.Away.DisplayName))
      issues.Add($"Missing exact full away team name '{game.Away.DisplayName}'.");

    if (Regex.IsMatch(text, @"\b(tune in|don't miss|watch live|catch the action)\b", RegexOptions.IgnoreCase))
      issues.Add("Remove generic TV promo filler like 'Tune in' or 'Don't miss'.");

    if (Regex.IsMatch(text, @"\b\d{1,2}:\d{2}\s*(AM|PM|ET|PT|GMT|UTC)\b", RegexOptions.IgnoreCase))
      issues.Add("Remove tip-off/kick-off times from the description.");

    if (Regex.IsMatch(text, @"(https?://|www\.)", RegexOptions.IgnoreCase) || Regex.IsMatch(text, @"\[[^\]]+\]\([^\)]+\)"))
      issues.Add("Remove raw URLs, links, or markdown citations from the TV description.");

    if (verifiedPeople is { Count: > 0 })
    {
      // Light check: if the model wrote "Player Name (unverified)" or named someone clearly not on either roster?
      // We do a conservative check on two-word capitalized phrases that aren't team/venue/league words.
      // To avoid false positives on cities/arenas/awards, we only flag if the text explicitly mentions a
      // "star <First> <Last>" / "led by <First> <Last>" pattern whose name isn't in verifiedPeople.
      foreach (Match m in Regex.Matches(text, @"\b(?:led by|stars?|guard|forward|center|striker|midfielder|winger|keeper|coach|manager)\s+([A-Z][a-z]+\s+[A-Z][a-zA-Z'-]+)\b|\b([A-Z][a-z]+\s+[A-Z][a-zA-Z'-]+)\s+(?:and the|leads?|paces?|faces?)\b"))
      {
        var candidate = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        bool isTeamOrVenue =
            game.Home.DisplayName.Contains(candidate, StringComparison.OrdinalIgnoreCase)
            || game.Away.DisplayName.Contains(candidate, StringComparison.OrdinalIgnoreCase)
            || game.VenueName.Contains(candidate, StringComparison.OrdinalIgnoreCase);
        if (!isTeamOrVenue && !verifiedPeople.Any(p => p.Contains(candidate, StringComparison.OrdinalIgnoreCase)))
        {
          issues.Add($"Person '{candidate}' was not verified on either team's fetched roster. Only name players confirmed by get_roster/get_game_summary, or refer to the team instead.");
        }
      }
    }

    return new ValidationResult(issues.Count == 0, text, issues);
  }

  public static string ComputeFingerprint(
      string leagueKey,
      string model,
      string factSheet,
      IReadOnlyList<string> topNewsIds)
  {
    var input = $"v2\n{leagueKey}\n{model}\n{factSheet}\nnews:{string.Join(",", topNewsIds)}";
    return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input.Replace("\r\n", "\n"))))[..16];
  }

  private static bool ContainsTeamName(string text, string teamName) =>
      text.Contains(teamName, StringComparison.OrdinalIgnoreCase)
      || CultureInfo.InvariantCulture.CompareInfo.IndexOf(
          text,
          teamName,
          CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}

public sealed class DescriptionCache
{
  private readonly string _path;
  private JsonObject _entries = new();

  public DescriptionCache(string path) => _path = path;

  public async Task LoadAsync(CancellationToken ct = default)
  {
    if (!File.Exists(_path)) return;
    try
    {
      var text = await File.ReadAllTextAsync(_path, ct);
      _entries = JsonNode.Parse(text) as JsonObject ?? new JsonObject();
    }
    catch
    {
      _entries = new JsonObject();
    }
  }

  public bool TryGet(string eventId, string fingerprint, out string description)
  {
    description = "";
    if (_entries[eventId] is JsonObject hit
        && (string?)hit["fingerprint"] == fingerprint
        && (string?)hit["desc"] is { Length: > 0 } cached)
    {
      description = DescriptionValidator.Sanitize(cached);
      return description.Length > 0;
    }
    return false;
  }

  public void Set(string eventId, string fingerprint, string model, DeskTier tier, string desc)
  {
    _entries[eventId] = new JsonObject
    {
      ["fingerprint"] = fingerprint,
      ["model"] = model,
      ["tier"] = tier.ToString(),
      ["generatedUtc"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
      ["desc"] = desc
    };
  }

  public int EntryCount => _entries.Count;

  public async Task<int> SaveForActiveEventsAsync(IEnumerable<string> activeEventIds, CancellationToken ct = default)
  {
    var active = new HashSet<string>(activeEventIds, StringComparer.Ordinal);
    var cutoff = DateTimeOffset.UtcNow.AddDays(-14);
    var pruned = new JsonObject();
    foreach (var kvp in _entries)
    {
      if (kvp.Value is not JsonObject obj) continue;
      bool isRecent = DateTimeOffset.TryParse((string?)obj["generatedUtc"], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var genUtc)
          && genUtc >= cutoff;
      if (active.Contains(kvp.Key) || isRecent)
        pruned[kvp.Key] = obj.DeepClone();
    }

    var dir = Path.GetDirectoryName(_path);
    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    var json = pruned.ToJsonString(new JsonSerializerOptions
    {
      WriteIndented = true,
      Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    });
    await File.WriteAllTextAsync(_path, json + "\n", ct);
    return pruned.Count;
  }
}
