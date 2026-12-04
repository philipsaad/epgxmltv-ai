# Model Comparison Report — Premier League: `gemini-3.5-flash-lite` (Free) vs. `gemini-4-hydrogen` (Mid Paid) vs. `gemini-4-neon` (Flagship Paid)

- **Generated (UTC):** 2026-12-04 00:51:51 UTC
- **Slate Tested:** 10 total game(s) — **3 AI-enriched game(s)** compared apples-to-apples on the exact same schedule, RAG corpus, and Producer assignments
- **Tier 1 — Fast Free (`gemini-3.5-flash-lite`):** Actual billed **$0.00** *(2026 ref: $0.30/1M in, $2.50/1M out)*
- **Tier 2 — Mid Paid (`gemini-4-hydrogen`):** Actual billed **$0.06597** *(2026 rate: $1.50/1M in, $7.50/1M out)*
- **Tier 3 — Flagship Paid (`gemini-4-neon`):** Actual billed **$0.11378** *(2026 rate: $3.00/1M in, $15.00/1M out)*
- **Prepaid Credit Balance:** **$1.67254 / $25.00 spent** (**$23.32746 remaining** across 10 paid run(s))

## Side-by-Side EPG Copy Comparison

| Matchup | Desk | No-AI Template | Tier 1: Free (`gemini-3.5-flash-lite`) | Tier 2: Mid Paid (`gemini-4-hydrogen`) | Tier 3: Flagship Paid (`gemini-4-neon`) |
| :--- | :--- | :--- | :--- | :--- | :--- |
| Liverpool @ Chelsea | Deep | Premier League. Liverpool (7-4-2) visit Chelsea (6-1-6) at Stamford Bridge in London. | Title implications hang in the balance as Chelsea hosts Liverpool at Stamford Bridge for a marquee clash. Chelsea relies on goal leader Morgan Rogers to overcome a formidable Liverpool side anchored by goal leader Alexander Isak. | Xabi Alonso's Chelsea hosts Liverpool at Stamford Bridge with extra intrigue after Liverpool chose Andoni Iraola over Alonso. Alexander Isak fuels Liverpool's title push against Cole Palmer and Morgan Rogers following Chelsea's dramatic comeback win. | Chelsea boss Xabi Alonso faces the Liverpool side that passed him over as Alexander Isak and the title-chasing visitors storm Stamford Bridge. Fresh off late 2-1 wins, Morgan Rogers and Chelsea look to derail Iraola's Premier League push. |
| Coventry City @ Manchester United | Quick | Premier League. Coventry City (5-0-8) visit Manchester United (1-5-7) at Old Trafford in Manchester. | Coventry City travels to Old Trafford looking to pull off a stunning upset against Manchester United. | Coventry City visits Old Trafford aiming to pull off an upset against a struggling Manchester United side. Following three straight Premier League defeats, Mauricio Pochettino's squad looks to end its worst start in 105 years. | Coventry City aims for a Premier League upset at Old Trafford against a reeling Manchester United side. Coming off a third straight league defeat, Mauricio Pochettino's squad looks to rebound from the club's worst start in 105 years. |
| Manchester City @ Brentford | Quick | Premier League. Manchester City (8-2-3) visit Brentford (5-6-2) at Gtech Community Stadium in Brentford. | Brentford hosts Manchester City at the Gtech Community Stadium in a high-stakes English Premier League showdown. | Manchester City visits Gtech Community Stadium for a critical Premier League clash with Brentford. Fresh off Dango Ouattara's late equalizer to hold Arsenal, Brentford aims to slow down the visitors as the gap at the top shrinks. | Manchester City visits the Gtech Community Stadium to take on Brentford in a critical Premier League test. Fresh off Dango Ouattara's late equalizer in a 1-1 draw with leaders Arsenal, Brentford looks to frustrate City on home turf. |

## Cost, Tokens & Latency Breakdown

| Configuration | Billing | Calls | Prompt Tok | Output+Think Tok | Total Tok | Time | Actual Billed | Runs / $25 |
| :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: | :--- |
| **Shared Triage** (`Producer` on `gemini-3.5-flash-lite`) | Free | 4 | 6,078 | 776 | 6,854 | — | **$0.00000** | Unlimited |
| **Tier 1: Fast Free** (`gemini-3.5-flash-lite` all desks) | Free | 7 | 6,624 | 324 | 6,948 | 40.7s | **$0.00000** | Unlimited |
| **Tier 2: Mid Paid** (`gemini-4-hydrogen` all desks) | Paid | 6 | 7,522 | 7,291 | 14,813 | 35.6s | **$0.06597** | ~378 runs |
| **Tier 3: Flagship Paid** (`gemini-4-neon` all desks) | Paid | 5 | 4,785 | 6,628 | 11,413 | 60.4s | **$0.11378** | ~219 runs |
| **3-Tier Hybrid** (Free Triage + `gemini-4-hydrogen` Quick + `gemini-4-neon` Deep) | Free + Paid | — | — | — | — | — | **$0.09389** | ~266 runs *(17.5% cheaper than all-Flagship)* |
| **2-Tier Hybrid** (Free Triage/Quick + `gemini-4-neon` Deep only) | Free + Paid | — | — | — | — | — | **$0.06851** | ~364 runs *(39.8% cheaper than all-Flagship)* |

## Per-Agent Token Breakdown

| Tier | Agent | Model | Billing | Calls | Prompt | Output+Think | Total | Actual Billed |
| :--- | :--- | :--- | :--- | ---: | ---: | ---: | ---: | ---: |
| Tier 1 (Free) | Researcher | `gemini-3.5-flash-lite` | Free | 4 | 4,911 | 246 | 5,157 | $0.00000 |
| Tier 1 (Free) | DeepWriter | `gemini-3.5-flash-lite` | Free | 1 | 501 | 39 | 540 | $0.00000 |
| Tier 1 (Free) | QuickWriter | `gemini-3.5-flash-lite` | Free | 2 | 1,212 | 39 | 1,251 | $0.00000 |
| Tier 2 (Mid Paid) | Researcher | `gemini-4-hydrogen` | Paid | 3 | 5,555 | 1,556 | 7,111 | $0.02000 |
| Tier 2 (Mid Paid) | DeepWriter | `gemini-4-hydrogen` | Paid | 1 | 699 | 2,605 | 3,304 | $0.02059 |
| Tier 2 (Mid Paid) | QuickWriter | `gemini-4-hydrogen` | Paid | 2 | 1,268 | 3,130 | 4,398 | $0.02538 |
| Tier 3 (Flagship) | Researcher | `gemini-4-neon` | Paid | 2 | 2,830 | 1,838 | 4,668 | $0.03606 |
| Tier 3 (Flagship) | DeepWriter | `gemini-4-neon` | Paid | 1 | 687 | 2,026 | 2,713 | $0.03245 |
| Tier 3 (Flagship) | QuickWriter | `gemini-4-neon` | Paid | 2 | 1,268 | 2,764 | 4,032 | $0.04526 |
