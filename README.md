# Better Guide Data (`epgxmltv-ai`)

**Better Guide Data** is a personal, code-first C# (.NET 11) AI newsroom that upgrades boring sports TV guide listings (NBA, Premier League, La Liga & Serie A) into verified, broadcast-ready previews. It uses **Microsoft Agent Framework**, **Google Gemini**, **RAG** over live public ESPN news, and **long-term JSON memory**—running at **\$0.00 on the Free Key** (`--free-only` or Free key only) and auto-escalating top games to Paid Gemini 4 models under a hard **\$25.00** cutoff when `GEMINI_PAID_API_KEY` is configured.

> **Start Here (Docs):**
> - [1–2 Page Project Documentation](docs/PROJECT-DOC.md) *(Playbook submission: problem, criteria, architecture, prompt excerpt, cost controls, tests & concepts)*
> - [**Interactive HTML Slide Deck (Open in Browser)**](https://htmlpreview.github.io/?https://raw.githubusercontent.com/philipsaad/epgxmltv-ai/refs/heads/main/docs/presentation.html) · [HTML Source](docs/presentation.html) · [Markdown Slides](docs/PRESENTATION.md)
> - [**Interactive Virtual TV Guide (Open in Browser)**](https://htmlpreview.github.io/?https://raw.githubusercontent.com/philipsaad/epgxmltv-ai/refs/heads/main/docs/virtual-epg-demo.html) · [HTML Source](docs/virtual-epg-demo.html) *(toggle No-AI vs. all 3 AI tiers — Free, Mid Paid & Flagship Paid)*
> - [Technical Architecture & Full CLI Reference](docs/ARCHITECTURE.md)

---

## Just Want the Guide Data? (Dispatcharr, Plex, Jellyfin, IPTV)

You don't need to build or run anything to use the TV guide—GitHub Actions automatically rebuilds and publishes fresh XMLTV files daily at 06:00 UTC (top 2 marquee games on Paid `gemini-4-neon`, all remaining games on Free `gemini-3.5-flash-lite`, and unchanged games from Saved Memory at \$0.00). Copy and paste any of these URLs directly into **Dispatcharr**, **Plex**, **Jellyfin**, **Threadfin**, or your IPTV player:

**NBA**
- XML: `https://raw.githubusercontent.com/philipsaad/epgxmltv-ai/main/output/nba.xml`
- Compressed (`.xml.gz`, recommended): `https://raw.githubusercontent.com/philipsaad/epgxmltv-ai/main/output/nba.xml.gz`

**Premier League (EPL)**
- XML: `https://raw.githubusercontent.com/philipsaad/epgxmltv-ai/main/output/epl.xml`
- Compressed (`.xml.gz`, recommended): `https://raw.githubusercontent.com/philipsaad/epgxmltv-ai/main/output/epl.xml.gz`

**La Liga**
- XML: `https://raw.githubusercontent.com/philipsaad/epgxmltv-ai/main/output/laliga.xml`
- Compressed (`.xml.gz`, recommended): `https://raw.githubusercontent.com/philipsaad/epgxmltv-ai/main/output/laliga.xml.gz`

**Serie A**
- XML: `https://raw.githubusercontent.com/philipsaad/epgxmltv-ai/main/output/seriea.xml`
- Compressed (`.xml.gz`, recommended): `https://raw.githubusercontent.com/philipsaad/epgxmltv-ai/main/output/seriea.xml.gz`

---

## Before & After (Live Runs)

| League | Matchup | Tier | Regular Guide (No AI) | AI-Enhanced Guide (`epgxml-ai`) |
| :--- | :--- | :--- | :--- | :--- |
| **NBA** | San Antonio Spurs @ Dallas Mavericks | Tier 3 Flagship (`gemini-4-neon`) | NBA Cup - Quarterfinals. San Antonio Spurs (18-5) visit Dallas Mavericks (12-9) at American Airlines Center in Dallas, TX. | Victor Wembanyama and the West-leading San Antonio Spurs clash with Cooper Flagg and the Dallas Mavericks in a high-stakes NBA Cup Quarterfinals rivalry showdown. With Dereck Lively II out, Dallas looks to snap a two-game skid on home court. |
| **NBA** | Philadelphia 76ers @ Atlanta Hawks | Strong / Deep | NBA Cup - Quarterfinals. Philadelphia 76ers (18-5) visit Atlanta Hawks (13-8) at State Farm Arena in Atlanta, GA. | Top-seeded Philadelphia 76ers travel to face the Atlanta Hawks in a high-stakes NBA Cup knockout clash as Tyrese Maxey and Jalen Johnson battle for advancement. |
| **EPL** | Liverpool @ Chelsea | Tier 3 Flagship (`gemini-4-neon`) | Premier League. Liverpool (7-4-2) visit Chelsea (6-1-6) at Stamford Bridge in London. | Third-place Liverpool visit Stamford Bridge looking to strengthen their title credentials against a resurgent Chelsea side led by playmaker Cole Palmer. |
| **EPL** | Arsenal @ Tottenham Hotspur | Fast Free | Premier League. Arsenal (9-3-1) visit Tottenham Hotspur (5-4-4) at Tottenham Hotspur Stadium in London. | Arsenal look to bounce back from a string of draws as they travel to face Tottenham Hotspur in a fiery Premier League North London Derby. |

---

## Quick Start (3 Commands)

**Prerequisites:** [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) and a free [Google AI Studio](https://aistudio.google.com/apikey) key in `.env` (`GEMINI_API_KEY=...`; optional second paid project key `GEMINI_PAID_API_KEY=...` for Gemini 4 comparisons).

```powershell
# 1. Run a fresh NBA guide at $0.00 (Free Tier)
dotnet run --project src/EpgXmlAi -- --league nba --days-ahead 2 --deep-max 1 --quick-max 2 --free-only --ignore-cache

# 2. Re-run immediately to see Saved Memory reuse (0 AI calls, ~1s)
dotnet run --project src/EpgXmlAi -- --league nba --days-ahead 2 --deep-max 1 --quick-max 2 --free-only

# 3. Optional: Compare all 3 AI tiers side by side (Free 3.5 Lite vs. Mid G4 Hydrogen vs. Flagship G4 Neon)
dotnet run --project src/EpgXmlAi -- --league nba --days-ahead 2 --deep-max 1 --quick-max 2 --compare
```

---

## Tech Stack & Core Concepts

| Layer | Choice | Plain-English Role |
| :--- | :--- | :--- |
| **Language** | C# (.NET 11) | Strong typing, single fast binary, zero Python environment setup |
| **Agent Framework** | Microsoft Agent Framework | Playbook-recommended C# framework for agent workflows, tools, and review loops |
| **AI Models** | Google Gemini (`gemini-3.5-flash-lite` Free · `gemini-4-hydrogen` Mid Paid · `gemini-4-neon` Flagship Paid · `gemini-embedding-001`) | **\$0.00 on Free Key**; auto-escalates to Mid (\$0.049 / 3-game test) & Flagship (\$0.138 / 3-game test) when Paid Key is configured (hard \$25 cutoff) |
| **Data, RAG & Memory** | Live Public ESPN APIs · Local Vector RAG · Local JSON Memory | Retrieves 3 relevant news paragraphs instead of a whole newspaper (**98.5% fewer tokens**) and reuses saved descriptions across runs (**0 tokens**) |

**Quick Glossary:**
- **Token:** ~¾ of a word—how AI models measure text size and cost.
- **RAG (Retrieval-Augmented Generation):** Looking up only the 3 most relevant news snippets instead of pasting 100+ full articles into the prompt.
- **Model Tiering:** Using a 3-tier AI cost ladder—**Saved Memory / Template (\$0)** → **Tier 1 Fast Free (\$0)** → **Tier 2 Mid Paid (\$0.049 / 3-game test)** → **Tier 3 Flagship Paid (\$0.138 / 3-game test)**.
- **Memory:** Short-term memory keeps tool turns coherent during one run; long-term JSON files remember descriptions, news vectors, and paid spend across runs.

**3 Files You Actually Need to Read:** [`Program.cs`](src/EpgXmlAi/Program.cs) (CLI entry), [`NewsroomWorkflow.cs`](src/EpgXmlAi/Workflow/NewsroomWorkflow.cs) (6-step workflow), and [`AgentFactory.cs`](src/EpgXmlAi/Agents/AgentFactory.cs) (prompts & quality review loop). See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the full CLI options table and Mermaid graph.
