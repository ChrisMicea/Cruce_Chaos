# Cruce Chaos — Rules

The complete, authoritative rules as implemented in this game.

This document is the single source of truth for gameplay. It is derived from
the game engine in `Assets/_Project/Scripts/Core/`; if code and this doc ever
disagree, one of them is a bug — fix the mismatch, don't let them drift.

> A Romanian translation is available in [`RULES_ro.md`](RULES_ro.md).

---

## 1. The deck

A 24-card deck (the Hungarian-suited "Cruce" pack). Four suits, six ranks each.

### Suits

The engine renames the traditional suits. Both names are given so the doc
matches the art and the reference material:

| In-game name | Romanian / traditional | Season |
|---|---|---|
| Red   | Roșu   | Spring (primăvara) |
| Bell  | Dubă   | Summer (vara) |
| Green | Verde  | Autumn (toamna) |
| Acorn | Ghindă | Winter (iarna) |

No suit outranks another by default; the only privileged suit is the **trump**
of the round (see §5).

### Ranks — points vs. strength

Every rank has two independent numbers that players must not confuse:

- **Points** — what the card is worth toward your score when you capture it.
- **Strength** — how the card wins tricks (higher strength beats lower strength
  within the same suit).

| Rank  | Points | Strength (trick power) |
|-------|:------:|:----------------------:|
| Ace   | 11     | highest |
| Ten   | 10     | 2nd |
| Four  | 4      | 3rd |
| Three | 3      | 4th |
| Two   | 2      | 5th |
| Nine  | 0      | lowest |

So the trick-taking order within a suit is **Ace > Ten > Four > Three > Two >
Nine**.

**Total points in the deck: 120** = 4 suits × (11 + 10 + 4 + 3 + 2 + 0).

---

## 2. Game modes

A match is one of four modes, chosen from the menu. Each fixes the player
count, team layout, and how cards are dealt for the whole match.

| Mode | Players | Teams | Cards dealt each | Leftover handling |
|---|:---:|---|:---:|---|
| **1v1** | 2 | individual | 8 | **Draw pile** — 8 cards left face-down; everyone draws one after each trick until the pile is empty |
| **2v2 Classic** | 4 | 2 teams (seats across the table: 0&2 vs 1&3) | 6 | **All dealt** — no leftover |
| **2v2 Draft** ("with surprises") | 4 | 2 teams (0&2 vs 1&3) | 5 | **Reveal & draft** — 4 leftover revealed face-up; each player drafts one (see §6) |
| **1v1v1** | 3 | individual (free-for-all) | 7 | **Reveal & draft** — 3 leftover revealed; each player drafts one |

Teams in 2v2 are the two seats **opposite** each other, so partners face each
other across the table and the turn order alternates between the teams.

A round plays out as: **Deal → Bidding → Trump declaration → (draft, if any) →
play all tricks → scoring.**

---

## 3. Bidding

After the deal, players bid for the right to name trump and to take on a
**contract** — a promise to score a certain number of victory points that
round.

### How a bid works

- A bid is a whole number from **1 to 6** (6 is the configured ceiling), or a
  **pass**.
- Bidding goes **once around the table, clockwise**, starting from that round's
  opener. Each seat acts **exactly once**: it either passes or names a number
  **higher than the current high bid**. The highest bid wins and becomes the
  contract.
- The opener rotates each round (round 1 opens at seat 0, round 2 at seat 1,
  and so on) so no seat keeps the opening advantage.

### If everyone passes — the forced 1

If every seat passes, the **last seat to pass** is forced into a contract of
**1** and must play it out.

### What a contract means (the 33-point rule)

A bid of **S** is a promise to earn at least **S victory points** that round,
where victory points are won in blocks of **33 card points**:

> **victory points earned = (captured card points + marriage bonuses) ÷ 33**,
> rounded down.

So 0–32 points = 0 VP, 33–65 = 1 VP, 66–98 = 2 VP, … up to 6 VP for 198+ of
the 200 obtainable points in a round (120 card points + up to 80 in marriages).
To stand a realistic chance at a high contract you need marriages (§7).

---

## 4. Declaring trump

The bid winner **chooses the trump suit** for the round, before any card is
played. Trump is public and fixed for the whole round.

---

## 5. Playing a trick

The bid winner leads the first trick. Each trick, every player plays one card
in clockwise order; the winner takes all the cards in it (for their captured
points) and leads the next trick.

### Who wins a trick

- If **any trump** was played, the **highest-strength trump** wins — trump
  beats every non-trump regardless of the led suit.
- Otherwise, the **highest-strength card of the led suit** wins. Off-suit,
  non-trump cards cannot win; they are just discards.

(Strength order within a suit: Ace > Ten > Four > Three > Two > Nine, from §1.)

### What you are allowed to play

The obligations, in priority order:

1. **Opening lead must be trump.** On the very first card of the round, the bid
   winner must lead a trump card. (Only then — every later lead is free.)
2. **Follow the led suit.** If you are not leading and you hold any card of the
   led suit, you must play the led suit.
3. **Trump if you can't follow.** If you cannot follow the led suit but you hold
   trump, you must play a trump. If you hold neither the led suit nor trump, you
   may play anything (a discard).
4. **Announced-marriage lead.** If you are leading *and* announcing a marriage
   this turn, your lead must be the Three or Four of the announced suit (§7).

### Optional rule: "must beat" (over-raise)

An optional, menu-toggled rule (`MustRaiseWhenFollowing`, **off by default**):

- When enabled, you must not merely follow the contested suit — you must play a
  card **stronger than the highest card of that suit already on the table**, if
  you hold one.
- It applies to whichever suit is contested: normally "beat the highest led-suit
  card," and when you're forced to trump, "over-trump the highest trump on the
  table."
- If you cannot beat it, the requirement is lifted for that play (you may play
  any card of the contested suit).

### The draw phase (1v1 only)

In 1v1 there is a face-down draw pile. **While the pile still has cards, the
follow-suit and trump obligations are suspended** — you may play any card you
like (except the opening-lead-trump and announced-marriage rules, which still
apply). After each trick, every player draws one card (trick winner first) to
refill to 8. Once the pile is empty, the normal follow-suit/trump obligations
(§5, rules 1–3) kick in for the remaining tricks.

---

## 6. The draft (2v2 Draft and 1v1v1)

In the two "reveal & draft" modes, after trump is declared the leftover cards
are turned **face-up** in the middle (public information). Then, starting with
the **bid winner** and going clockwise, each player **drafts exactly one** card
into their hand, until the leftover is used up (there are exactly as many
leftover cards as players). Because trump is already known, drafting is a real
decision — you can grab a high trump or a point card you need for your contract.

---

## 7. Marriages (anunțări / "căsătorii")

A **marriage** is holding the **Three and Four of the same suit**. You announce
it to earn bonus points.

- You announce **only when leading a trick**, by leading the Three *or* the Four
  of that suit (the engine then requires your lead to be one of those two cards
  — §5 rule 4).
- **Bonus: 40 points** if the marriage is in the **trump** suit, **20 points**
  otherwise.
- The bonus is added to your side's point total for the round, so it counts
  toward making the contract (it's included in the ÷33 victory-point math).
- On the **opening lead**, since the lead must be trump, only a **trump
  marriage** can be announced there.

---

## 8. Scoring a round

At the end of a round (all hands empty), each side converts its collected
points into victory points and adjusts its match score.

For each team/player, let **earned = (captured card points + marriage bonuses)
÷ 33** (rounded down, §3):

- **Non-bidding sides** always **add** their `earned` victory points.
- **The bidding side:**
  - If `earned ≥ bid` — contract **made** — it **adds** `earned`.
  - If `earned < bid` — contract **missed** — it **subtracts the bid value**
    (not what it earned). Overbidding is punished.

Worked example (bid = 3):
- Bidder captures 140 points → earned = 140÷33 = 4 ≥ 3 → **+4**.
- Bidder captures 90 points → earned = 90÷33 = 2 < 3 → contract missed → **−3**.
- A non-bidding opponent who captured 34 points → earned = 1 → **+1**.
- A non-bidding opponent who captured 25 points → earned = 0 → **+0**.

In 2v2, teammates' points are pooled into one team total before the ÷33.

---

## 9. Winning the match

Rounds repeat until the match ends.

- The match ends when the **leading side reaches the target score (11) AND
  leads the runner-up by at least 2 points**.
- If the leader is at/above 11 but only 1 ahead, play continues until someone
  opens a 2-point gap at or above the target.

> **House rule (target & margin).** We use a target of **11** with a **2-point
> clear-lead** requirement.

---

## Appendix — quick reference

**Strength (trick power), high→low:** Ace, Ten, Four, Three, Two, Nine
**Points:** Ace 11, Ten 10, Four 4, Three 3, Two 2, Nine 0 (deck total 120)
**Bid range:** 1–6 · **Victory point:** every 33 points · **Match target:** 11 (win by 2)
**Marriage:** 3+4 same suit · +40 trump / +20 other
**Trick winner:** highest trump, else highest card of the led suit
**Play obligation:** opening lead trump → follow suit → trump if void → (optional) must beat