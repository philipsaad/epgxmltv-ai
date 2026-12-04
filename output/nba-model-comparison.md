# Model Comparison Report — NBA: `gemini-3.5-flash-lite` (Free) vs. `gemini-4-hydrogen` (Mid Paid) vs. `gemini-4-neon` (Flagship Paid)

- **Generated (UTC):** 2026-12-04 00:49:09 UTC
- **Slate Tested:** 10 total game(s) — **3 AI-enriched game(s)** compared apples-to-apples on the exact same schedule, RAG corpus, and Producer assignments
- **Tier 1 — Fast Free (`gemini-3.5-flash-lite`):** Actual billed **$0.00** *(2026 ref: $0.30/1M in, $2.50/1M out)*
- **Tier 2 — Mid Paid (`gemini-4-hydrogen`):** Actual billed **$0.04888** *(2026 rate: $1.50/1M in, $7.50/1M out)*
- **Tier 3 — Flagship Paid (`gemini-4-neon`):** Actual billed **$0.13815** *(2026 rate: $3.00/1M in, $15.00/1M out)*
- **Prepaid Credit Balance:** **$1.67254 / $25.00 spent** (**$23.32746 remaining** across 10 paid run(s))

## Side-by-Side EPG Copy Comparison

| Matchup | Desk | No-AI Template | Tier 1: Free (`gemini-3.5-flash-lite`) | Tier 2: Mid Paid (`gemini-4-hydrogen`) | Tier 3: Flagship Paid (`gemini-4-neon`) |
| :--- | :--- | :--- | :--- | :--- | :--- |
| Philadelphia 76ers @ Atlanta Hawks | Deep | NBA Cup - Quarterfinals. Philadelphia 76ers (18-5) visit Atlanta Hawks (13-8) at State Farm Arena in Atlanta, GA. | Led by Joel Embiid and Tyrese Maxey, the Philadelphia 76ers travel to State Farm Arena to clash with the Atlanta Hawks in a high-stakes Eastern Conference showdown. | Joel Embiid returns to join Tyrese Maxey as the Eastern Conference-leading Philadelphia 76ers visit Jalen Johnson and the Atlanta Hawks in the NBA Cup Quarterfinals. Philadelphia looks to extend its winning streak while Atlanta aims to snap a two-game skid. | Joel Embiid and Tyrese Maxey lead the first-place Philadelphia 76ers into an explosive Eastern Conference NBA Cup Quarterfinals clash against the Atlanta Hawks. All-around standout Jalen Johnson aims to halt a two-game skid at State Farm Arena. |
| San Antonio Spurs @ Dallas Mavericks | Quick | NBA Cup - Quarterfinals. San Antonio Spurs (18-5) visit Dallas Mavericks (12-9) at American Airlines Center in Dallas, TX. | An elite Texas rivalry clash takes center stage as the San Antonio Spurs visit the Dallas Mavericks for an intense NBA Cup quarterfinal showdown. | Wembanyama and the Western Conference-leading San Antonio Spurs visit Doncic and the Dallas Mavericks in an NBA Cup quarterfinal clash. The 18-5 Spurs face their 12-9 Texas rivals at American Airlines Center. | Wembanyama and the Western Conference-leading San Antonio Spurs visit Doncic and the Dallas Mavericks in an elite Texas rivalry clash. The NBA Cup Quarterfinals matchup pits the 18-5 Spurs against the 12-9 Mavericks at American Airlines Center. |
| Boston Celtics @ Detroit Pistons | Quick | NBA Cup - Quarterfinals. Boston Celtics (14-8) visit Detroit Pistons (14-7) at Little Caesars Arena in Detroit, MI. | The defending champion Boston Celtics hit the road to test their mettle against the Detroit Pistons in an NBA Cup quarterfinal showdown. | The defending champion Boston Celtics hit the road to test their mettle against the Detroit Pistons in the NBA Cup Quarterfinals. Both squads enter this Little Caesars Arena showdown with 14 wins. | The defending champion Boston Celtics hit the road to test their mettle against the Detroit Pistons in the NBA Cup Quarterfinals at Little Caesars Arena. Both 14-win squads clash for a spot in the next round. |

## Cost, Tokens & Latency Breakdown

| Configuration | Billing | Calls | Prompt Tok | Output+Think Tok | Total Tok | Time | Actual Billed | Runs / $25 |
| :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: | :--- |
| **Shared Triage** (`Producer` on `gemini-3.5-flash-lite`) | Free | 3 | 4,483 | 783 | 5,266 | — | **$0.00000** | Unlimited |
| **Tier 1: Fast Free** (`gemini-3.5-flash-lite` all desks) | Free | 5 | 4,098 | 458 | 4,556 | 27.7s | **$0.00000** | Unlimited |
| **Tier 2: Mid Paid** (`gemini-4-hydrogen` all desks) | Paid | 5 | 4,583 | 5,601 | 10,184 | 28.1s | **$0.04888** | ~511 runs |
| **Tier 3: Flagship Paid** (`gemini-4-neon` all desks) | Paid | 5 | 4,654 | 8,279 | 12,933 | 72.1s | **$0.13815** | ~180 runs |
| **3-Tier Hybrid** (Free Triage + `gemini-4-hydrogen` Quick + `gemini-4-neon` Deep) | Free + Paid | — | — | — | — | — | **$0.11017** | ~226 runs *(20.3% cheaper than all-Flagship)* |
| **2-Tier Hybrid** (Free Triage/Quick + `gemini-4-neon` Deep only) | Free + Paid | — | — | — | — | — | **$0.08390** | ~297 runs *(39.3% cheaper than all-Flagship)* |

## Per-Agent Token Breakdown

| Tier | Agent | Model | Billing | Calls | Prompt | Output+Think | Total | Actual Billed |
| :--- | :--- | :--- | :--- | ---: | ---: | ---: | ---: | ---: |
| Tier 1 (Free) | Researcher | `gemini-3.5-flash-lite` | Free | 2 | 2,410 | 370 | 2,780 | $0.00000 |
| Tier 1 (Free) | DeepWriter | `gemini-3.5-flash-lite` | Free | 1 | 633 | 37 | 670 | $0.00000 |
| Tier 1 (Free) | QuickWriter | `gemini-3.5-flash-lite` | Free | 2 | 1,055 | 51 | 1,106 | $0.00000 |
| Tier 2 (Mid Paid) | Researcher | `gemini-4-hydrogen` | Paid | 2 | 2,768 | 1,609 | 4,377 | $0.01622 |
| Tier 2 (Mid Paid) | DeepWriter | `gemini-4-hydrogen` | Paid | 1 | 719 | 709 | 1,428 | $0.00640 |
| Tier 2 (Mid Paid) | QuickWriter | `gemini-4-hydrogen` | Paid | 2 | 1,096 | 3,283 | 4,379 | $0.02627 |
| Tier 3 (Flagship) | Researcher | `gemini-4-neon` | Paid | 2 | 2,848 | 2,281 | 5,129 | $0.04276 |
| Tier 3 (Flagship) | DeepWriter | `gemini-4-neon` | Paid | 1 | 710 | 2,601 | 3,311 | $0.04115 |
| Tier 3 (Flagship) | QuickWriter | `gemini-4-neon` | Paid | 2 | 1,096 | 3,397 | 4,493 | $0.05424 |
