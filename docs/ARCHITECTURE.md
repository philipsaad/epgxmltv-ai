# Better Guide Data (`epgxmltv-ai`) — Architecture & CLI Reference

`epgxmltv-ai` (project `src/EpgXmlAi`) is an agentic sports EPG generator built as a multi-agent workflow with **Microsoft Agent Framework (`Microsoft.Agents.AI` + `Microsoft.Agents.AI.Workflows`)**, **Google Gemini (`Google.GenAI`)**, and a **RAG pipeline** over live ESPN news.

> **3 Core Files to Read First:** `src/EpgXmlAi/Program.cs`, `src/EpgXmlAi/Workflow/NewsroomWorkflow.cs`, and `src/EpgXmlAi/Agents/AgentFactory.cs`.

## Unified Cost Ladder (Zero-Cost + 3 AI Tiers)

| Audience Tier Name | Workflow Desk | Model Used | Billing |
| :--- | :--- | :--- | :--- |
| **Saved Memory / Template** | `ReuseDesk` / `TemplateDesk` | None *(0 tokens)* | **\$0.00** |
| **Tier 1: Fast Free Model** | `Orchestrator` *(+ default fallback)* | `gemini-3.5-flash-lite` *(+ `gemini-embedding-001`)* | **\$0.00** (`GEMINI_API_KEY`) |
| **Tier 2: Mid Paid Model** | `QuickDesk` | `gemini-4-hydrogen` *(auto-falls back to Free)* | **Paid** (\$0.049 / 3-game test, `GEMINI_PAID_API_KEY`) |
| **Tier 3: Flagship Paid Model** | `DeepDesk` | `gemini-4-neon` *(auto-falls back to Free)* | **Paid** (\$0.138 / 3-game test, `GEMINI_PAID_API_KEY`) |

## Command Line Options

| Option | Description | Default |
| :--- | :--- | :--- |
| `--league <nba\|epl>` | League to generate | `nba` |
| `--days-ahead <n>` | Days ahead to include | `3` |
| `--days-back <n>` | Days back to include | `0` |
| `--deep-max <n>` | Max games routed to `DeepDesk` | `2` |
| `--quick-max <n>` | Max games routed to `QuickDesk` | `6` |
| `--model <id>` | Tier 1 Triage / Free-tier model (`Producer`, embeddings) | `gemini-3.5-flash-lite` *(Free)* / `gemini-4-hydrogen` *(`--use-paid`)* |
| `--quick-model <id>` | Tier 2 Mid `QuickDesk` model (auto-uses `GEMINI_PAID_API_KEY`; falls back to `--model`) | `gemini-4-hydrogen` *(when paid key set)* |
| `--deep-model <id>` | Tier 3 Flagship `DeepDesk` model (auto-uses `GEMINI_PAID_API_KEY`; falls back to `--model`) | `gemini-4-neon` *(when paid key set)* |
| `--compare` | 3-tier benchmark: Free (`gemini-3.5-flash-lite`) vs. Mid (`gemini-4-hydrogen`) vs. Flagship (`gemini-4-neon`) | *(off)* |
| `--compare-mid <id>` | Override Tier 2 Mid Paid model used in `--compare` | `gemini-4-hydrogen` |
| `--compare-model <id>` | Override Tier 3 Flagship Paid model used in `--compare` | `gemini-4-neon` |
| `--free-only` | Ignore `GEMINI_PAID_API_KEY` and run strictly `$0.00` Free Tier everywhere | *(off)* |
| `--use-paid` | Use `GEMINI_PAID_API_KEY` for all calls (`gemini-4-hydrogen` Fast + `gemini-4-neon` Deep) | *(off)* |
| `--budget-usd <amount>` | Prepaid credit allotment tracked in `cache/spend-ledger.json` | `25.00` |
| `--delay-ms <n>` | Minimum delay between Free-tier calls (ms) | `2500` |
| `--output <path>` | Override XMLTV output path | *(per-league default)* |
| `--desc-cache <path>` | Override description cache path | *(per-league default)* |
| `--schedule-url <url>` | Override ESPN scoreboard URL | *(ESPN Scoreboard API)* |
| `--no-ai` | Deterministic template-only mode | *(off)* |
| `--ignore-cache` | Bypass cached descriptions | *(off)* |
| `--visualize` | Print the Mermaid workflow graph and exit | *(off)* |

## Workflow Graph

Generated directly from code via `WorkflowVisualizer.ToMermaidString(workflow)` (`--visualize`):

```mermaid
flowchart TD
  Ingest["Ingest (Start)"]
  Index["Index"]
  Orchestrator["Orchestrator"]
  DeepDesk["DeepDesk"]
  QuickDesk["QuickDesk"]
  ReuseDesk["ReuseDesk"]
  TemplateDesk["TemplateDesk"]
  Assembler["Assembler"]
  Ingest --> Index
  Index --> Orchestrator
  Orchestrator -. Tier=Deep .-> DeepDesk
  Orchestrator -. Tier=Quick .-> QuickDesk
  Orchestrator -. Tier=Reuse .-> ReuseDesk
  Orchestrator -. Tier=Template .-> TemplateDesk
  Orchestrator -. PlanSummary .-> Assembler
  DeepDesk --> Assembler
  QuickDesk --> Assembler
  ReuseDesk --> Assembler
  TemplateDesk --> Assembler
```

## Key Agentic Patterns Demonstrated

1. **Hybrid Deterministic Shell + Agentic Core**
   - Schedule times, channel IDs, star ratings, budgets, and XMLTV formatting stay deterministic (`Ingest`, `Assembler`).
   - Editorial triage, research, drafting, and revision are handled by specialist LLM agents with typed tool calls.
2. **Orchestrator + Policy Guard (`OrchestratorExecutor`)**
   - Pre-guard checks SHA-256 description fingerprints (long-term memory hits route to `ReuseDesk` with 0 tokens) and `--no-ai` mode.
   - The **Producer** agent (`ChatClientAgent`) inspects the slate via `get_slate`, `get_budget`, `get_game_signals`, and `search_news`, then routes each game via `assign_tier`.
   - Post-guard enforces hard budget caps (`--deep-max`, `--quick-max`) and assigns any missed game.
3. **Both RAG Patterns Side by Side**
   - **Indexing (`Index`):** fetches league + per-team news from ESPN, chunks articles (~800 chars with overlap), embeds with `gemini-embedding-001` (capped at 80 new embeddings/run and cached in `cache/rag-embeddings.json`), and retrieves with cosine similarity + team-tag boost + recency decay (with lexical fallback if no API key).
   - **Agentic RAG (`Producer`, `Researcher`):** agents decide *when* and *what* to query via the `search_news` tool.
   - **Automatic RAG (`QuickWriter`):** uses Microsoft Agent Framework's `TextSearchProvider` (`SearchTime = BeforeAIInvoke`) to automatically inject retrieved news before generation while suppressing raw URL citations.
4. **Specialist Handoff + Reflection Loop (`DeepDeskExecutor`)**
   - **Researcher** calls `search_news`, `get_game_summary` (injuries, leaders, odds), `get_roster`, and `get_standings` to build a verified brief (<180 words).
   - **DeepWriter** is wrapped in a **`LoopAgent`** with a `DelegateLoopEvaluator` (**Editor**) that checks length, exact team names, raw URLs, tip-off times, promo filler, and roster-verified player mentions—feeding rejection reasons back for up to 3 iterations.
5. **Dual-Key 3-Tier Model Routing, Token Telemetry & Prepaid Budget Ledger**
   - **Zero-cost + 3-AI-tier compute routing:** 0-token `ReuseDesk` / `TemplateDesk` → Tier 1 Free (`--model`, `gemini-3.5-flash-lite` on Free `GEMINI_API_KEY`) for `Producer` triage & embeddings → Tier 2 Mid Paid (`--quick-model`, auto-defaulting to `gemini-4-hydrogen` on `GEMINI_PAID_API_KEY`, 65% cheaper & 2.6× faster on NBA than Neon) for `QuickDesk` → Tier 3 Flagship Paid (`--deep-model`, auto-defaulting to `gemini-4-neon` on `GEMINI_PAID_API_KEY`) for `DeepDesk`, with automatic fallback to Free `--model` on 503/429/404.
   - **Side-by-Side 3-Tier Comparison (`ModelComparisonRunner`):** `--compare` locks identical Producer triage assignments and RAG index, then benchmarks Tier 1 Free (`gemini-3.5-flash-lite`), Tier 2 Mid Paid (`gemini-4-hydrogen`), and Tier 3 Flagship Paid (`gemini-4-neon`) on copy quality, latency, tokens, and 3-Tier / 2-Tier hybrid savings (`output/<league>-model-comparison.md` + 5-tab `output/<league>-comparison-epg.html`).
   - **`UsageTracker` + `SpendLedger`:** captures exact per-agent prompt/output+thinking tokens and Free vs. Paid billing, applies 2026 Gemini pricing, computes RAG token reduction %, tracks cumulative paid spend in `cache/spend-ledger.json`, and enforces both pre-flight and mid-run hard `$25.00` cutoffs (auto-downgrading Paid calls to Free).
   - **Model-aware `MaxOutputTokens` caps:** tight caps (200–2048 tokens) for Flash-Lite and reasoning-safe headroom (4096 tokens) for Gemini 4 / Pro models so internal reasoning tokens never truncate short EPG copy.
6. **Safety, Middleware & Graceful Degradation**
   - **Prompt-injection guardrails** instruct every agent to treat external ESPN text strictly as untrusted factual data.
   - `ThrottlingChatClient : DelegatingChatClient` enforces shared rate pacing and retries transient 429/5xx errors; `EspnClient` retries transient HTTP failures; `ResearchTools` returns structured `TOOL_ERROR` responses instead of crashing.
   - Every LLM desk falls back cleanly to the deterministic template if Gemini is unavailable or validation retries exhaust.

## File Map (`src/EpgXmlAi/`)

| Path | Responsibility |
| :--- | :--- |
| `Workflow/NewsroomWorkflow.cs` & `ModelComparisonRunner.cs` | `WorkflowBuilder` graph, shared `newsroom` state scope, executors (`Ingest`..`Assembler`), and Free vs. Paid `--compare-model` benchmark |
| `Agents/AgentFactory.cs` | `Producer`, `Researcher`, `DeepWriter`+`Editor` (`LoopAgent`), `QuickWriter` (`TextSearchProvider`) |
| `Agents/DescriptionValidator.cs` | Deterministic output validation (length, teams, URLs, filler, roster check) & `DescriptionCache` |
| `Tools/ProducerTools.cs` & `ResearchTools.cs` | Typed `AIFunction` tools for triage, RAG, game summaries, rosters, and standings |
| `Rag/NewsIndexer.cs`, `VectorIndex.cs`, `EmbeddingCache.cs` | Chunking, Gemini embeddings, persistent hash cache, cosine + team-boost + recency retrieval |
| `Llm/GeminiFactory.cs`, `ThrottlingChatClient.cs`, `UsageTracker.cs`, `SpendLedger.cs` | Dual Free/Paid key routing, Fast/Deep tiering, shared pacing, retries, 2026 pricing, and $25.00 prepaid spend ledger |
| `Espn/EspnClient.cs` & `Leagues/*.cs` | Unified NBA & EPL models, scoreboard, news, summaries, rosters, standings |
| `Infrastructure/Trace.cs` & `Output/{XmltvWriter,ReportWriter,ComparisonReportWriter}.cs` | `Spectre.Console` live trace/summary/comparison tables, XMLTV `.xml`/`.gz` writer, Markdown reports |

## Example Commands

```powershell
# Print the live Mermaid workflow graph from WorkflowVisualizer
dotnet run --project src/EpgXmlAi -- --visualize

# Strictly $0.00 Free Key run (ignores GEMINI_PAID_API_KEY)
dotnet run --project src/EpgXmlAi -- --league nba --days-ahead 2 --deep-max 1 --quick-max 2 --free-only --ignore-cache

# Re-run immediately to show ReuseDesk long-term memory hits (0 AI calls, $0.00)
dotnet run --project src/EpgXmlAi -- --league nba --days-ahead 2 --deep-max 1 --quick-max 2 --free-only

# EPL Free Key run
dotnet run --project src/EpgXmlAi -- --league epl --days-ahead 5 --deep-max 1 --quick-max 2 --free-only --ignore-cache

# 3-Tier Hybrid run (Free 3.5 Lite Triage + Paid G4 Hydrogen QuickDesk + Paid G4 Neon DeepDesk)
dotnet run --project src/EpgXmlAi -- --league nba --days-ahead 2 --deep-max 1 --quick-max 2 --ignore-cache

# Apples-to-apples 3-tier comparison (Free 3.5 Lite vs. Mid G4 Hydrogen vs. Flagship G4 Neon)
dotnet run --project src/EpgXmlAi -- --league nba --days-ahead 2 --deep-max 1 --quick-max 2 --compare

# All-Paid Gemini 4 run (gemini-4-hydrogen Fast + gemini-4-neon Deep)
dotnet run --project src/EpgXmlAi -- --league nba --days-ahead 2 --deep-max 1 --quick-max 2 --use-paid --ignore-cache

# Deterministic offline / zero-API fallback mode
dotnet run --project src/EpgXmlAi -- --league nba --no-ai
```
