using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using EpgXmlAi.Leagues;
using EpgXmlAi.Llm;
using EpgXmlAi.Models;
using EpgXmlAi.Workflows;

namespace EpgXmlAi.Output;

public static class EpgPreviewWriter
{
  private sealed record PreviewProgramDto(
      string EventId,
      string ChannelNumber,
      string ChannelName,
      string ChannelLogo,
      string Accent,
      string Monogram,
      string Title,
      string SubTitle,
      string StartIso,
      string StopIso,
      int LengthMinutes,
      string Country,
      int StarRating,
      string GameLabel,
      string Venue,
      IReadOnlyList<string> Categories,
      string Tier,
      string ModelUsed,
      string BillingLabel,
      IReadOnlyList<string> ToolsUsed,
      int EditorIterations,
      string Reason,
      string RegularDesc,
      string AiDesc,
      string? MidDesc = null,
      string? MidModel = null,
      IReadOnlyList<string>? MidTools = null,
      int MidEditorIterations = 0,
      string? PremiumDesc = null,
      string? PremiumModel = null,
      IReadOnlyList<string>? PremiumTools = null,
      int PremiumEditorIterations = 0);

  private sealed record PreviewPayloadDto(
      string LeagueName,
      string GeneratedUtc,
      bool IsComparison,
      string BaselineLabel,
      string? MidLabel,
      string? PremiumLabel,
      string CostSummary,
      string RagSummary,
      IReadOnlyList<PreviewProgramDto> Channels);

  public static async Task<string> WriteRunPreviewAsync(
      ILeagueProfile league,
      IReadOnlyList<DescribedGame> games,
      RunMetricsSummary metrics,
      string previewPath,
      CancellationToken ct = default)
  {
    var items = new List<PreviewProgramDto>();
    int chNum = GetStartingChannelNumber(league.Key);

    foreach (var g in games.OrderBy(x => x.Game.StartUtc))
    {
      var meta = league.DeriveGameMeta(g.Game);
      var pair = league.DeriveProgrammePair(g.Game, meta, g.FinalDescription).ToList();
      var homeProg = pair.FirstOrDefault(p => p.ChannelId == g.Game.Home.ChannelId) ?? pair[0];
      var billing = g.Tier is DeskTier.Reuse or DeskTier.Template
          ? "0 tokens ($0.00)"
          : (g.UsedPaidKey ? "Paid ($25 prepaid)" : "Free ($0.00)");

      items.Add(new PreviewProgramDto(
          EventId: g.Game.EventId,
          ChannelNumber: (chNum++).ToString(),
          ChannelName: g.Game.Home.DisplayName,
          ChannelLogo: g.Game.Home.LogoUrl,
          Accent: PickAccent(g.Game.Home.DisplayName),
          Monogram: MakeMonogram(g.Game.Home.DisplayName),
          Title: homeProg.Title,
          SubTitle: homeProg.SubTitle ?? g.Game.MatchupLabel,
          StartIso: homeProg.StartUtc.ToString("O"),
          StopIso: homeProg.StopUtc.ToString("O"),
          LengthMinutes: homeProg.LengthMinutes,
          Country: homeProg.Country,
          StarRating: homeProg.StarRating,
          GameLabel: string.IsNullOrWhiteSpace(g.Game.GameLabel) ? league.DisplayName : g.Game.GameLabel,
          Venue: FormatVenue(g.Game),
          Categories: homeProg.Categories,
          Tier: g.FellBackToTemplate ? $"{g.Tier} (fallback)" : g.Tier.ToString(),
          ModelUsed: g.ModelUsed,
          BillingLabel: billing,
          ToolsUsed: g.ToolsUsed.Distinct().ToList(),
          EditorIterations: g.EditorIterations,
          Reason: g.Reason,
          RegularDesc: g.TemplateDescription,
          AiDesc: g.FinalDescription));
    }

    var costLine = metrics.ActualBilledUsd > 0
        ? $"Actual Billed: ${metrics.ActualBilledUsd:F5} (Paid) | PAYG Equiv: ${metrics.PaygEquivalentUsd:F5}"
        : $"Actual Billed: $0.00 (Free Tier) | PAYG Equiv: ${metrics.PaygEquivalentUsd:F5}";

    var ragLine = metrics.RagQueries > 0
        ? $"RAG: {metrics.ArticlesFetched} articles → {metrics.RagTokenReductionPercent:F1}% token reduction"
        : $"RAG: {metrics.ArticlesFetched} articles indexed | {metrics.MemoryHits} memory reuse hit(s)";

    var payload = new PreviewPayloadDto(
        LeagueName: league.DisplayName,
        GeneratedUtc: DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'"),
        IsComparison: false,
        BaselineLabel: "AI Enhanced (epgxml-ai)",
        MidLabel: null,
        PremiumLabel: null,
        CostSummary: costLine,
        RagSummary: ragLine,
        Channels: items);

    return await WriteHtmlAsync(payload, previewPath, ct);
  }

  public static async Task<string> WriteComparisonPreviewAsync(
      ILeagueProfile league,
      ModelComparisonResult r,
      string previewPath,
      CancellationToken ct = default)
  {
    var items = new List<PreviewProgramDto>();
    int chNum = GetStartingChannelNumber(league.Key);

    foreach (var p in r.Pairs)
    {
      var meta = league.DeriveGameMeta(p.Game);
      var pair = league.DeriveProgrammePair(p.Game, meta, p.PremiumResult.FinalDescription).ToList();
      var homeProg = pair.FirstOrDefault(x => x.ChannelId == p.Game.Home.ChannelId) ?? pair[0];

      items.Add(new PreviewProgramDto(
          EventId: p.Game.EventId,
          ChannelNumber: (chNum++).ToString(),
          ChannelName: p.Game.Home.DisplayName,
          ChannelLogo: p.Game.Home.LogoUrl,
          Accent: PickAccent(p.Game.Home.DisplayName),
          Monogram: MakeMonogram(p.Game.Home.DisplayName),
          Title: homeProg.Title,
          SubTitle: homeProg.SubTitle ?? p.Game.MatchupLabel,
          StartIso: homeProg.StartUtc.ToString("O"),
          StopIso: homeProg.StopUtc.ToString("O"),
          LengthMinutes: homeProg.LengthMinutes,
          Country: homeProg.Country,
          StarRating: homeProg.StarRating,
          GameLabel: string.IsNullOrWhiteSpace(p.Game.GameLabel) ? league.DisplayName : p.Game.GameLabel,
          Venue: FormatVenue(p.Game),
          Categories: homeProg.Categories,
          Tier: p.Tier.ToString(),
          ModelUsed: r.BaselineModel,
          BillingLabel: "Free ($0.00)",
          ToolsUsed: p.BaselineResult.ToolsUsed.Distinct().ToList(),
          EditorIterations: p.BaselineResult.EditorIterations,
          Reason: p.Reason,
          RegularDesc: p.TemplateDescription,
          AiDesc: p.BaselineResult.FinalDescription,
          MidDesc: p.MidResult?.FinalDescription,
          MidModel: r.MidModel,
          MidTools: p.MidResult?.ToolsUsed.Distinct().ToList(),
          MidEditorIterations: p.MidResult?.EditorIterations ?? 0,
          PremiumDesc: p.PremiumResult.FinalDescription,
          PremiumModel: r.PremiumModel,
          PremiumTools: p.PremiumResult.ToolsUsed.Distinct().ToList(),
          PremiumEditorIterations: p.PremiumResult.EditorIterations));
    }

    var costLine = r.MidMetrics is not null
        ? $"Free ({r.BaselineModel}): $0.00 | Mid ({r.MidModel}): ${r.MidMetrics.ActualBilledUsd:F5} | Flagship ({r.PremiumModel}): ${r.PremiumMetrics.ActualBilledUsd:F5} | Prepaid Left: ${r.PrepaidLedger.RemainingUsd:F4} / ${r.PrepaidLedger.PrepaidBudgetUsd:F2}"
        : $"No-AI: $0.00 | Free-AI: $0.00 | Paid-AI: ${r.PremiumMetrics.ActualBilledUsd:F5} | Prepaid Balance: ${r.PrepaidLedger.RemainingUsd:F4} / ${r.PrepaidLedger.PrepaidBudgetUsd:F2}";

    var payload = new PreviewPayloadDto(
        LeagueName: $"{r.LeagueName} — 3-Tier AI Comparison",
        GeneratedUtc: DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'"),
        IsComparison: true,
        BaselineLabel: $"Tier 1: Free ({r.BaselineModel})",
        MidLabel: r.MidModel is not null ? $"Tier 2: Mid ({r.MidModel})" : null,
        PremiumLabel: $"Tier 3: Flagship ({r.PremiumModel})",
        CostSummary: costLine,
        RagSummary: $"3-Tier Hybrid: ${r.HybridThreeTierUsd:F5}/run | 2-Tier Deep-only: ${r.HybridDeepOnlyUsd:F5}/run",
        Channels: items);

    return await WriteHtmlAsync(payload, previewPath, ct);
  }

  private static int GetStartingChannelNumber(string leagueKey) => leagueKey switch
  {
    "epl" => 1101,
    "laliga" => 1201,
    "seriea" => 1301,
    _ => 1001
  };

  private static async Task<string> WriteHtmlAsync(PreviewPayloadDto payload, string previewPath, CancellationToken ct)
  {
    var dir = Path.GetDirectoryName(previewPath);
    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

    var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
    {
      PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
      Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    });
    // Escape closing script tags inside JSON safely
    json = json.Replace("</", "<\\/");

    var html = HtmlTemplate.Replace("__EPG_DATA_JSON__", json);
    await File.WriteAllTextAsync(previewPath, html, Encoding.UTF8, ct);
    return previewPath;
  }

  private static string FormatVenue(GameEntry g)
  {
    if (string.IsNullOrWhiteSpace(g.VenueName)) return "";
    var loc = !string.IsNullOrWhiteSpace(g.VenueState)
        ? $"{g.VenueCity}, {g.VenueState}"
        : g.VenueCity;
    return string.IsNullOrWhiteSpace(loc) ? g.VenueName : $"{g.VenueName} · {loc}";
  }

  private static string MakeMonogram(string teamName)
  {
    var words = teamName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    if (words.Length == 1) return words[0][..Math.Min(3, words[0].Length)].ToUpperInvariant();
    if (words.Length == 2) return $"{words[0][0]}{words[1][..Math.Min(2, words[1].Length)]}".ToUpperInvariant();
    return string.Concat(words.Take(3).Select(w => char.ToUpperInvariant(w[0])));
  }

  private static string PickAccent(string teamName)
  {
    string[] palette = ["#2563eb", "#0891b2", "#7c3aed", "#059669", "#dc2626", "#d97706", "#4f46e5", "#0d9488"];
    int hash = 17;
    foreach (char c in teamName) hash = (hash * 31) + c;
    return palette[Math.Abs(hash) % palette.Length];
  }

  private const string HtmlTemplate = """
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1" />
<title>Better Guide Data — Virtual TV Guide (EPG Preview)</title>
<style>
  :root {
    --bg: #0b101b;
    --panel: #131b2c;
    --panel-2: #192338;
    --border: #26344f;
    --text: #eef3ff;
    --muted: #93a4c3;
    --accent: #38bdf8;
    --ai: #22c55e;
    --paid: #f59e0b;
    --live: #ef4444;
  }
  * { box-sizing: border-box; }
  body {
    margin: 0;
    font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, Inter, sans-serif;
    background: var(--bg);
    color: var(--text);
    line-height: 1.45;
  }
  .shell { max-width: 1240px; margin: 0 auto; padding: 20px 18px 40px; }
  .topbar {
    display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between;
    gap: 14px; padding: 16px 20px; background: var(--panel); border: 1px solid var(--border);
    border-radius: 14px; margin-bottom: 16px;
  }
  .brand h1 { margin: 0; font-size: 19px; letter-spacing: -0.01em; }
  .brand p { margin: 3px 0 0; font-size: 12.5px; color: var(--muted); }
  .toggle-group {
    display: inline-flex; flex-wrap: wrap; gap: 4px; padding: 4px;
    background: #0d1423; border: 1px solid var(--border); border-radius: 10px;
  }
  .toggle-btn {
    border: 0; background: transparent; color: var(--muted); font-size: 12.5px; font-weight: 600;
    padding: 7px 12px; border-radius: 7px; cursor: pointer; transition: all .15s ease;
  }
  .toggle-btn:hover { color: var(--text); }
  .toggle-btn.active-regular { background: #334155; color: #fff; }
  .toggle-btn.active-ai { background: #16a34a; color: #fff; }
  .toggle-btn.active-premium { background: #d97706; color: #fff; }
  .toggle-btn.active-split { background: #0284c7; color: #fff; }
  .metrics-bar {
    display: flex; flex-wrap: wrap; gap: 10px; justify-content: space-between; align-items: center;
    padding: 10px 16px; margin-bottom: 16px; border-radius: 10px;
    background: rgba(56,189,248,0.07); border: 1px solid rgba(56,189,248,0.22);
    font-size: 12.5px; color: #cbd5e1;
  }
  .layout { display: grid; grid-template-columns: minmax(0, 1.35fr) minmax(320px, 1fr); gap: 16px; align-items: start; }
  @media (max-width: 920px) { .layout { grid-template-columns: 1fr; } }
  .guide-card, .detail-card {
    background: var(--panel); border: 1px solid var(--border); border-radius: 14px; overflow: hidden;
  }
  .guide-header {
    display: grid; grid-template-columns: 175px 1fr; background: #0f172a;
    border-bottom: 1px solid var(--border); font-size: 12px; color: var(--muted); font-weight: 600;
  }
  .guide-header > div { padding: 10px 14px; }
  .time-ticks { display: flex; justify-content: space-between; border-left: 1px solid var(--border); }
  .channel-row {
    display: grid; grid-template-columns: 175px 1fr; border-bottom: 1px solid var(--border);
    cursor: pointer; transition: background .12s ease;
  }
  .channel-row:last-child { border-bottom: 0; }
  .channel-row:hover { background: rgba(255,255,255,0.03); }
  .channel-row.selected { background: rgba(56,189,248,0.10); }
  .ch-cell {
    display: flex; align-items: center; gap: 10px; padding: 12px 12px;
    border-right: 1px solid var(--border); min-width: 0;
  }
  .ch-num { font-family: ui-monospace, SFMono-Regular, monospace; font-size: 11.5px; color: var(--muted); }
  .ch-logo {
    width: 30px; height: 30px; border-radius: 50%; flex-shrink: 0;
    display: flex; align-items: center; justify-content: center;
    font-size: 10.5px; font-weight: 800; color: #fff; overflow: hidden;
  }
  .ch-logo img { width: 100%; height: 100%; object-fit: contain; background: #0f172a; padding: 2px; }
  .ch-logo img + span { display: none; }
  .ch-name { font-size: 12.5px; font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .prog-cell { padding: 10px 14px; min-width: 0; }
  .prog-tile {
    padding: 10px 12px; border-radius: 10px; background: var(--panel-2);
    border: 1px solid var(--border); border-left: 4px solid var(--accent);
  }
  .channel-row.selected .prog-tile { border-color: var(--accent); background: #1e2c47; }
  .prog-top { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; margin-bottom: 4px; }
  .prog-title { font-size: 13.5px; font-weight: 700; }
  .prog-time { font-size: 11.5px; color: var(--muted); margin-left: auto; }
  .prog-desc {
    margin: 4px 0 0; font-size: 12.5px; color: #d6e2f7;
    display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden;
  }
  .pill {
    display: inline-block; font-size: 10.5px; font-weight: 700; letter-spacing: 0.03em;
    padding: 2px 7px; border-radius: 999px; text-transform: uppercase;
  }
  .pill-live { background: rgba(239,68,68,0.18); color: #fca5a5; border: 1px solid rgba(239,68,68,0.4); }
  .pill-new { background: rgba(34,197,94,0.18); color: #86efac; border: 1px solid rgba(34,197,94,0.35); }
  .pill-hd { background: rgba(56,189,248,0.16); color: #7dd3fc; border: 1px solid rgba(56,189,248,0.35); }
  .pill-deep { background: rgba(34,197,94,0.2); color: #4ade80; }
  .pill-quick { background: rgba(59,130,246,0.22); color: #93c5fd; }
  .pill-reuse { background: rgba(6,182,212,0.22); color: #67e8f9; }
  .pill-template { background: rgba(148,163,184,0.2); color: #cbd5e1; }
  .pill-paid { background: rgba(245,158,11,0.2); color: #fcd34d; }
  .detail-card { position: sticky; top: 16px; }
  .detail-head {
    padding: 18px 20px; background: linear-gradient(135deg, #17233b 0%, #0f172a 100%);
    border-bottom: 1px solid var(--border);
  }
  .detail-channel { font-size: 12px; color: var(--accent); font-weight: 600; margin-bottom: 4px; }
  .detail-head h2 { margin: 0; font-size: 20px; }
  .detail-sub { margin: 4px 0 10px; font-size: 14px; color: #cbd5e1; font-style: italic; }
  .badges { display: flex; flex-wrap: wrap; gap: 6px; margin-bottom: 10px; }
  .meta-line { font-size: 12.5px; color: var(--muted); }
  .detail-body { padding: 18px 20px; display: flex; flex-direction: column; gap: 14px; }
  .desc-box {
    padding: 13px 15px; border-radius: 10px; border: 1px solid var(--border); background: #0f172a;
  }
  .desc-box.ai-box { border-color: rgba(34,197,94,0.45); background: rgba(34,197,94,0.06); }
  .desc-box.paid-box { border-color: rgba(245,158,11,0.5); background: rgba(245,158,11,0.07); }
  .desc-label {
    display: flex; justify-content: space-between; align-items: center; gap: 8px;
    font-size: 11.5px; font-weight: 700; text-transform: uppercase; letter-spacing: 0.04em;
    color: var(--muted); margin-bottom: 6px;
  }
  .desc-text { margin: 0; font-size: 14px; color: var(--text); }
  .prov-grid {
    display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 8px;
    padding-top: 12px; border-top: 1px solid var(--border); font-size: 12px;
  }
  .prov-item { background: #0f172a; border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px; }
  .prov-k { color: var(--muted); font-size: 11px; text-transform: uppercase; letter-spacing: 0.03em; }
  .prov-v { color: var(--text); font-weight: 600; margin-top: 2px; word-break: break-word; }
  .footer-meta { display: flex; justify-content: space-between; font-size: 12px; color: var(--muted); padding-top: 8px; border-top: 1px solid var(--border); }
</style>
</head>
<body>
<div class="shell">
  <div class="topbar">
    <div class="brand">
      <h1 id="pageTitle">Better Guide Data — Virtual TV Guide</h1>
      <p id="pageSub"></p>
    </div>
    <div class="toggle-group" id="modeControls"></div>
  </div>
  <div class="metrics-bar">
    <span id="costBar"></span>
    <span id="ragBar"></span>
  </div>
  <div class="layout">
    <div class="guide-card">
      <div class="guide-header">
        <div>Channel</div>
        <div class="time-ticks"><span>Upcoming Live Broadcast</span><span>Click any game to inspect</span></div>
      </div>
      <div id="channelList"></div>
    </div>
    <div class="detail-card" id="detailPanel"></div>
  </div>
</div>
<script>
const DATA = __EPG_DATA_JSON__;
let mode = DATA.isComparison ? 'split' : 'ai';
let selectedIndex = 0;

function esc(s) {
  return String(s ?? '').replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
}
function fmtTime(iso) {
  const d = new Date(iso);
  return d.toLocaleString(undefined, { weekday:'short', month:'short', day:'numeric', hour:'numeric', minute:'2-digit' });
}
function tierClass(tier) {
  const t = (tier || '').toLowerCase();
  if (t.startsWith('deep')) return 'pill-deep';
  if (t.startsWith('quick')) return 'pill-quick';
  if (t.startsWith('reuse')) return 'pill-reuse';
  return 'pill-template';
}
function renderControls() {
  const btns = [
    { id: 'regular', label: 'No-AI (Template)', cls: 'active-regular' },
    { id: 'ai', label: DATA.baselineLabel || 'Free-AI', cls: 'active-ai' }
  ];
  if (DATA.isComparison && DATA.midLabel) {
    btns.push({ id: 'mid', label: DATA.midLabel, cls: 'active-split' });
  }
  if (DATA.isComparison && DATA.premiumLabel) {
    btns.push({ id: 'premium', label: DATA.premiumLabel, cls: 'active-premium' });
  }
  btns.push({ id: 'split', label: 'Compare All', cls: 'active-split' });

  const host = document.getElementById('modeControls');
  host.innerHTML = btns.map(b =>
    `<button class="toggle-btn ${mode === b.id ? b.cls : ''}" data-mode="${b.id}">${esc(b.label)}</button>`
  ).join('');
  host.querySelectorAll('button').forEach(btn => btn.addEventListener('click', () => {
    mode = btn.dataset.mode;
    render();
  }));
}
function activeDesc(item) {
  if (mode === 'regular') return item.regularDesc;
  if (mode === 'mid' && item.midDesc) return item.midDesc;
  if (mode === 'premium' && item.premiumDesc) return item.premiumDesc;
  return item.aiDesc;
}
function renderList() {
  const host = document.getElementById('channelList');
  host.innerHTML = DATA.channels.map((ch, idx) => {
    const badge = mode === 'regular'
      ? `<span class="pill pill-template">No-AI</span>`
      : mode === 'mid' && ch.midModel
        ? `<span class="pill pill-quick">${esc(ch.midModel)}</span>`
        : mode === 'premium' && ch.premiumModel
          ? `<span class="pill pill-paid">${esc(ch.premiumModel)}</span>`
          : `<span class="pill ${tierClass(ch.tier)}">${esc(ch.tier)}</span>`;
    return `
      <div class="channel-row ${idx === selectedIndex ? 'selected' : ''}" data-idx="${idx}">
        <div class="ch-cell">
          <span class="ch-num">${esc(ch.channelNumber)}</span>
          <div class="ch-logo" style="background:${esc(ch.accent)}">
            ${ch.channelLogo ? `<img src="${esc(ch.channelLogo)}" alt="" onerror="this.remove();" />` : ''}
            <span>${esc(ch.monogram)}</span>
          </div>
          <div class="ch-name" title="${esc(ch.channelName)}">${esc(ch.channelName)}</div>
        </div>
        <div class="prog-cell">
          <div class="prog-tile">
            <div class="prog-top">
              <span class="pill pill-live">LIVE</span>
              <span class="prog-title">${esc(ch.subTitle)}</span>
              ${badge}
              <span class="prog-time">${esc(fmtTime(ch.startIso))}</span>
            </div>
            <p class="prog-desc">${esc(activeDesc(ch))}</p>
          </div>
        </div>
      </div>`;
  }).join('');
  host.querySelectorAll('.channel-row').forEach(row => row.addEventListener('click', () => {
    selectedIndex = Number(row.dataset.idx);
    render();
  }));
}
function renderDetail() {
  const item = DATA.channels[selectedIndex];
  const host = document.getElementById('detailPanel');
  if (!item) { host.innerHTML = '<div class="detail-body">No upcoming games in schedule window.</div>'; return; }

  const stars = '★'.repeat(item.starRating) + '☆'.repeat(Math.max(0, 5 - item.starRating));
  let descHtml = '';
  if (mode === 'split') {
    descHtml += `
      <div class="desc-box">
        <div class="desc-label"><span>No-AI · Standard Template</span><span>0 tokens · $0.00</span></div>
        <p class="desc-text">${esc(item.regularDesc)}</p>
      </div>
      <div class="desc-box ai-box">
        <div class="desc-label"><span>${esc(DATA.baselineLabel || 'Tier 1: Free')}</span><span class="pill ${tierClass(item.tier)}">$0.00</span></div>
        <p class="desc-text">${esc(item.aiDesc)}</p>
      </div>`;
    if (item.midDesc) {
      descHtml += `
        <div class="desc-box" style="border-color:rgba(56,189,248,0.5);background:rgba(56,189,248,0.07);">
          <div class="desc-label"><span>${esc(DATA.midLabel || 'Tier 2: Mid Paid')}</span><span class="pill pill-quick">${esc(item.midModel)}</span></div>
          <p class="desc-text">${esc(item.midDesc)}</p>
        </div>`;
    }
    if (item.premiumDesc) {
      descHtml += `
        <div class="desc-box paid-box">
          <div class="desc-label"><span>${esc(DATA.premiumLabel || 'Tier 3: Flagship Paid')}</span><span class="pill pill-paid">${esc(item.premiumModel)}</span></div>
          <p class="desc-text">${esc(item.premiumDesc)}</p>
        </div>`;
    }
  } else if (mode === 'regular') {
    descHtml = `
      <div class="desc-box">
        <div class="desc-label"><span>No-AI · Standard Template</span><span>$0.00</span></div>
        <p class="desc-text">${esc(item.regularDesc)}</p>
      </div>`;
  } else if (mode === 'mid' && item.midDesc) {
    descHtml = `
      <div class="desc-box" style="border-color:rgba(56,189,248,0.5);background:rgba(56,189,248,0.07);">
        <div class="desc-label"><span>Tier 2 · Mid Paid (${esc(item.midModel)})</span><span class="pill pill-quick">Paid Key</span></div>
        <p class="desc-text">${esc(item.midDesc)}</p>
      </div>`;
  } else if (mode === 'premium' && item.premiumDesc) {
    descHtml = `
      <div class="desc-box paid-box">
        <div class="desc-label"><span>Tier 3 · Flagship Paid (${esc(item.premiumModel)})</span><span class="pill pill-paid">Paid Key</span></div>
        <p class="desc-text">${esc(item.premiumDesc)}</p>
      </div>`;
  } else {
    descHtml = `
      <div class="desc-box ai-box">
        <div class="desc-label"><span>Tier 1 · Fast Free</span><span class="pill ${tierClass(item.tier)}">${esc(item.tier)}</span></div>
        <p class="desc-text">${esc(item.aiDesc)}</p>
      </div>`;
  }

  const activeModel = mode === 'regular'
    ? 'None (Template · 0 tokens)'
    : mode === 'mid' && item.midModel
      ? `${item.midModel} · Mid Paid`
      : mode === 'premium' && item.premiumModel
        ? `${item.premiumModel} · Flagship Paid`
        : `${item.modelUsed} · ${item.billingLabel}`;
  const activeToolsList = mode === 'regular'
    ? ['Deterministic ESPN scoreboard template']
    : mode === 'mid' && item.midTools && item.midTools.length
      ? item.midTools
      : mode === 'premium' && item.premiumTools && item.premiumTools.length
        ? item.premiumTools
        : item.toolsUsed;
  const activeIters = mode === 'mid'
    ? item.midEditorIterations
    : mode === 'premium'
      ? item.premiumEditorIterations
      : item.editorIterations;
  const toolsStr = activeToolsList && activeToolsList.length ? activeToolsList.join(', ') : 'None (deterministic)';
  const reviewStr = mode === 'regular'
    ? 'Deterministic XMLTV template'
    : activeIters > 0
      ? `Editor approved (${activeIters} iter)`
      : 'Deterministic / Cache';

  host.innerHTML = `
    <div class="detail-head">
      <div class="detail-channel">CH ${esc(item.channelNumber)} · ${esc(item.channelName)}</div>
      <h2>${esc(item.title)}</h2>
      <div class="detail-sub">${esc(item.subTitle)}</div>
      <div class="badges">
        <span class="pill pill-live">LIVE</span>
        <span class="pill pill-new">NEW</span>
        <span class="pill pill-hd">HDTV · 16:9</span>
        <span class="pill pill-template">${esc(item.gameLabel)}</span>
      </div>
      <div class="meta-line">${esc(fmtTime(item.startIso))} · ${item.lengthMinutes} min${item.venue ? ' · ' + esc(item.venue) : ''}</div>
    </div>
    <div class="detail-body">
      ${descHtml}
      <div class="prov-grid">
        <div class="prov-item"><div class="prov-k">Agent Desk Tier</div><div class="prov-v">${mode==='regular'?'TemplateDesk':esc(item.tier)}</div></div>
        <div class="prov-item"><div class="prov-k">Model &amp; Billing</div><div class="prov-v">${esc(activeModel)}</div></div>
        <div class="prov-item"><div class="prov-k">Tools / Grounding</div><div class="prov-v">${esc(toolsStr)}</div></div>
        <div class="prov-item"><div class="prov-k">Validation</div><div class="prov-v">${esc(reviewStr)}</div></div>
      </div>
      <div class="footer-meta">
        <span>Country: ${esc(item.Country || item.country)} · English</span>
        <span>${stars} (${item.starRating}/5)</span>
      </div>
    </div>`;
}
function render() {
  document.getElementById('pageTitle').textContent = `Better Guide Data — ${DATA.leagueName} Virtual TV Guide`;
  document.getElementById('pageSub').textContent = `Generated ${DATA.generatedUtc} · Toggle between standard template guide data and AI-enhanced descriptions`;
  document.getElementById('costBar').textContent = DATA.costSummary;
  document.getElementById('ragBar').textContent = DATA.ragSummary;
  renderControls();
  renderList();
  renderDetail();
}
render();
</script>
</body>
</html>
""";
}
