# Engine: Smart heuristic (card counter)

**Class:** `CruceChaos.Core.Players.AI.SmartHeuristic.SmartHeuristicController`
**Memory:** high (card counter — consults ALL cards played this round via
`ITrickContext.History`; see section D and `smart-heuristic-partA-design.md`)
**Status:** implemented — matches this doc

## Measured performance

To be filled from the Part C benchmark (section "Part C: the benchmark harness"
below). Same format as [greedy-heuristic.md](greedy-heuristic.md): one row per
seat role, win counts, average points, over a **fixed 50-seed set** (matching
greedy's 50 seeds so the two tables are directly comparable), with the 120-point
checksum verified on every run. Each row is **per single round** (not per match):
like greedy's table, the counts total 50 per seat role, and the opening leader is
**fixed per role** (seat 0 leads for the "first player (lead)" row, seat 1 for the
"second player" row) by driving `RoundEngine` with the matching
`startingBidderSeat` — see Part C. The two seat orders (50 seeds × 2 orders = 100
rounds) cover the structural opener advantage flagged in the greedy doc. The
benchmark runs Smart against the **greedy** engine and against the **first-legal
baseline**.

**Deciding quantity:** a row's "wins"/"ties" and "avg pts" are computed from
`ScoringUnit.CapturedPoints` — **trick card points only, marriage bonuses
excluded** — which is exactly the quantity the 120-point checksum sums (card
points total 120 every round; marriages are a separate `MarriagePoints` bonus
that would break the checksum if included). A role **wins** a round when its
seat's `CapturedPoints` strictly exceeds the opponent's, **ties** when equal.
"avg pts" is the summed `CapturedPoints` for that role divided by 50.

### vs. the greedy heuristic (50 seeds)

| Smart seat          | Smart wins | Greedy wins | Ties | Smart avg pts | Greedy avg pts |
| ------------------- | ---------- | ----------- | ---- | ------------- | -------------- |
| Second player       | 32         | 15          | 3    | 65            | 55             |
| First player (lead) | 33         | 16          | 1    | 68            | 52             |

### vs. the first-legal baseline (50 seeds)

| Smart seat          | Smart wins | Baseline wins | Ties | Smart avg pts | Baseline avg pts |
| ------------------- | ---------- | ------------- | ---- | ------------- | ---------------- |
| Second player       | 40         | 10            | 0    | 83            | 37               |
| First player (lead) | 40         | 10            | 0    | 82            | 38               |

> Produced by `dotnet run --project PlayConsole -- --benchmark s g` and
> `--benchmark s f` (default `--mode 1v1`, 50 seeds, must-raise off), with the
> F bidding constants at their spec defaults (`TrumpLengthValue = 18`,
> `GuardedHonorPercent = 85`, `SafetyMargin = 1`, `MarriageTrumpValue = 40`,
> `MarriageSideValue = 20`, non-trump marriage 50% discount) — **no retuning was
> needed**. Smart beats greedy convincingly as both leader (33–16) and
> non-leader (32–15), averaging more points in each role, and dominates the
> baseline at least as hard as greedy does (40–10 in both roles, vs greedy's
> 30–19 / 40–10). The 120-point checksum held across all 100 rounds in each
> matchup.

> Target: beat greedy convincingly as both leader and non-leader, and dominate
> the baseline at least as hard as greedy does. The checksum must hold across
> all runs.

## Goal

"Stronger than greedy, still heuristic." The same no-lookahead, no-probability
philosophy as the greedy engine, but with **memory**: the engine consults every
card played this round (the high-memory card-counter tier the README sanctions)
to make three decisions greedy gets wrong — it under-bids, it leads weakly from
a winning position, and it cashes off-suit honours while opponents still hold
trump. It must keep `DeclareTrump` and `ChooseDraftCard` at least as good as
greedy. No randomness: fully deterministic for a given seed.

This engine is the "high-memory card counter" tier named in the AI README. It
reuses greedy's follow-play skeleton ("win cheapest that wins, else dump
lowest-points, keep trump") and bidding scaffold, refined where memory clearly
helps.

## Vocabulary (so the rules are unambiguous)

Inherits greedy's vocabulary (**strength** A>10>4>3>2>9; **points**
A=11,10=10,4=4,3=3,2=2,9=0; **winning card so far**) and adds:

- **History** — every card played this round in completed tricks, with who
  played it, from `ITrickContext.History.PlayedCards` (Part A). Public info.
  History contains **completed tricks only**; it does NOT include the
  in-progress trick (those plays live in `ITrickContext.Plays`).
- **Seen (of a suit)** — a card that has appeared: it is in the AI's own hand
  OR in History. The deck is fixed (24 cards, 6 ranks × 4 suits), so for any
  suit the AI can enumerate which of its 6 ranks are seen.
- **Outstanding (of a suit)** — a card of that suit **not yet played** (not in
  History). By this definition *outstanding INCLUDES the AI's own unplayed
  cards.* The cards that an **opponent could still hold** are the outstanding
  cards the AI does not itself hold — written `oppUnseen` below. The word
  "outstanding" is used only in this sense throughout; the "opponents might
  hold" quantity is always named explicitly, never called "outstanding".
- **Boss card** — a card the AI holds that is the highest card of its suit not
  yet played — i.e. no higher card of that suit is outstanding (every higher
  rank of that suit is either in the AI's own hand already or in History). A
  boss is a *guaranteed* trick winner only if it also cannot be ruffed — see
  "unruffable".
- **Unruffable** — a non-trump boss is unruffable when **no trump is
  outstanding that an opponent could hold** — i.e. every trump is either in the
  AI's own hand or in History (`oppTrump == 0`, below), so no opponent can
  trump it. A trump boss is always unruffable (nothing outstanding beats the top
  trump).
- **Trump counting (the numbers feature 3 uses).** Let:
  - `trumpInDeck = 6` (6 ranks of the trump suit; fixed deck).
  - `selfTrump` = trumps currently in the AI's own hand.
  - `seenTrump` = trumps already played. **Which plays count depends on the
    decision point:**
    - **When leading (`context.IsEmpty`)** — pulling (H) and boss leads (B) —
      `seenTrump = trumps in History`. The in-progress trick is empty at lead
      time, so History is the whole played set.
    - **When following** — the dead-suit tie-break (A.3) — the current trick
      already holds the opponents' plays, which live in `context.Plays`, **not**
      in History (History is completed tricks only). So
      `seenTrump = (trumps in History) + (trumps in context.Plays)`. Folding in
      `context.Plays` is required or `seenTrump` undercounts by up to
      (players − 1) and `oppTrump` is overstated.
  - `oppTrump = trumpInDeck − selfTrump − seenTrump` = the maximum number of
    trumps an opponent could still hold. In honest counting `oppTrump ≥ 0`
    always; a negative value is a counting bug (treat as an assertion failure).
- **Trump control** — **evaluated only when leading** (`context.IsEmpty`; feature
  3 acts only in H, which is a leading-time decision, so `context.Plays` is empty
  and `seenTrump` = History). The AI has trump control ⇔
  **`selfTrump > oppTrump`** AND its **highest trump outranks every trump an
  opponent could hold**. Spell the second clause as a concrete strength test:
  let `maxOppTrumpStrength` = the maximum **strength** over the trump ranks whose
  card is in **neither own hand nor History** (i.e. `oppUnseen ∩ trump`), or
  **−∞ if that set is empty**; the clause is
  `myHighestTrump.Strength > maxOppTrumpStrength`. When `oppTrump == 0` the set
  is empty, so `maxOppTrumpStrength = −∞` and the clause is trivially true. This
  is the agreed definition for feature 3: hold more than half of the trumps still
  in play *and* hold the top one.
- **Opponents void of trump** — `oppTrump == 0`: every trump is accounted for in
  the AI's hand or History, so no opponent holds any. Evaluated **at lead time,
  before the AI plays its lead** (History excludes the in-progress trick), so a
  trump the AI is about to lead still counts in `selfTrump`, not in `seenTrump`.
  Pulling is worthwhile only while `oppTrump > 0`.

> Counting note: all of the above are computed per suit from the fixed deck
> minus History, plus the AI's own hand. This is honest — History and own hand
> are both public to the AI; no opponent hand or pile order is consulted.

## A. When FOLLOWING (a card has already been led)

Start from greedy's section A and refine with memory:

1. **Can I win?** Same as greedy A.1 (a legal move that becomes the winning card
   so far; `legalMoves` already respects follow/trump obligations).

2. **If I CAN win — win cheaply (greedy's pick, unchanged):**
   - Rule (identical to greedy A.2): play the **lowest-strength** card that still
     wins, tie-break lowest **points**, then determinism rule (E).
   - **No memory refinement here.** The card counter does NOT know how many seats
     are still to act after the AI or whether they can follow/trump — those are
     not inputs to `ChooseCard` — so it cannot soundly decide that "a lower card
     already locks the trick". This engine keeps the "no lookahead" claim honest:
     the choice of winner is exactly greedy's cheapest winner. (Because greedy
     already picks the single cheapest winner, there is nothing for memory to
     improve while following; the improvement is concentrated in leading, B/H.)

3. **If I CANNOT win — dump, memory-aware:**
   - Base rule (greedy A.3): lowest **points**, then non-trump before trump,
     then lowest strength.
   - **Memory refinement (tie-break only; gated on `DrawPileCount == 0`):** the
     refinement below applies **only once `DrawPileCount == 0`**, the same
     fixed-universe gate as B/H/D. While the pile still has cards the outstanding
     universe is not fixed (unseen cards sit in the pile), so "beaten by an
     outstanding card" and `oppTrump` are unreliable and the AI could shed a card
     it would otherwise draw support for; during the draw phase A.3 falls back to
     **plain greedy dump ordering** with no memory refinement. When
     `DrawPileCount == 0` and several legal dumps are equal on greedy's ordering
     (same points, same trump/non-trump class, same strength), prefer to discard
     from a **dead suit**, defined concretely as: a **non-trump** suit where
     *every* card the AI holds in it is lower-strength than some card of that
     suit still outstanding (a card of that suit in neither own hand nor
     History), AND trump is still outstanding (`oppTrump > 0`, using the
     **following-time** `seenTrump = History + context.Plays` from Vocabulary, so
     the AI cannot otherwise force that suit through). Cards in a dead suit can
     never win, so they are the safest to shed; this keeps cards that are or may
     become boss. This only reorders *equally-ranked* greedy dumps — it never
     overrides greedy's "lowest points first, non-trump before trump, keep trump"
     ordering.

## B. When LEADING (I choose the suit) — lead from strength

Leading gains the two new behaviours. The draw-phase gate is unchanged from
greedy: while `DrawPileCount > 0` the hand refills and the outstanding-card
universe is not fixed, so card-counting leads are **disabled** and B.1 (greedy
draw-phase banking) applies. The smart leads below apply only once
`DrawPileCount == 0`.

> Fixed-universe invariant the count depends on: once `DrawPileCount == 0` no
> further draw occurs (`RoundEngine.DrawFromPile` / `GameManager.DrawFromPile`
> both no-op when the pile is empty or the mode is not `DrawPilePerTrick`), so
> the 24-card universe is frozen and `own hand ∪ History ∪ oppUnseen` partitions
> it exactly. All boss / trump-control reasoning below relies on this; a future
> mode that let cards be drawn after the pile emptied would invalidate it and
> the gate would need revisiting.

The opening lead is still forced to trump by the legality pipeline
(`LeadTrumpOnOpeningRule`); the rules below pick among whatever `legalMoves`
provides, exactly as in greedy.

Decision order when leading with `DrawPileCount == 0`:

1. **Pull trumps if in control (section H takes priority).** If the AI holds
   trump control and opponents are not yet void of trump (`oppTrump > 0`), lead a
   high trump to strip them — see H. This comes first because an off-suit boss led
   too early can be ruffed by a trump the AI could have pulled.

2. **Lead a guaranteed winner (boss).** Otherwise, if the AI holds an
   **unruffable boss** (section "Vocabulary": a card it holds that is the highest
   of its suit not yet played, and that is either trump or faces no outstanding
   trump an opponent could hold), lead it: it takes the trick and keeps the lead.
   Among several unruffable bosses, lead the one that banks the most **points**
   first. Tie-break, in order:
   1. the suit with the most **follow-up winners**, defined concretely as: the
      count of *other* cards the AI holds in that same suit that are *themselves*
      currently unruffable bosses (i.e. after removing the card being led, the
      next-highest card the AI holds in the suit is still the highest of its suit
      not yet played and still unruffable). More follow-up winners means leading
      that suit keeps the lead longer.
   2. if still tied, determinism rule E (lowest strength, then lowest points).

   A trump boss is only cashed here if trump-pulling (H) is already complete, so
   pulling is never skipped to grab a trump trick.

3. **Fall back to greedy leads.** If neither applies, use greedy B.2 (cheap
   probe: lowest-points non-trump, tie-break lowest strength) — conserve trump
   and high cards. Greedy B.4 (all-trump fallback) is unchanged.

4. **Never lead trump except to pull (H) or when forced** (all-trump B.4, or the
   forced opening). Leading trump outside trump-pulling bleeds control, same
   caution as greedy.

## C. Trump handling (cross-cutting)

Inherits greedy C (trump is "high value to keep"; the dump tie-break and leads
avoid spending trump) with one addition: **when the AI has trump control
(section H), trump is spent deliberately** to pull opponents' trump. This is the
one sanctioned case of leading trump, and it is self-limiting (it stops when
opponents are void, `oppTrump == 0`, section H.3).

## D. Memory usage (high — card counter)

- This engine consults **all** completed tricks this round via
  `ITrickContext.History` (Part A plumbing;
  see `smart-heuristic-partA-design.md`).
- From History ∪ own hand it derives, per suit, which cards are **outstanding**
  (not yet played), which it holds are **boss** (highest of their suit not yet
  played), whether a non-trump boss is **unruffable** (`oppTrump == 0`), and the
  **trump-control** state (`selfTrump > oppTrump` + `myHighestTrump.Strength >
  maxOppTrumpStrength`, per Vocabulary — evaluated only when leading).
  `seenTrump` folds in `context.Plays` when following (A.3) and is History-only
  when leading (B/H); see the Vocabulary trump-counting note.
- It consults **nothing hidden**: never opponents' current hands, never the
  draw-pile contents or order. The count is of cards that have actually appeared
  (History) plus its own hand — all public to this AI.
- On **trick one** History is empty, so every trump is outstanding and
  `oppTrump = 6 − selfTrump > 0` for any realistic hand: therefore **no
  non-trump card is unruffable on trick one** (an opponent could always trump
  it). The only unruffable boss possible on trick one is the AI's highest trump,
  and only when the AI also has trump control (`selfTrump > oppTrump` AND it
  holds the top trump). Otherwise the engine degrades gracefully to greedy-like
  leads when the count yields nothing actionable. (The opening lead is in any
  case forced to trump by `LeadTrumpOnOpeningRule`, so a non-trump trick-one lead
  cannot arise.)

## E. Determinism / tie-breaking

- Same as greedy E: where two cards are equally good by all rules above, pick
  **lowest-strength then lowest-points** deterministically. No randomness.
- All memory-derived predicates (outstanding sets, boss, trump control) are pure
  functions of (own hand, History, trump), so identical inputs always yield the
  identical choice — games remain reproducible for a given seed, and the
  benchmark is stable.

## F. Bidding — fix the under-bidding

Same frame as greedy F (score the hand as if the longest suit were trump, map
score → highest S whose `33×S` is cleared, else pass; respect `MinLegalBid` /
`MaxBid`). Honest: **no peeking** at other hands or History (bidding happens
before any card is played). Changes from greedy, all toward bidding closer to
what the hand can actually make:

1. **Count marriages into hand strength (exact, codeable constants).** A
   Three+Four of the same suit in hand is a marriage worth announcement points
   (40 trump / 20 non-trump, matching `AddMarriagePoints`). Add a marriage term
   to the score on the same points axis the `33×S` contract math uses, with
   decided constants and a decided realization discount:

   - **Trump marriage** (the Three+Four of the candidate-trump suit):
     `+MarriageTrumpValue`, **default 40**, credited at **full** value. The bid
     winner always gets the opening lead, which is forced to trump, so a trump
     marriage is always announceable — the 40 is essentially banked.
   - **Non-trump marriage** (Three+Four of any other suit): `+MarriageSideValue`,
     **default 20**, credited at a **50% realization discount → +10 effective**,
     because the points are earned only if the AI later wins a lead in that suit
     to announce, which is not guaranteed.

   These terms are **additive on top of** the trump-length scoring (greedy's
   `ScoreHand` already credits `(trumpCount − 1) × TrumpLengthValue`, and a trump
   marriage's Three+Four are two of those trumps). The overlap (double-counting a
   trump marriage's length) is deliberate and small; the empirical tuning in
   Part C absorbs it by adjusting `MarriageTrumpValue` / `TrumpLengthValue`
   together. Greedy ignores marriages entirely — the single biggest cause of its
   under-bidding. Default constants (`MarriageTrumpValue = 40`,
   `MarriageSideValue = 20`, side discount `0.5`), together with the F.2/F.3
   defaults (`TrumpLengthValue = 18`, `GuardedHonorPercent = 85`,
   `SafetyMargin = 1`), make the first implementation compile and run
   deterministically; Part C fixes the final values.

2. **Weight trump length and guarded honours more aggressively** than greedy's
   `TrumpLengthValue=14` / `GuardedHonorPercent=75`. Long trump converts more
   tricks than greedy credits, and a guarded off-suit honour behind trump
   control is likelier to cash. **Concrete starting defaults
   (Part C re-tunes):** `TrumpLengthValue = 18`, `GuardedHonorPercent = 85` —
   both above greedy's values, the direction this feature fixes. These are
   compile-time constants on the controller so the first implementation builds
   and runs deterministically; Part C adjusts the final values (together with
   `MarriageTrumpValue` / `TrumpLengthValue`, see the overlap note in F.1).

3. **Smaller safety margin.** Use a margin **below** greedy's `SafetyMargin=3`:
   **concrete default `SafetyMargin = 1` (Part C re-tunes)**, so the engine bids
   the contract its score actually clears rather than shading down. Overbidding
   is still punished, so the margin is reduced, not removed. This is consistent with the marriage discount in F.1
   rather than in tension with it: the non-trump marriage is already discounted
   to 50% of its face value (so it does not inflate the score for a payout that
   may not arrive), which means the thin safety margin is not being asked to
   also absorb the full uncertainty of an unrealized non-trump marriage. The
   trump marriage, credited at full value, is safe to bid against because the
   bid winner always leads trump and can announce it.

4. **Respect the context** exactly as greedy F.4: never below `MinLegalBid` or
   above `MaxBid`; pass if the next legal raise exceeds what the score justifies.

### Known limitations (accepted for this tier)

- **Teams (2v2):** the TEAM must make `33×S`, but scoring is still own-hand-only,
  so with a strong partner the engine under-bids. Lightly approximated / left as
  a limitation per the agreed scope — not blocked on. Not corrected here.
- Bidding remains a static hand evaluation: no opponent modelling, and (by
  design) no memory, since no cards have been played at bid time.
- Marriage realization: a trump marriage is always announceable (bid winner
  opens on trump), so it is credited in full; a non-trump marriage needs the AI
  to win a later lead in that suit, so it is credited at the 50% discount in F.1.
  A hand that never gets to lead its non-trump marriage suit may still fall a
  little short, but the discount — not the (now thin) safety margin — is what
  covers that risk.

## G. Trump declaration, drafting & marriage announcement

The three remaining `IPlayerController` decisions beyond bidding (F) and card
play (A/B/H). Declaration and drafting must be **at least as good as greedy**;
the marriage announcement (G.3) is new and reconciles the forced-lead it causes
with the boss/pull leads (B/H). Same rules as greedy unless an improvement is
clearly safe:

1. **Declare trump** (`DeclareTrump`): the **longest suit** (tie-break most
   total points) — identical to greedy G.1, and consistent with the bid
   heuristic (F) scoring on that same suit. Kept as-is: it is already the right
   call and changing it would desync bid and trump.

2. **Draft** (`ChooseDraftCard`): take the **highest trump** available; if none
   revealed, the **highest-points** card (tie-break highest strength) —
   identical to greedy G.2. Drafting happens before any trick, so History is
   empty and there is nothing for the card counter to add; keeping greedy's
   greedy grab is correct and cannot regress.

3. **Announce marriage** (`AnnounceMarriage`). This is a pre-lead decision the
   engine makes whenever it is leading and holds a marriage (Three+Four of a
   suit). It must be specified because announcing forces the lead: once the AI
   announces a suit, `AnnouncedMarriageLeadRule` filters `legalMoves` down to
   just the Three or Four of that suit, so the subsequent `ChooseCard` lead is no
   longer free — it **cannot** execute a boss lead (B.2) or a trump pull (H) that
   turn. The policy below reconciles that forced lead with B/H.

   **Principle (player's reasoning the user specified).** A held marriage is a
   liability: the longer the AI waits, the more likely one of its two component
   cards (the Three or Four) gets pulled out of its hand before it ever
   announces, losing the marriage entirely. So **announcing is the default good
   move** — bank the 20/40 promptly. The AI defers *only* when it has a strictly
   better guaranteed line: a lead it is certain wins this trick and keeps the
   lead, so it can safely announce next turn with both component cards still in
   hand. (Concretely the mistake the user flagged: announce on trick one, be
   forced to lead the trump Three/Four, lose the trick, and hand an opponent the
   lead to start pulling trumps — losing a component card. If instead you hold
   the trump Ace, lead *that*, win, keep the lead, and announce next turn.)

   **Rule (deterministic).** When the engine is leading and
   `AnnounceMarriage(available, trump)` is called:

   1. **Draw phase (`DrawPileCount > 0`):** announce exactly as greedy — prefer
      the trump marriage (40), else any marriage (20). Smart leads fall back to
      greedy banking during the draw phase anyway (B.1), so there is no boss/pull
      line to protect; take the points.

   2. **Pile empty (`DrawPileCount == 0`) — defer ONLY to lead a guaranteed
      winner.** Compute, from the same count B/H use, whether the AI has an
      **unruffable boss or an in-control trump to lead this turn** (i.e. H would
      pull, or B.2 would cash an unruffable boss). If such a guaranteed-winning
      lead exists **and** the AI will still hold a guaranteed-winning lead on its
      *next* lead (so the marriage is not about to be stranded — see 3),
      **return null** (do not announce): `ChooseCard` is then free to lead the
      boss / pull trumps, keep the lead, and announce on a later turn. Otherwise
      **announce now** (prefer trump marriage, else any) — the default.

   3. **Never strand a marriage (the safety net).** The AI defers only while it
      is confident it keeps the lead. The moment it has **no guaranteed-winning
      lead left to play next** (its boss/trump-control leads are exhausted, so
      the very next lead would cede control to an opponent), it **announces now**
      rather than deferring further — announcing at the last turn it still
      controls the lead, so the Three/Four are never left stranded in hand to be
      pulled. In code terms: defer in step 2 requires *both* "a guaranteed winner
      to lead this turn" *and* "a guaranteed winner would remain for the next
      lead"; if either fails, announce.

   **Interaction with F.1 (bidding credit).** F.1 credits a **trump** marriage at
   full value (40) because the bid winner always opens on trump and, under this
   G.3 policy, will announce the trump marriage — either immediately (no better
   guaranteed trump lead) or, when it instead leads the trump Ace to pull/control
   on the opening, on its next trump lead while still in control (pulling
   continues to give it the lead). A **non-trump** marriage is credited at the
   50% discount precisely because this policy may defer it and a hand that never
   regains a lead in that suit may fail to announce it — the discount, not the
   thin safety margin, carries that risk. This keeps F.1's credit consistent with
   G.3's play-time behaviour.

## H. Pull trumps (the key mechanic)

The headline improvement. Applies only when **leading** and `DrawPileCount == 0`
(the outstanding universe must be fixed for the count to be sound).

1. **Determine trump control.** H is a leading-time decision (`context.IsEmpty`),
   so `seenTrump = trumps in History` (the current trick is empty) and
   `oppTrump = 6 − selfTrump − seenTrump`. The AI has **trump control** when
   `selfTrump > oppTrump` AND `myHighestTrump.Strength > maxOppTrumpStrength`,
   where `maxOppTrumpStrength` is the max strength over trump ranks in neither
   own hand nor History (−∞ if that set is empty, i.e. trivially satisfied when
   `oppTrump == 0`). (Agreed definition, spelled out in Vocabulary.)

2. **While in control and opponents not yet void — pull.** Lead the **highest
   trump** the AI holds (strongest first, so it cannot be beaten and drags out an
   opponent trump each round). This strips opponents' trump before the AI cashes
   off-suit Aces/Tens — an off-suit Ace led while an opponent is void of that
   suit can be ruffed, losing a free trick; pulling first removes that risk. A
   pull is worthwhile only while `oppTrump > 0`.

3. **Stop pulling when opponents are void.** The void predicate is evaluated **at
   lead time, before the AI plays** (so the trump the AI is about to lead still
   counts in `selfTrump`, and History holds only completed tricks):
   `oppTrump == 0` — i.e. `6 − selfTrump − seenTrump == 0`. Use `== 0` exactly;
   a negative result is a counting bug and must trip an assertion rather than be
   masked by `≤ 0`. Once `oppTrump == 0`, **switch to cashing winners** (section
   B.2: lead unruffable bosses, now safe because no opponent can ruff). Also stop
   if a pull would break control (after leading that trump the AI would no longer
   hold the top trump in play), to avoid handing control back.

4. **If not in control,** do not pull — fall through to B.2 (boss) / B.3 (greedy
   probe). Leading trump without control just bleeds the AI's own trump.

> Rationale recap: pulling converts "I have the most trump" into "opponents have
> no trump", after which every off-suit boss is unruffable and cashes for free.
> Doing it in the wrong order (cash first, pull later) gives opponents a window
> to ruff a bare honour — the exact mistake the user flagged.

## Part C: the benchmark harness

The "Measured performance" tables above cannot be produced by the current
`PlayConsole` as-is: `Cli.cs` `SeatKind` has only `Human`, `GreedyAi`,
`FirstLegalAi` (no `SmartAi`, so `BuildSeats()` cannot instantiate
`SmartHeuristicController`), and `Program.cs` runs exactly one match or one
round — there is no multi-seed win/tie/avg-points aggregation loop anywhere in
`PlayConsole/`. The greedy table's producing harness is not in the repo. Part C
is the concrete plan to close that gap; it is a thin addition to `PlayConsole`,
pure-Core, no Unity. It drives **single `RoundEngine` rounds** (not
`MatchEngine` matches) because only `RoundEngine.Play()` returns the per-round
`RoundResult` the checksum and per-seat tallies read — see the "Rounds, not
matches" note in C.2.

### C.1 — Wire the Smart controller into a seat

- In `PlayConsole/Cli.cs`, add `SmartAi` to `enum SeatKind`.
- In `RunConfig.BuildSeats()`, add the arm
  `SeatKind.SmartAi => new SmartHeuristicController()` (with
  `using CruceChaos.Core.Players.AI.SmartHeuristic;`). The existing `_ =>`
  default stays greedy, so other seats are unchanged.
- In `ParseSeats`, accept a new token: `"s" or "smart" => SeatKind.SmartAi`.
  Update the `--seats` help text in `PrintHelp()` to list `s=smart`.
- The interactive menu picks up `SmartAi` automatically — `ChooseSeats` already
  enumerates `Enum.GetValues(typeof(SeatKind))`.

This alone makes `--seats s,g` (Smart vs greedy) and `--seats s,f` (Smart vs
baseline) playable through the existing single-match / single-round code paths.

### C.2 — The seed-sweep aggregation (`--benchmark`)

Add a new headless subcommand in `PlayConsole` (recognised in `Cli.Resolve`
before the normal flag path, dispatched from `Program.Main`):

```
dotnet run --project PlayConsole -- --benchmark <engineA> <engineB> \
    [--mode 1v1] [--seeds 50] [--raise]
```

where `<engineA>`/`<engineB>` are seat tokens (`s`, `g`, `f`).

> **Rounds, not matches.** The harness drives **single `RoundEngine` rounds**,
> not `MatchEngine` matches. This is forced by two facts verified against source:
> (a) `MatchEngine.Play()` returns only `MatchResult { WinningTeam, Winners,
> WinningScore }` and never exposes the per-round `RoundResult` it builds
> internally — there is no callback and no returned list — so the per-round
> 120-point checksum and per-seat `CapturedPoints` the table needs are
> **unobtainable from `MatchEngine`**; and (b) a match plays an indefinite number
> of rounds to `TargetScore` and **rotates the starting bidder every round**
> (`MatchConfig.StartingBidderSeat(roundNumber)`), so it cannot reproduce
> greedy's per-round, fixed-opener table (rows totalling 50 per role, 100
> checksum runs). `RoundEngine.Play()` returns a `RoundResult` directly — exactly
> what `Program.RunSingleRound` already reads — so single rounds are the only
> path that yields the reported numbers. No `MatchEngine` change is needed, and
> Core stays untouched beyond Part A + `SmartHeuristicController`.

It runs, for each seed in `0 .. seeds-1` (default **50**, matching greedy):

1. **Two rounds per seed, in both seat orders** (A in seat 0 then A in seat 1),
   so 50 seeds × 2 orders = **100 rounds** total, mirroring greedy's 100 checksum
   runs. The opening leader is **fixed per order** by the `startingBidderSeat`
   constructor argument: seat 0 opens when A is in seat 0, seat 1 opens when A is
   in seat 1. (This replaces any "rotate across rounds" behaviour — each round is
   a single, fixed-opener round.)
2. Each round is built exactly as `Program.RunSingleRound` does:
   `new RoundEngine(players, controllers, run.Match, ruleSet, seed: thatSeed,
   log: null, startingBidderSeat: order)` and `engine.Play()` returns the round's
   `RoundResult`. The `ruleSet` is selected the same way `RunSingleRound` does
   (`DrawPileRuleSet` when `DealStrategy == DrawPilePerTrick`, else `NoDrawPile`).
   Seeding is the existing deterministic `RoundEngine` seed, so results are
   reproducible.
3. After each round it verifies the **120-point checksum** —
   `sum over ScoringUnits of CapturedPoints == 120`, read straight off the
   returned `RoundResult`, exactly as `RunSingleRound` already does — and aborts
   with a non-zero exit code if any round fails it.
4. It accumulates, **per seat role** ("first player (lead)" = seat 0,
   "second player" = seat 1), win counts, tie counts, and summed
   `CapturedPoints`, using the deciding quantity defined in "Measured
   performance" above (card points only; a role wins the round when its seat's
   `CapturedPoints` strictly exceeds the opponent's, ties when equal).

   **Seat → points mapping (do NOT index `ScoringUnits` positionally).**
   `RoundResult.ScoringUnits` is built from a `Dictionary.Values` and its order
   is **not** a documented seat/team order, so `ScoringUnits[0]` is not
   guaranteed to be seat 0 — relying on position could silently swap the table
   rows. Resolve each role's captured points through the ordered/keyed APIs:
   take the two participants in seat order up front via
   `engine.Participants` (exposed in seat order), and for each seat read
   `result.UnitOf(engine.Participants[seat]).CapturedPoints`. Keep the
   `RoundEngine` instance (or capture the two participants) so `UnitOf` is
   callable after `Play()`.

   At the end it prints the two Markdown tables in the exact column layout of
   `greedy-heuristic.md` so the output can be pasted straight into "Measured
   performance".

The aggregation lives in a new internal type (e.g.
`PlayConsole/Benchmark.cs`, `internal static class Benchmark`) called from
`Program.Main`; it depends only on Core (`RoundEngine`, `RoundResult`,
`RuleSetFactory`) and `Console.WriteLine`, so it is headless and CI-runnable. No
change to Core is required for Part C beyond the already-specified Part A
plumbing and the `SmartHeuristicController` itself.

### C.3 — What the tables report

- Rows: the two seat roles — **"first player (lead)" = seat 0 =
  `startingBidderSeat 0`**, **"second player" = seat 1** — as in greedy's table.
- Columns: `<Smart> wins | <opponent> wins | Ties | <Smart> avg pts |
  <opponent> avg pts`, where a "win" is decided by `ScoringUnit.CapturedPoints`
  (trick card points only, marriages excluded, matching the 120 checksum) and
  "avg pts" is that role's summed `CapturedPoints` over its **50 rounds** divided
  by 50.
- A footer line records the seed count (50), that each row is 50 rounds (100
  total across both roles), and that the 120-point checksum held across all runs
  — mirroring greedy's footer.

> Scope note: Part C is harness work, not engine logic. It is listed here so the
> "Measured performance" deliverable is actually producible; the numbers are
> filled in once `SmartHeuristicController` (Parts A + the sections above) is
> implemented and this subcommand is run.

## Known limitations (engine-wide)

- No lookahead or probability: every decision is still greedy-for-this-trick,
  now informed by an exact count of what has been played. It does not plan multi
  -trick sequences beyond the pull-then-cash ordering in H.
- Team play (2v2): bidding and play reason from one hand; partner coordination
  (signalling, not cashing over a partner's winner) is not modelled. Accepted.
- Draw-phase (1v1 while pile > 0): card-counting leads are disabled because the
  outstanding universe is not yet fixed; the engine plays greedy's draw-phase
  banking there. The smart behaviours switch on once the pile empties.
- No gambling on the draft to rescue an overbid (inherited from greedy G).

## Summary (the whole engine in one breath)

> Bid like greedy but honestly higher — count marriages, weight trump length and
> honours harder, trim the safety margin — so the hand bids what it can make.
> Declare the longest suit as trump and draft the best trump, same as greedy.
> With memory of every card played: when leading with the pile empty, if you hold
> trump control, lead high trumps to strip opponents FIRST, then cash your
> unruffable boss cards to keep the lead; otherwise probe cheaply like greedy.
> When following, win with the cheapest card that wins (exactly greedy, no
> lookahead) and dump the lowest-points card, keeping trump — using the count
> only to break ties toward shedding a dead suit. Deterministic throughout.

## Responses to the design review

Second revision pass resolving the review in `.agents/tasks/design-review.md`
(verdict CHANGES_REQUESTED, 2 HIGH / 5 MEDIUM / 3 NIT; indexed by the finding
`id`s in `.agents/tasks/design-review.json`). Findings for this doc (8/10 are in
the Part A doc; see its response section):

- **1 (HIGH) — Part C cannot read per-round results from `MatchEngine`.
  Addressed.** Verified against source that `MatchEngine.Play()` returns only
  `MatchResult` and never exposes per-round `RoundResult`. Part C.2 now drives
  **`RoundEngine.Play()` directly** (which returns `RoundResult`, exactly as
  `Program.RunSingleRound` reads it), building each round as `RunSingleRound`
  does (ruleSet selection, seed, `startingBidderSeat`). No `MatchEngine` change;
  Core stays untouched beyond Part A + the controller. A "Rounds, not matches"
  note states this explicitly.
- **2 (HIGH) — "two matches per seed" contradicts the per-round greedy table.
  Addressed.** Part C now runs **single rounds**, not matches: 50 seeds × 2 seat
  orders = 100 rounds, opener **fixed per role** by `startingBidderSeat` (0 =
  first/lead, 1 = second). Win/tie/avg are defined per round on
  `CapturedPoints`, divided by 50. All "match" wording removed from the counts.
- **3 (MEDIUM) — `seenTrump` ignores the in-progress trick while following.
  Addressed.** Vocabulary now splits `seenTrump` by decision point: leading (B/H)
  uses History only (current trick empty); **following (A.3) uses
  `History + context.Plays`**, so trumps already played into the current trick
  are counted and `oppTrump` is not overstated.
- **4 (MEDIUM) — A.3 dead-suit refinement not gated on `DrawPileCount == 0`.
  Addressed.** A.3's memory refinement is now explicitly gated on
  `DrawPileCount == 0` (plain greedy dump ordering while the pile has cards),
  consistent with B.1/D, because the outstanding universe is not fixed during the
  draw phase.
- **5 (MEDIUM) — trump-control second clause underspecified / following case.
  Addressed.** Trump control is stated to be **evaluated only when leading**
  (`context.IsEmpty`). The second clause is spelled as a concrete strength test:
  `maxOppTrumpStrength` = max strength over trump ranks in neither own hand nor
  History (−∞ if empty), clause = `myHighestTrump.Strength > maxOppTrumpStrength`
  (trivially true when `oppTrump == 0`). Vocabulary, D, and H.1 all use this.
- **6 (MEDIUM) — missing concrete bidding defaults. Addressed.** F.2 now fixes
  `TrumpLengthValue = 18`, `GuardedHonorPercent = 85`; F.3 fixes
  `SafetyMargin = 1` (all labelled "Part C re-tunes"). The "compiles and runs"
  claim in F.1 now lists the full default set, so no field is left as a range.
- **7 (MEDIUM) — deciding quantity and role→seat mapping unstated. Addressed.**
  "Measured performance" and C.3 now state wins/ties/avg use
  `ScoringUnit.CapturedPoints` (trick points only, marriages excluded, matching
  the 120 checksum), and map "first player (lead)" = seat 0 =
  `startingBidderSeat 0`, "second player" = seat 1.

Findings 8 and 10 apply to `smart-heuristic-partA-design.md`; their responses
are recorded there (finding 9 is a README wording fix, applied to
`docs/ai/README.md`). No finding was backlogged or rejected — all are resolved
in place, consistent with the agreed three-improvement design (better bidding
with marriages, lead-from-strength / boss cards, pull-trumps under the agreed
trump-control definition) and the additive Part A history.
