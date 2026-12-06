# Part A plumbing: exposing played-card history to controllers

**Status:** design (spec) — no code written yet. This document is the
authoritative design for the Core change that features 2 (lead from strength)
and 3 (pull trumps) of `smart-heuristic.md` depend on. It is gated by the design
review together with that spec.

## Problem

`ITrickContext` (in `Assets/_Project/Scripts/Core/Game/Trick.cs`) exposes only
the **current** trick: `Plays`, `IsEmpty`, `LedSuit`, `Trump`, `DrawPileCount`.
A controller's `ChooseCard` therefore cannot see cards played in **completed**
tricks this round. The card-counting ("high-memory") tier needs exactly that:
every card already played this round, so it can compute which cards remain
outstanding (boss cards, remaining trumps, whether an opponent can still ruff).

The README already sanctions this as **public** information ("consults all
completed tricks — every card that has been played"). So the task is purely
plumbing: carry the already-public record to the decision seam without leaking
anything hidden (no opponents' current hands, no draw-pile order) and without
disturbing the two existing controllers.

## Constraints (from the task and the codebase)

1. **Must not break existing controllers.** `FirstLegalMoveController` and
   `GreedyHeuristicController` must compile unchanged and behave identically.
   Both take `ITrickContext` and use only its current-trick members.
2. **Additive, not churn.** Prefer extending the existing context over changing
   the `ChooseCard` signature (which would touch the interface, both drivers,
   and all three controllers).
3. **Pure Core, no Unity.** The new type lives in `CruceChaos.Core.Game`
   (`CruceChaos.Core.asmdef`), same as `Trick`/`ITrickContext`.
4. **Both drivers must populate it identically.** `RoundEngine` (headless) and
   `GameManager` (Unity) each build their own `Trick` per trick and each have
   their own trick loop; the new data must be filled the same way in both or the
   AI diverges (or crashes) between the console/benchmark and the real game.
5. **Honest / public-only.** Expose only cards that have actually been played
   this round, each tagged with who played it (already public — the current
   trick already exposes `PlayedCard.Participant`). Never expose unplayed hands
   or pile order.

## Options considered

**Option 1 — Add a second parameter to `ChooseCard`** (e.g.
`ChooseCard(self, legalMoves, trickContext, roundContext)`).
Rejected: breaks the `IPlayerController` signature, forcing edits to the
interface, both drivers' call sites, and all three controllers (two of which
gain an unused parameter). Maximum churn, violates constraint 2.

**Option 2 — A separate `IRoundContext` object passed somewhere new.**
Rejected for the same reason as option 1 at the call-site level: it still needs
a new way to reach `ChooseCard`, i.e. either a signature change or a stashed
field. It also splits "what the controller sees this decision" across two
objects for no benefit — the current trick and the round history are both
"public state at this decision point", so one context is cleaner.

**Option 3 (CHOSEN) — Extend `ITrickContext` with a read-only round-history
view, populated on the `Trick` the drivers already pass.**
`Trick` already *is* the `ITrickContext` the drivers construct per trick and
hand to `ChooseCard`. Both drivers already call setters on it
(`SetTrump`, `SetDrawPileCount`) right before the trick's plays. Adding one more
setter that injects the completed-trick history, and one more interface member
that exposes it read-only, is the smallest possible change: the `ChooseCard`
signature is untouched, existing controllers ignore the new member, and the
"populate in both drivers" step slots into the exact spot where both already set
trump and draw-pile count. This is the cleanest additive option, so it is
chosen.

## Chosen design

### New Core type: a played-card record

Add, in `CruceChaos.Core.Game` (new file
`Assets/_Project/Scripts/Core/Game/RoundHistory.cs`):

```csharp
public interface IRoundHistory
{
    // Every card played so far this round, in play order (oldest first),
    // across ALL completed tricks. Does NOT include the current trick in
    // progress (that is ITrickContext.Plays). Each entry keeps who played it.
    IReadOnlyList<PlayedCard> PlayedCards { get; }
}
```

`PlayedCard` (already defined in `Trick.cs`: `{ RoundParticipant Participant,
Card Card }`) is reused as the element type, so "who played what" is carried for
free and matches the shape controllers already read from `ITrickContext.Plays`.

A concrete accumulator implements it:

```csharp
public sealed class RoundHistory : IRoundHistory
{
    // 24 is a capacity HINT (6 ranks x 4 suits = the full deck), not a bound;
    // the list grows normally if a mode ever plays more cards.
    private readonly List<PlayedCard> _played = new List<PlayedCard>(24);
    public IReadOnlyList<PlayedCard> PlayedCards => _played;

    // Called by the driver AFTER a trick is resolved, once per completed trick,
    // to fold that trick's plays into the running record. Takes the plays list
    // (not the concrete Trick) so the accumulator depends only on PlayedCard,
    // not on Trick's winner logic; drivers pass trick.Plays.
    public void AddCompletedTrick(IReadOnlyList<PlayedCard> plays)
    {
        foreach (PlayedCard p in plays) _played.Add(p);
    }
}
```

Rationale for a dedicated class rather than reusing `Trick`: the history is a
flat, append-only list spanning the whole round, whereas `Trick` is one trick
with winner logic. Keeping them separate keeps each type single-purpose. The
accumulator holds `PlayedCard` structs (value copies), so a controller cannot
mutate the record, and it never holds a reference to any participant's live
`Hand` — only cards that were actually played. `AddCompletedTrick` takes an
`IReadOnlyList<PlayedCard>` (the only thing it reads from a trick is
`trick.Plays`, which is already that type on `ITrickContext`), so `RoundHistory`
does **not** depend on the concrete sealed `Trick`; this also lets the unit test
fold hand-built play lists without constructing a full `Trick`.

### Extend `ITrickContext` (additive)

In `Trick.cs`, add ONE member to the interface and implement it on `Trick`:

```csharp
public interface ITrickContext
{
    // ... existing members unchanged ...

    /// <summary>
    /// All cards played in COMPLETED tricks this round (public info; the
    /// high-memory card-counter tier). Completed tricks only: the current
    /// trick's plays stay in <see cref="Plays"/> and are NOT included here, so
    /// a controller must not expect the in-progress trick in History. Empty on
    /// trick one.
    /// </summary>
    IRoundHistory History { get; }
}
```

On `Trick`:

```csharp
public IRoundHistory History { get; private set; } = EmptyRoundHistory.Instance;
public void SetHistory(IRoundHistory history) =>
    History = history ?? EmptyRoundHistory.Instance;
```

`EmptyRoundHistory.Instance` is a shared singleton exposing an empty
`PlayedCards` list, defined as:

```csharp
public sealed class EmptyRoundHistory : IRoundHistory
{
    public static readonly EmptyRoundHistory Instance = new EmptyRoundHistory();
    private EmptyRoundHistory() { }
    public IReadOnlyList<PlayedCard> PlayedCards { get; } = System.Array.Empty<PlayedCard>();
}
```

It is the default so that any `Trick` created without a driver wiring history
(unit tests, the baseline/greedy paths that never call `SetHistory`) still
returns a safe, non-null, empty history. The single `Array.Empty<PlayedCard>()`
backing array is allocation-free and immutable. This is why the two existing
controllers keep compiling and behaving identically: they never read `History`,
and if any code path reads it without wiring, it sees "nothing played yet",
never a null.

### Why this does not break existing controllers

- The `ChooseCard` signature is unchanged, so `IPlayerController` is unchanged.
- `FirstLegalMoveController` and `GreedyHeuristicController` reference only the
  current-trick members of `ITrickContext`; adding a member they ignore cannot
  change their behaviour.
- Adding a member to a public interface is source-compatible for all in-repo
  implementers because `Trick` is the only implementation and it implements the
  new member. (There is no external consumer implementing `ITrickContext`.)

## Populating it in BOTH drivers (identically)

The record is a per-round accumulator owned by each driver's round scope, folded
forward after every resolved trick and injected into the next trick's context.

### Headless: `RoundEngine` (`Core/Game/RoundEngine.cs`)

1. Add a field `private readonly RoundHistory _history = new RoundHistory();`
   created per round (the engine instance is per round, so a field is per-round
   scoped — matching `_firstPlayOfRound`, `_trump`, etc.).
2. In `PlayOneTrick()`, right after the existing
   `trick.SetTrump(_trump); trick.SetDrawPileCount(_deck.Count);`, add
   `trick.SetHistory(_history);`. This makes the controller see all tricks
   completed *before* this one — the current trick's own plays accumulate in
   `trick.Plays` as usual and are NOT double-counted.
3. In `PlayAllTricks()`, after `ResolveTrick(trick);` (and before/after
   `DrawFromPile()` — order is irrelevant since draw does not touch history),
   add `_history.AddCompletedTrick(trick.Plays);`. Folding in AFTER resolve means
   the just-finished trick becomes visible only to subsequent tricks, which is
   the correct "completed tricks" semantics.

### Unity: `GameManager` (`Unity/GameManager.cs`)

The Unity driver reimplements its own trick loop (`TrickLoop` → `PlayOneTrick`
coroutine). Mirror the headless steps:

1. Add a per-round field `private RoundHistory _history;` and reset it in
   `StartRound()` alongside the other per-round resets
   (`_trump = null; _trickCount = 0; ...`) with `_history = new RoundHistory();`.
   Resetting here (not in `Start()`) is required so each round starts with an
   empty record, matching `RoundEngine` building a fresh engine per round.
2. In the `PlayOneTrick()` coroutine, right after the existing
   `_currentTrick.SetTrump(_trump); _currentTrick.SetDrawPileCount(_deck.Count);`,
   add `_currentTrick.SetHistory(_history);`.
3. In `PlayOneTrick()` after `ResolveTrick()` folds the trick into the record:
   add `_history.AddCompletedTrick(_currentTrick.Plays);`. `ResolveTrick()` in
   the Unity path returns a sound length and does not discard the trick object,
   so `_currentTrick` is still intact to fold; add the fold immediately after the
   `ResolveTrick()` call, before the next trick overwrites `_currentTrick`.

### Divergence guard

Both drivers now perform the same three operations — create-per-round, inject
before plays, fold after resolve — at the same points in their respective
loops. The design review and any future change must keep these two call sites in
lockstep. A Core-level unit test (see Testability) pins the headless behaviour;
the Unity path has no automated test, so the mirror is enforced by this doc and
code review. To make drift obvious, the `SetHistory` call should sit on the line
immediately after `SetTrump`/`SetDrawPileCount` in both files, and the fold on
the line immediately after resolve in both files.

## Edge cases

- **Trick one:** no completed tricks, so `History.PlayedCards` is empty. The
  smart AI's card-counting must treat an empty history as "nothing known yet"
  and fall back to greedy leads (covered in `smart-heuristic.md` sections B/H).
- **Draw-pile modes (1v1):** during the draw phase, hands refill from the pile.
  History still only ever records *played* cards; the AI must not assume the
  universe of outstanding cards is fixed while `DrawPileCount > 0`. The smart
  AI gates its boss/trump-control reasoning on `DrawPileCount == 0`
  (`smart-heuristic.md` B/D), so an incomplete-information draw phase never
  drives those decisions.
- **Marriages:** announcing a marriage does not play a card; the Three/Four are
  only recorded when actually led. No special handling — history records plays,
  not announcements.
- **Draft phase:** drafted cards are added to hands, not played, so they are not
  in history. Correct: a drafted card the AI itself took is in its own hand
  (visible), and an opponent's drafted card is hidden until played — exactly the
  honest/public-only rule.
- **Null safety:** `SetHistory(null)` falls back to the empty singleton; a
  `Trick` never wired for history returns the empty singleton. The AI never sees
  a null `History`.

## Validation of inputs (to the new type)

- `AddCompletedTrick(plays)`: caller contract is "the plays of a resolved
  trick" (`trick.Plays`). If passed a partially-played or empty list it simply
  appends whatever it holds; the drivers only ever call it with a completed
  trick's plays, so no defensive rejection is added (consistent with the
  codebase's existing trust between engine internals). This invariant — "only
  completed tricks are folded" — is owned by the **driver layer** (RoundEngine /
  GameManager), which is the only caller, because only the driver knows when a
  trick is complete; the `RoundHistory` type stays a dumb accumulator over an
  `IReadOnlyList<PlayedCard>`.
- `History.PlayedCards` is exposed as `IReadOnlyList`, so controllers cannot
  append or reorder. The invariant "controllers read, never mutate, public
  state" is owned by the **type boundary** (read-only interface + value-type
  elements), the same way `ITrickContext.Plays` is already protected.

## Testability

- **Unit (Core, headless):** `RoundHistory.AddCompletedTrick` folds plays in
  order; `PlayedCards` is empty before any fold and reflects N tricks after N
  folds (folding hand-built `IReadOnlyList<PlayedCard>` lists, no `Trick`
  needed). A `RoundEngine` round can be driven with a recording controller that
  asserts, at the start of 1-based trick K, that
  `context.History.PlayedCards.Count == PlayerCount * (K − 1)` — each completed
  trick contributes exactly `PlayerCount` plays, so before trick K exactly
  (K − 1) tricks have been folded. These are pure-C# tests with no Unity
  dependency.
- **Integration:** the smart AI's card-counting behaviours (boss detection,
  trump control) are exercised end-to-end via the PlayConsole harness and the
  benchmark (Part C), comparing against greedy/baseline. The Unity population
  path is verified by manual play plus the structural mirror described above
  (no Unity test harness exists in this repo).
- A design that needed the Unity path to be unit-tested would be a smell; here
  the Unity path only *copies* already-played cards into a list the same way the
  headless path does, so Core tests plus the lockstep rule cover the logic.

## Files changed (summary)

| File | Change |
| --- | --- |
| `Core/Game/RoundHistory.cs` (new) | `IRoundHistory`, `RoundHistory`, `EmptyRoundHistory` singleton. |
| `Core/Game/Trick.cs` | Add `IRoundHistory History { get; }` to `ITrickContext`; implement `History` + `SetHistory` on `Trick`. |
| `Core/Game/RoundEngine.cs` | Per-round `RoundHistory`; `SetHistory` before plays; `AddCompletedTrick` after resolve. |
| `Unity/GameManager.cs` | Per-round `RoundHistory` reset in `StartRound`; `SetHistory` before plays; `AddCompletedTrick` after resolve. |

No change to `IPlayerController`, `FirstLegalMoveController`,
`GreedyHeuristicController`, or any call site's `ChooseCard` invocation.

> Scope boundary: this table is Part A (the history plumbing) only. The
> `PlayConsole` changes needed to *measure* the smart engine (a `SmartAi` seat
> kind and the seed-sweep `--benchmark` subcommand) are separate harness work,
> specified in `smart-heuristic.md` → "Part C: the benchmark harness". Part A
> touches no `PlayConsole` file; Part C touches `PlayConsole/Cli.cs` and adds
> `PlayConsole/Benchmark.cs` but no Core file beyond what Part A already lists.

## Responses to the design review

Second revision pass resolving the review in `.agents/tasks/design-review.md`
(indexed by the `id`s in `.agents/tasks/design-review.json`). The review
confirmed the Part A plumbing is "sound and verified end-to-end"; only two NITs
touch this document (the HIGH/MEDIUM findings concern the engine spec / Part C
benchmark and are answered in `smart-heuristic.md`):

- **8 (NIT) — `AddCompletedTrick(Trick)` couples the accumulator to the concrete
  `Trick`. Addressed.** Signature changed to
  `AddCompletedTrick(IReadOnlyList<PlayedCard> plays)`; it only ever read
  `trick.Plays` (already that type on `ITrickContext`). Both drivers now pass
  `trick.Plays` / `_currentTrick.Plays`. `RoundHistory` no longer depends on the
  sealed `Trick`, and the unit test can fold hand-built play lists. The
  "Validation of inputs" and "Testability" sections are updated to match.
- **10 (NIT) — Testability count formula mis-stated. Addressed.** Restated as
  `context.History.PlayedCards.Count == PlayerCount * (K − 1)` at the start of
  1-based trick K (each completed trick contributes exactly `PlayerCount`
  plays), replacing the ambiguous "sum of participants × (K−1)".

Finding 9 (a README information-model wording fix — the row now reads "every
card played, and who played/won it", matching `IRoundHistory.PlayedCards`) was
applied directly to `docs/ai/README.md`. The "Files changed" table remains free
of `PlayConsole` edits and points to `smart-heuristic.md` → Part C for the
harness wiring (now `RoundEngine`-driven per finding 1), so the two docs agree on
which layer owns the benchmark changes. No finding was backlogged or rejected.
