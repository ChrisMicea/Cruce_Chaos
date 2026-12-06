# Engine: Smart heuristic (card counter)

**Class:** `CruceChaos.Core.Players.AI.SmartHeuristic.SmartHeuristicController`
**Memory:** high (card counter — consults every card played this round via `ITrickContext.History`)
**Status:** implemented — matches this doc

## Measured performance

50 seeds, 1v1, must-raise off. Each row is one seat role over its 50 rounds
(100 rounds total across both roles); "wins" compares captured card points
(marriages excluded, so the per-round total is always 120). Produced by
`dotnet run --project PlayConsole -- --benchmark s g` and `--benchmark s f`.

### vs. greedy

| Smart seat          | Smart wins | Greedy wins | Ties | Smart avg pts | Greedy avg pts |
| ------------------- | ---------- | ----------- | ---- | ------------- | -------------- |
| Second player       | 32         | 15          | 3    | 65            | 55             |
| First player (lead) | 33         | 16          | 1    | 68            | 52             |

### vs. the first-legal baseline

| Smart seat          | Smart wins | Baseline wins | Ties | Smart avg pts | Baseline avg pts |
| ------------------- | ---------- | ------------- | ---- | ------------- | ---------------- |
| Second player       | 40         | 10            | 0    | 83            | 37               |
| First player (lead) | 40         | 10            | 0    | 82            | 38               |

Smart beats greedy as both leader and non-leader and dominates the baseline.
The 120-point checksum held across every round.

## Goal

Stronger than greedy, still a heuristic: no lookahead, no probability. The one
thing it adds is **memory** — it remembers every card played this round. That
lets it fix the three things greedy does worst: it under-bids, it leads a weak
card from a winning position, and it cashes off-suit Aces while opponents still
hold trump that can ruff them.

It reuses greedy's follow-play and bidding skeleton and only changes what memory
clearly improves.

## Vocabulary

Card **strength** (trick power): A > 10 > 4 > 3 > 2 > 9.
Card **points**: A=11, 10=10, 4=4, 3=3, 2=2, 9=0.

- **Played** — a card that has appeared: it's in the AI's own hand, in a
  completed trick (`History`), or in the current trick (`context.Plays`).
- **Outstanding trumps** — trumps not yet played and not in the AI's hand, i.e.
  the most an opponent could still hold. With 6 trumps in the deck, this is
  `6 − (my trumps) − (trumps already played)`.
- **Boss card** — a card the AI holds that is the highest of its suit still
  unplayed (every higher card of that suit is already out or in its own hand).
- **Unruffable** — a boss that is guaranteed to win: a trump boss always is; a
  non-trump boss is unruffable only when no outstanding trump can beat it (zero
  trumps left in opponents' hands).
- **Trump control** — the AI holds more trumps than the opponents could, *and*
  holds the highest outstanding trump.

All of these are counted honestly from the fixed 24-card deck minus what's been
played, plus the AI's own hand. The AI never sees an opponent's hand or the
draw pile.

> The card-counting leads (B, H) and the dump refinement (A.3) only switch on
> once the **draw pile is empty**. While cards remain to draw, the set of
> unplayed cards isn't fixed, so "boss" and "outstanding" aren't reliable — the
> engine plays greedy's draw-phase rules until then.

## A. Following (a card has been led)

1. **If a legal move wins the trick**, play the cheapest winner: lowest strength
   that still wins, tie-break lowest points. (Same as greedy — with no knowledge
   of who plays after it, memory can't safely improve this.)
2. **If nothing wins**, dump the least valuable card: lowest points, then
   non-trump before trump, then lowest strength.
   - *Memory tie-break (pile empty only):* among equally cheap dumps, discard
     from a **dead suit** — a non-trump suit where every card the AI holds is
     already beaten by an outstanding card and trump is still out, so those
     cards can never win. Shedding them keeps the cards that might still become
     boss.

## B. Leading (pile empty)

In priority order:

1. **Pull trumps** if the AI has trump control and opponents still hold trump —
   see H. (First, because an off-suit boss led too early can be ruffed.)
2. **Lead an unruffable boss** — a guaranteed winner that keeps the lead. Among
   several, lead the one worth the most points; tie-break toward the suit where
   the AI holds the most follow-up winners, then by the determinism rule (E).
3. **Otherwise**, probe cheaply like greedy: lowest-points non-trump.

Never lead trump except to pull (H), when forced on the opening, or when the
hand is all trump.

During the draw phase (pile not empty), leading falls back entirely to greedy:
bank the highest-points non-trump card.

## C. Trump handling

Keep trump — it's the most valuable thing to hold. The one exception is
deliberately spending it to pull (H), which stops as soon as opponents are out
of trump.

## D. Memory

The engine reads every completed trick (`ITrickContext.History`) plus the
current trick's plays, and from that derives, per suit: what's outstanding,
which of its cards are boss, whether a boss is unruffable, and whether it has
trump control. Nothing hidden is consulted.

On trick one, History is empty, so no non-trump card can be unruffable yet (an
opponent could always have trump). The only guaranteed trick-one lead is the top
trump, when the AI has control.

## E. Determinism

Ties break on lowest strength, then lowest points. No randomness — identical
inputs always produce the identical play, so games are reproducible by seed.

## F. Bidding — fix the under-bidding

Same frame as greedy (score the hand as if its longest suit were trump, bid the
highest contract the score clears, else pass), bidding before any card is
played. Three changes, all pushing bids closer to what the hand can make:

1. **Count marriages.** Greedy ignores them entirely — the biggest cause of its
   under-bidding. A trump marriage adds its full 40 (the bid winner always opens
   on trump and can announce it); a non-trump marriage adds half of 20 (it only
   pays if the AI later wins a lead in that suit to announce it).
2. **Weight trump length and guarded honours harder** than greedy
   (`TrumpLengthValue` 18 vs 14, `GuardedHonorPercent` 85 vs 75).
3. **Smaller safety margin** (`SafetyMargin` 1 vs 3) — bid the contract the
   score actually clears instead of shading down. Overbidding is still punished,
   so the margin is reduced, not removed.

Respect the bidding context: never below the minimum legal bid or above the max;
pass if the next legal raise is more than the score justifies.

**Limitations:** in 2v2 the scoring is still own-hand-only, so it under-bids with
a strong partner. No opponent modelling.

## G. Trump declaration, drafting, marriage announcement

1. **Declare trump**: the longest suit (tie-break most points) — same as greedy,
   and the suit the bid was scored on.
2. **Draft**: take the highest trump, else the highest-points card — same as
   greedy. (Drafting happens before any trick, so there's nothing to count.)
3. **Announce marriage**: announce by default — holding a marriage is a
   liability (the longer you wait, the likelier the 3 or 4 gets pulled out of
   your hand first), so bank it, preferring the trump marriage.

   > Note: the ideal rule is to *defer* announcing when the AI could instead
   > lead a guaranteed winner and keep the lead (announce next turn with the
   > marriage cards still safe). That deferral is **not implemented**:
   > `IPlayerController.AnnounceMarriage` receives no trick context, so at
   > announce time the controller can't see the history needed to tell whether
   > it holds a guaranteed lead. Implementing it would mean extending the
   > interface and both round drivers. The default (always announce) never loses
   > a marriage, so this is a missed optimization, not a bug.

## H. Pull trumps

The headline mechanic. Only when leading with the pile empty.

1. The AI has **trump control** when it holds more trumps than opponents could
   and holds the highest outstanding trump.
2. **While in control and opponents still hold trump**, lead the highest trump —
   it can't be beaten and strips one opponent trump each time. This clears the
   way so the AI's off-suit Aces and Tens can't be ruffed later.
3. **Stop** once opponents are out of trump (then switch to cashing bosses,
   section B.2), or if leading the trump would cost the AI control.
4. **Not in control?** Don't pull — leading trump would just bleed your own.

> Why it matters: pulling turns "I have the most trump" into "opponents have no
> trump", after which every off-suit boss cashes for free. Cashing first and
> pulling later gives an opponent the chance to ruff a bare Ace — the mistake
> this fixes.

## Known limitations

- No lookahead: every decision is still greedy-for-this-trick, just informed by
  an exact count of what's been played. The only multi-trick plan is pull-then-cash (H).
- 2v2: reasons from one hand; no partner coordination.
- Draw phase (1v1 with cards left): card-counting is off, plays like greedy.
- Marriage deferral (G.3) not implemented — see the note there.

## Summary

> Bid honestly higher than greedy by counting marriages and valuing trump more.
> Declare and draft like greedy. With memory of every card played: when leading
> with the pile empty, pull trumps if you control them, then cash your
> guaranteed winners; otherwise probe cheaply. When following, win as cheaply as
> possible or dump your most useless card. Deterministic throughout.

## Benchmark harness

The numbers above come from the `--benchmark` subcommand in `PlayConsole`
(`--benchmark <a> <b> [--mode …] [--seeds …]`, engines `s`/`g`/`f`), which runs
single rounds across a seed sweep and tallies captured points per seat. See
`PlayConsole/README.md`.
