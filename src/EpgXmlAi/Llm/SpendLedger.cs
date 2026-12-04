using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace EpgXmlAi.Llm;

public sealed record LedgerSnapshot(
    double PrepaidBudgetUsd,
    double CumulativePaidUsd,
    int PaidRunsRecorded)
{
  public double RemainingUsd => Math.Max(0.0, PrepaidBudgetUsd - CumulativePaidUsd);
  public bool IsBudgetExhausted => RemainingUsd <= 0.02;
}

public sealed class SpendLedger
{
  private readonly SemaphoreSlim _ioGate = new(1, 1);
  private readonly string _path;
  private readonly double _prepaidBudgetUsd;

  public SpendLedger(string path = "cache/spend-ledger.json", double prepaidBudgetUsd = 25.00)
  {
    _path = path;
    _prepaidBudgetUsd = prepaidBudgetUsd;
  }

  public async Task<LedgerSnapshot> LoadSnapshotAsync(CancellationToken ct = default)
  {
    await _ioGate.WaitAsync(ct);
    try
    {
      var root = await LoadRootAsync(ct);
      double cumulative = (double?)root["cumulativePaidUsd"] ?? 0.0;
      int runs = root["entries"] is JsonArray arr ? arr.Count : 0;
      return new LedgerSnapshot(_prepaidBudgetUsd, cumulative, runs);
    }
    finally
    {
      _ioGate.Release();
    }
  }

  public async Task<LedgerSnapshot> RecordRunAsync(
      string league,
      string mode,
      string modelsSummary,
      int paidCalls,
      long paidTokens,
      double paidUsd,
      CancellationToken ct = default)
  {
    await _ioGate.WaitAsync(ct);
    try
    {
      var root = await LoadRootAsync(ct);
      double cumulative = (double?)root["cumulativePaidUsd"] ?? 0.0;
      var entries = root["entries"] as JsonArray ?? [];

      if (paidCalls > 0 || paidUsd > 0)
      {
        cumulative += paidUsd;
        entries.Add(new JsonObject
        {
          ["utc"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
          ["league"] = league,
          ["mode"] = mode,
          ["models"] = modelsSummary,
          ["paidCalls"] = paidCalls,
          ["paidTokens"] = paidTokens,
          ["paidUsd"] = Math.Round(paidUsd, 6)
        });

        root["prepaidBudgetUsd"] = _prepaidBudgetUsd;
        root["cumulativePaidUsd"] = Math.Round(cumulative, 6);
        root["entries"] = entries;

        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var json = root.ToJsonString(new JsonSerializerOptions
        {
          WriteIndented = true,
          Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        await File.WriteAllTextAsync(_path, json + "\n", ct);
      }

      return new LedgerSnapshot(_prepaidBudgetUsd, cumulative, entries.Count);
    }
    finally
    {
      _ioGate.Release();
    }
  }

  private async Task<JsonObject> LoadRootAsync(CancellationToken ct)
  {
    if (!File.Exists(_path))
    {
      return new JsonObject
      {
        ["prepaidBudgetUsd"] = _prepaidBudgetUsd,
        ["cumulativePaidUsd"] = 0.0,
        ["entries"] = new JsonArray()
      };
    }

    try
    {
      var text = await File.ReadAllTextAsync(_path, ct);
      return JsonNode.Parse(text) as JsonObject ?? new JsonObject();
    }
    catch
    {
      return new JsonObject
      {
        ["prepaidBudgetUsd"] = _prepaidBudgetUsd,
        ["cumulativePaidUsd"] = 0.0,
        ["entries"] = new JsonArray()
      };
    }
  }
}
