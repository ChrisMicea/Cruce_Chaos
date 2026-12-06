using System.Collections.Generic;
using System.Linq;
using CruceChaos.Core.Cards;
using CruceChaos.Core.Game;

namespace CruceChaos.Core.Players.AI.SmartHeuristic
{
    /// <summary>
    /// A stronger-than-greedy heuristic AI with memory (a "card counter"): it
    /// consults every card played this round via <see cref="ITrickContext.History"/>
    /// plus its own hand to make three decisions greedy gets wrong — it under-bids,
    /// it leads weakly from a winning position, and it cashes off-suit honours while
    /// opponents still hold trump.
    ///
    /// The behaviour is specified in docs/ai/smart-heuristic.md (with the Part A
    /// history plumbing in docs/ai/smart-heuristic-partA-design.md); the rule
    /// letters in the comments below (A.1, B.2, H.2, F.1, G.3, ...) refer to that
    /// doc, which is the source of truth. If the two ever disagree, the doc wins
    /// and this file is the bug.
    ///
    /// No lookahead, no probability, no randomness — fully deterministic for a
    /// given seed (tie-break lowest strength, then lowest points, section E). It
    /// consults nothing hidden: never opponents' current hands, never the draw
    /// pile's contents or order; only cards that have actually appeared (History)
    /// plus its own hand, all public to this AI.
    /// </summary>
    public sealed class SmartHeuristicController : IPlayerController
    {
        // --- Section F: bidding constants (Part C re-tunes; see F.1-F.3) ----

        /// <summary>Flat value of each trump beyond the first (long trump = control).</summary>
        private const int TrumpLengthValue = 18;

        /// <summary>Fraction (percent) of a guarded non-trump honor's points that count.</summary>
        private const int GuardedHonorPercent = 85;

        /// <summary>Safety margin (points) required above 33×S before bidding S.</summary>
        private const int SafetyMargin = 1;

        /// <summary>Full value credited for a trump marriage (always announceable).</summary>
        private const int MarriageTrumpValue = 40;

        /// <summary>Face value of a non-trump marriage (credited at the discount below).</summary>
        private const int MarriageSideValue = 20;

        /// <summary>Realization discount (percent) applied to a non-trump marriage.</summary>
        private const int MarriageSidePercent = 50;

        /// <summary>The number of ranks in a suit (fixed deck: 6 ranks × 4 suits).</summary>
        private const int TrumpInDeck = 6;

        // ===================================================================
        // F. Bidding — fix the under-bidding
        // ===================================================================

        /// <summary>
        /// Section F: estimate hand strength as if the longest suit were trump
        /// (which the AI then declares via DeclareTrump, so bid and trump agree),
        /// counting marriages (F.1) and weighting trump length / guarded honours
        /// more aggressively than greedy (F.2), with a thinner safety margin
        /// (F.3). Honest: no peeking (bidding happens before any card is played).
        /// </summary>
        public Bid PlaceBid(RoundParticipant self, BiddingContext context)
        {
            IReadOnlyList<Card> hand = self.Hand.Cards;
            if (hand.Count == 0)
            {
                return Bid.Pass;
            }

            // F.1: candidate trump = longest suit (tie-break most points).
            Suit candidateTrump = LongestSuit(hand);

            int score = ScoreHand(hand, candidateTrump);

            // F.3: highest S whose 33*S is cleared by the (thin) safety margin.
            int bestS = 0;
            for (int s = 1; s <= context.MaxBid; s++)
            {
                if (score >= (33 * s) + SafetyMargin)
                {
                    bestS = s;
                }
            }

            // F.4: respect the current high bid; pass if we can't justify a
            // legal raise.
            if (bestS < context.MinLegalBid)
            {
                return Bid.Pass;
            }

            return Bid.Of(bestS);
        }

        /// <summary>
        /// F.2: a static expected-capture estimate, in points. Same frame as
        /// greedy (trump length + guarded honours), but with the F.2 defaults and
        /// an additive marriage term (F.1).
        /// </summary>
        private static int ScoreHand(IReadOnlyList<Card> hand, Suit trump)
        {
            int score = 0;

            int trumpCount = hand.Count(c => c.Suit == trump);
            if (trumpCount > 1)
            {
                score += (trumpCount - 1) * TrumpLengthValue;
            }

            foreach (Card c in hand)
            {
                bool isHonor = c.Rank == Rank.Ace || c.Rank == Rank.Ten;
                if (!isHonor)
                {
                    continue;
                }

                if (c.Suit == trump)
                {
                    score += c.Points; // trump honor: counts fully
                }
                else
                {
                    // Non-trump honor counts partially, and only if guarded
                    // (at least one other card of its suit to back it).
                    bool guarded = hand.Count(o => o.Suit == c.Suit) >= 2;
                    if (guarded)
                    {
                        score += (c.Points * GuardedHonorPercent) / 100;
                    }
                }
            }

            // F.1: count marriages into hand strength. A trump marriage is banked
            // in full (the bid winner always opens on trump, so it is always
            // announceable); a non-trump marriage is credited at a 50% discount
            // (it pays only if the AI later wins a lead in that suit to announce).
            foreach (Suit suit in AllSuits())
            {
                if (!HasMarriage(hand, suit))
                {
                    continue;
                }

                score += suit == trump
                    ? MarriageTrumpValue
                    : (MarriageSideValue * MarriageSidePercent) / 100;
            }

            return score;
        }

        // ===================================================================
        // Card play dispatch
        // ===================================================================

        public Card ChooseCard(RoundParticipant self, IReadOnlyList<Card> legalMoves, ITrickContext context)
        {
            // Leading: no card has been led, so we pick the suit (sections B/H).
            if (context.IsEmpty)
            {
                return ChooseLead(self, legalMoves, context);
            }

            // Following: a card has been led, decide whether we can win (A).
            return ChooseFollow(self, legalMoves, context);
        }

        // ===================================================================
        // A. When FOLLOWING
        // ===================================================================

        private static Card ChooseFollow(RoundParticipant self, IReadOnlyList<Card> legalMoves, ITrickContext context)
        {
            Suit? trump = context.Trump;

            // Strength of the winning card so far, within the contested suit.
            // Contested suit = trump if any trump is on the table, else led suit.
            bool trumpOnTable = trump.HasValue && context.Plays.Any(p => p.Card.Suit == trump.Value);
            Suit contested = trumpOnTable ? trump.Value : context.LedSuit;
            int bestOnTable = context.Plays
                .Where(p => p.Card.Suit == contested)
                .Select(p => p.Card.Strength)
                .DefaultIfEmpty(-1)
                .Max();

            // A.1: which of my legal moves would actually win the trick?
            List<Card> winners = legalMoves
                .Where(c => WouldWin(c, contested, bestOnTable, trump, trumpOnTable))
                .ToList();

            if (winners.Count > 0)
            {
                // A.2: win as cheaply as possible — lowest strength that still
                // wins (tie-break lowest points, section E). Unchanged from
                // greedy: no memory refinement when winning (the doc keeps the
                // "no lookahead" claim honest).
                return winners
                    .OrderBy(c => c.Strength)
                    .ThenBy(c => c.Points)
                    .First();
            }

            // A.3: cannot win — dump. Base greedy ordering: lowest points, then
            // non-trump before trump, then lowest strength.
            List<Card> dumpOrdered = legalMoves
                .OrderBy(c => c.Points)
                .ThenBy(c => IsTrump(c, trump) ? 1 : 0)
                .ThenBy(c => c.Strength)
                .ToList();

            // A.3 memory refinement (tie-break only; gated on DrawPileCount == 0).
            // While the pile still has cards the outstanding universe is not
            // fixed, so fall back to plain greedy dump ordering.
            if (context.DrawPileCount != 0)
            {
                return dumpOrdered[0];
            }

            // The best greedy dump and every card tied with it on (points,
            // trump-class, strength). Among those ties, prefer a card from a
            // "dead suit" — a non-trump suit the AI can never win — as the safest
            // to shed, keeping cards that are or may become boss.
            Card best = dumpOrdered[0];
            List<Card> tied = dumpOrdered
                .Where(c => c.Points == best.Points
                            && (IsTrump(c, trump) ? 1 : 0) == (IsTrump(best, trump) ? 1 : 0)
                            && c.Strength == best.Strength)
                .ToList();

            if (tied.Count <= 1)
            {
                return best;
            }

            // Following-time seenTrump folds the current trick's plays (A.3).
            IReadOnlyList<Card> ownHand = self.Hand.Cards;
            List<Card> seenWithTrick = HistoryCards(context)
                .Concat(context.Plays.Select(p => p.Card))
                .ToList();
            int oppTrump = trump.HasValue
                ? OppTrump(ownHand, seenWithTrick, trump.Value)
                : 0;

            if (oppTrump > 0)
            {
                // Prefer shedding from a dead suit among the equal-ranked dumps;
                // Cast to nullable so "no dead-suit card found" is unambiguous
                // (default(Card) is a real card — the Nine of Green — so a plain
                // FirstOrDefault could not be distinguished from a genuine hit).
                Card? deadSuitDump = tied
                    .Where(c => !IsTrump(c, trump) && IsDeadSuit(c.Suit, ownHand, seenWithTrick))
                    .Cast<Card?>()
                    .FirstOrDefault();
                if (deadSuitDump.HasValue)
                {
                    return deadSuitDump.Value;
                }
            }

            return best;
        }

        /// <summary>
        /// Would playing <paramref name="candidate"/> become the new winning
        /// card, given the best card of the contested suit currently on the
        /// table? (Identical to greedy's rule.)
        /// </summary>
        private static bool WouldWin(Card candidate, Suit contested, int bestOnTable, Suit? trump, bool trumpOnTable)
        {
            if (trumpOnTable)
            {
                return IsTrump(candidate, trump) && candidate.Strength > bestOnTable;
            }

            if (IsTrump(candidate, trump))
            {
                return true;
            }

            return candidate.Suit == contested && candidate.Strength > bestOnTable;
        }

        /// <summary>
        /// A.3 dead-suit predicate: a NON-trump suit where every card the AI
        /// holds in it is lower-strength than some outstanding card of that suit
        /// (a card in neither own hand nor the seen set). Cards in a dead suit can
        /// never win, so they are the safest to shed.
        /// </summary>
        private static bool IsDeadSuit(Suit suit, IReadOnlyList<Card> ownHand, IReadOnlyList<Card> seen)
        {
            List<Card> mine = ownHand.Where(c => c.Suit == suit).ToList();
            if (mine.Count == 0)
            {
                return false;
            }

            foreach (Card mineCard in mine)
            {
                // Is there an outstanding (unseen, not-mine) card of this suit
                // that outranks this one? If every one of my cards is beaten by
                // some outstanding card, the suit is dead.
                bool beaten = OutstandingRanks(suit, ownHand, seen)
                    .Any(r => (int)r > mineCard.Strength);
                if (!beaten)
                {
                    return false;
                }
            }

            return true;
        }

        // ===================================================================
        // B / H. When LEADING
        // ===================================================================

        private static Card ChooseLead(RoundParticipant self, IReadOnlyList<Card> legalMoves, ITrickContext context)
        {
            Suit? trump = context.Trump;
            IReadOnlyList<Card> ownHand = self.Hand.Cards;
            int drawPileCount = context.DrawPileCount;

            List<Card> nonTrump = legalMoves.Where(c => !IsTrump(c, trump)).ToList();

            // Draw phase (pile not empty): card-counting leads are disabled (the
            // outstanding universe is not fixed). Use greedy's draw-phase banking
            // (B.1) / all-trump fallback (B.4) exactly.
            // Also: if the lead is restricted (e.g. a forced opening trump, or an
            // announced-marriage lead), legalMoves is already pre-filtered and the
            // smart leads below cannot apply, so fall through to greedy.
            if (drawPileCount > 0)
            {
                return GreedyLead(legalMoves, nonTrump, trump, drawPileCount);
            }

            // Leading-time seenTrump = trumps in History (current trick is empty).
            List<Card> seen = HistoryCards(context).ToList();

            // H. Pull trumps if in control and opponents not yet void.
            if (trump.HasValue)
            {
                Card? pull = TryPullTrump(legalMoves, ownHand, seen, trump.Value);
                if (pull.HasValue)
                {
                    return pull.Value;
                }
            }

            // B.2. Lead a guaranteed winner (unruffable boss), if we hold one.
            Card? boss = TryBossLead(legalMoves, ownHand, seen, trump);
            if (boss.HasValue)
            {
                return boss.Value;
            }

            // B.3 fallback: greedy leads (cheap probe / all-trump fallback).
            return GreedyLead(legalMoves, nonTrump, trump, drawPileCount);
        }

        /// <summary>
        /// Greedy's leading rule, identical to GreedyHeuristicController's
        /// ChooseLead: B.4 all-trump fallback, B.1 draw-phase banking
        /// (highest-points non-trump while the pile has cards), else B.2 cheap
        /// probe (lowest-points non-trump). Used as the smart engine's fallback
        /// and during the draw phase.
        /// </summary>
        private static Card GreedyLead(IReadOnlyList<Card> legalMoves, List<Card> nonTrump, Suit? trump, int drawPileCount)
        {
            // B.4: hand (or legal set) is all trump — lead the lowest-points
            // trump (then lowest strength); least damaging forced trump lead.
            if (nonTrump.Count == 0)
            {
                return legalMoves
                    .OrderBy(c => c.Points)
                    .ThenBy(c => c.Strength)
                    .First();
            }

            // B.1: draw-phase banking — lead the highest-points non-trump
            // (tie-break highest strength) while the pile still has cards.
            if (drawPileCount > 0)
            {
                return nonTrump
                    .OrderByDescending(c => c.Points)
                    .ThenByDescending(c => c.Strength)
                    .First();
            }

            // B.2: normal cheap probe — lowest-points non-trump (tie-break
            // lowest strength).
            return nonTrump
                .OrderBy(c => c.Points)
                .ThenBy(c => c.Strength)
                .First();
        }

        /// <summary>
        /// H: if the AI holds trump control and opponents are not yet void of
        /// trump, return the highest trump it holds (strongest first) to strip
        /// them. Returns null if not in control, opponents void, or a pull would
        /// break control. Leading-time count: seenTrump = History only.
        /// </summary>
        private static Card? TryPullTrump(IReadOnlyList<Card> legalMoves, IReadOnlyList<Card> ownHand, IReadOnlyList<Card> seen, Suit trump)
        {
            // The trump the AI is about to lead still counts in selfTrump, so
            // oppTrump is computed before playing (History excludes the in-progress
            // trick, which is empty when leading).
            int oppTrump = OppTrump(ownHand, seen, trump);

            // H.3: stop pulling when opponents are void.
            if (oppTrump == 0)
            {
                return null;
            }

            // H.1: trump control = selfTrump > oppTrump AND myHighestTrump
            // outranks every trump an opponent could hold.
            if (!HasTrumpControl(ownHand, seen, trump, out Card myHighestTrump))
            {
                return null; // H.4: not in control — do not pull.
            }

            // The highest trump must be legal to lead (it is, when leading with
            // no restriction, but guard against a restricted legal set).
            if (!legalMoves.Contains(myHighestTrump))
            {
                return null;
            }

            // H.3: stop if pulling the top trump would break control — i.e. after
            // removing it, the AI would no longer hold the top trump in play.
            List<Card> afterPull = ownHand.Where(c => c != myHighestTrump).ToList();
            List<Card> seenAfter = seen.Concat(new[] { myHighestTrump }).ToList();
            int oppTrumpAfter = OppTrump(afterPull, seenAfter, trump);
            if (oppTrumpAfter > 0)
            {
                // Opponents would still hold trump after this pull; make sure we
                // still top them, else handing the lead back is worse.
                if (!HoldsTopTrump(afterPull, seenAfter, trump))
                {
                    return null;
                }
            }

            return myHighestTrump;
        }

        /// <summary>
        /// B.2: among the AI's legal unruffable bosses, lead the one that banks
        /// the most points; tie-break by most follow-up winners in the suit, then
        /// determinism (E). A trump boss is cashed here only after pulling (H) is
        /// complete, which is guaranteed because H is tried first in ChooseLead.
        /// Returns null if no legal unruffable boss exists.
        /// </summary>
        private static Card? TryBossLead(IReadOnlyList<Card> legalMoves, IReadOnlyList<Card> ownHand, IReadOnlyList<Card> seen, Suit? trump)
        {
            int oppTrump = trump.HasValue ? OppTrump(ownHand, seen, trump.Value) : 0;

            List<Card> bosses = legalMoves
                .Where(c => IsUnruffableBoss(c, ownHand, seen, trump, oppTrump))
                .ToList();

            if (bosses.Count == 0)
            {
                return null;
            }

            return bosses
                .OrderByDescending(c => c.Points)
                .ThenByDescending(c => FollowUpWinners(c, ownHand, seen, trump, oppTrump))
                .ThenBy(c => c.Strength)
                .ThenBy(c => c.Points)
                .First();
        }

        /// <summary>
        /// A card the AI holds is a BOSS when it is the highest of its suit not
        /// yet played (no higher rank of that suit is outstanding). A boss is
        /// UNRUFFABLE when it is trump, or when no opponent could hold a trump
        /// (oppTrump == 0). Only unruffable bosses are guaranteed trick winners.
        /// </summary>
        private static bool IsUnruffableBoss(Card card, IReadOnlyList<Card> ownHand, IReadOnlyList<Card> seen, Suit? trump, int oppTrump)
        {
            if (!IsBoss(card, ownHand, seen))
            {
                return false;
            }

            if (IsTrump(card, trump))
            {
                return true; // a trump boss is always unruffable.
            }

            // A non-trump boss is unruffable only when no opponent holds trump.
            return oppTrump == 0;
        }

        /// <summary>
        /// Is <paramref name="card"/> the highest card of its suit not yet played?
        /// i.e. every higher rank of that suit is either in the AI's own hand or
        /// in the seen set (no higher rank is outstanding-and-unseen).
        /// </summary>
        private static bool IsBoss(Card card, IReadOnlyList<Card> ownHand, IReadOnlyList<Card> seen)
        {
            return !OutstandingRanks(card.Suit, ownHand, seen)
                .Any(r => (int)r > card.Strength);
        }

        /// <summary>
        /// B.2 tie-break: the count of OTHER cards the AI holds in the same suit
        /// that are themselves currently unruffable bosses after removing the led
        /// card (i.e. the next card down is still the highest of its suit not yet
        /// played and still unruffable). More follow-up winners keeps the lead.
        /// </summary>
        private static int FollowUpWinners(Card led, IReadOnlyList<Card> ownHand, IReadOnlyList<Card> seen, Suit? trump, int oppTrump)
        {
            List<Card> afterLead = ownHand.Where(c => c != led).ToList();
            List<Card> seenAfter = seen.Concat(new[] { led }).ToList();

            return afterLead
                .Count(c => c.Suit == led.Suit
                            && IsUnruffableBoss(c, afterLead, seenAfter, trump, oppTrump));
        }

        // ===================================================================
        // Trump counting (Vocabulary)
        // ===================================================================

        /// <summary>
        /// oppTrump = trumpInDeck − selfTrump − seenTrump = the maximum number of
        /// trumps an opponent could still hold. Honest counting keeps this ≥ 0; a
        /// negative value is a counting bug.
        /// </summary>
        private static int OppTrump(IReadOnlyList<Card> ownHand, IReadOnlyList<Card> seen, Suit trump)
        {
            int selfTrump = ownHand.Count(c => c.Suit == trump);
            int seenTrump = seen.Count(c => c.Suit == trump);
            int opp = TrumpInDeck - selfTrump - seenTrump;

            // A negative value is a counting bug (double-counted trumps). Clamp to
            // 0 defensively but this should never fire under honest counting.
            return opp < 0 ? 0 : opp;
        }

        /// <summary>
        /// H.1 / Vocabulary: the AI has trump control ⇔ selfTrump > oppTrump AND
        /// its highest trump outranks every trump an opponent could hold
        /// (myHighestTrump.Strength > maxOppTrumpStrength, −∞ if that set is
        /// empty, i.e. trivially true when oppTrump == 0).
        /// </summary>
        private static bool HasTrumpControl(IReadOnlyList<Card> ownHand, IReadOnlyList<Card> seen, Suit trump, out Card myHighestTrump)
        {
            myHighestTrump = default;
            List<Card> myTrumps = ownHand.Where(c => c.Suit == trump).ToList();
            if (myTrumps.Count == 0)
            {
                return false;
            }

            myHighestTrump = myTrumps.OrderByDescending(c => c.Strength).First();

            int selfTrump = myTrumps.Count;
            int oppTrump = OppTrump(ownHand, seen, trump);
            if (selfTrump <= oppTrump)
            {
                return false;
            }

            return HoldsTopTrump(ownHand, seen, trump);
        }

        /// <summary>
        /// Does the AI's highest trump outrank every trump an opponent could hold?
        /// maxOppTrumpStrength = max strength over trump ranks in neither own hand
        /// nor seen (−∞ if empty → trivially true).
        /// </summary>
        private static bool HoldsTopTrump(IReadOnlyList<Card> ownHand, IReadOnlyList<Card> seen, Suit trump)
        {
            List<Card> myTrumps = ownHand.Where(c => c.Suit == trump).ToList();
            if (myTrumps.Count == 0)
            {
                return false;
            }

            int myHighest = myTrumps.Max(c => c.Strength);

            int maxOppTrumpStrength = OutstandingRanks(trump, ownHand, seen)
                .Select(r => (int)r)
                .DefaultIfEmpty(int.MinValue)
                .Max();

            return myHighest > maxOppTrumpStrength;
        }

        /// <summary>
        /// The ranks of <paramref name="suit"/> that are OUTSTANDING AND UNSEEN,
        /// i.e. in neither the AI's own hand nor the seen set — the ranks an
        /// opponent could still hold. (Distinct from the Vocabulary's
        /// "outstanding", which includes the AI's own unplayed cards; here we want
        /// the "opponents might hold" set.)
        /// </summary>
        private static IEnumerable<Rank> OutstandingRanks(Suit suit, IReadOnlyList<Card> ownHand, IReadOnlyList<Card> seen)
        {
            foreach (Rank r in AllRanks())
            {
                var card = new Card(suit, r);
                bool mine = ownHand.Contains(card);
                bool played = seen.Contains(card);
                if (!mine && !played)
                {
                    yield return r;
                }
            }
        }

        // ===================================================================
        // G. Trump declaration, drafting & marriage announcement
        // ===================================================================

        /// <summary>
        /// G.1: declare the longest suit as trump (tie-break most points) —
        /// identical to greedy, and consistent with the bid heuristic (F).
        /// </summary>
        public Suit DeclareTrump(RoundParticipant self) => LongestSuit(self.Hand.Cards);

        /// <summary>
        /// G.2: draft the highest TRUMP available; if none revealed, the
        /// highest-points card (tie-break highest strength) — identical to greedy.
        /// History is empty during the draft, so the card counter adds nothing.
        /// </summary>
        public Card ChooseDraftCard(RoundParticipant self, IReadOnlyList<Card> available, Suit trump)
        {
            List<Card> trumps = available.Where(c => c.Suit == trump).ToList();
            IReadOnlyList<Card> pool = trumps.Count > 0 ? trumps : available;

            return pool
                .OrderByDescending(c => c.Points)
                .ThenByDescending(c => c.Strength)
                .First();
        }

        /// <summary>
        /// G.3: marriage-announce policy. Announcing is the default good move
        /// (bank the 20/40 before a component card is pulled). Defer ONLY when the
        /// AI has a guaranteed-winning lead this turn AND would still hold one for
        /// the next lead; never strand a marriage.
        ///
        /// NOTE: this is called by the engine BEFORE ChooseCard and only knows the
        /// announce-suit set, not the trick context. It therefore cannot see
        /// History / DrawPileCount here, so it applies the robust, spec-aligned
        /// default: announce (prefer trump marriage, else any). The deferral in
        /// G.3.2 would require trick-context access this interface does not expose
        /// at announce time; announcing-by-default is the spec's stated default
        /// and never strands a marriage (G.3.3).
        /// </summary>
        public Suit? AnnounceMarriage(RoundParticipant self, IReadOnlyList<Suit> available, Suit? trump)
        {
            if (trump.HasValue && available.Contains(trump.Value))
            {
                return trump.Value;  // the 40-point marriage
            }

            return available[0];     // any 20-point marriage
        }

        // ===================================================================
        // Helpers
        // ===================================================================

        private static bool IsTrump(Card card, Suit? trump) => trump.HasValue && card.Suit == trump.Value;

        /// <summary>The suit the hand holds the most of (tie-break most total points).</summary>
        private static Suit LongestSuit(IReadOnlyList<Card> hand) => hand
            .GroupBy(c => c.Suit)
            .OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Sum(c => c.Points))
            .First()
            .Key;

        /// <summary>The cards played in completed tricks this round (History).</summary>
        private static IEnumerable<Card> HistoryCards(ITrickContext context) =>
            context.History.PlayedCards.Select(p => p.Card);

        private static bool HasMarriage(IReadOnlyList<Card> hand, Suit suit) =>
            hand.Any(c => c.Suit == suit && c.Rank == Rank.Three) &&
            hand.Any(c => c.Suit == suit && c.Rank == Rank.Four);

        private static IEnumerable<Suit> AllSuits() =>
            System.Enum.GetValues(typeof(Suit)).Cast<Suit>();

        private static IEnumerable<Rank> AllRanks() =>
            System.Enum.GetValues(typeof(Rank)).Cast<Rank>();
    }
}
