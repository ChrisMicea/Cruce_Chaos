using System.Collections.Generic;

namespace CruceChaos.Core.Game
{
    /// <summary>
    /// Read-only view of every card played so far this round, across ALL
    /// completed tricks, in play order (oldest first). Each entry keeps who
    /// played it. This is the public "card-counter" information the high-memory
    /// AI tier consults (see docs/ai/smart-heuristic-partA-design.md).
    ///
    /// It does NOT include the trick currently in progress — those plays live in
    /// <see cref="ITrickContext.Plays"/>. On trick one it is empty.
    /// </summary>
    public interface IRoundHistory
    {
        /// <summary>
        /// Every card played so far this round, in play order (oldest first),
        /// across all COMPLETED tricks. Does NOT include the current trick in
        /// progress. Each entry keeps who played it.
        /// </summary>
        IReadOnlyList<PlayedCard> PlayedCards { get; }
    }

    /// <summary>
    /// Append-only accumulator of the round's completed-trick plays. Owned by
    /// the driver (RoundEngine / GameManager), folded forward after every
    /// resolved trick and injected into the next trick's context. Holds
    /// <see cref="PlayedCard"/> value copies, so a controller reading it through
    /// <see cref="IRoundHistory"/> cannot mutate the record, and it never holds a
    /// reference to any participant's live hand — only cards actually played.
    /// </summary>
    public sealed class RoundHistory : IRoundHistory
    {
        // 24 is a capacity HINT (6 ranks x 4 suits = the full deck), not a
        // bound; the list grows normally if a mode ever plays more cards.
        private readonly List<PlayedCard> _played = new List<PlayedCard>(24);

        public IReadOnlyList<PlayedCard> PlayedCards => _played;

        /// <summary>
        /// Called by the driver AFTER a trick is resolved, once per completed
        /// trick, to fold that trick's plays into the running record. Takes the
        /// plays list (not the concrete <see cref="Trick"/>) so the accumulator
        /// depends only on <see cref="PlayedCard"/>, not on Trick's winner logic;
        /// drivers pass <c>trick.Plays</c>.
        /// </summary>
        public void AddCompletedTrick(IReadOnlyList<PlayedCard> plays)
        {
            foreach (PlayedCard p in plays)
            {
                _played.Add(p);
            }
        }
    }

    /// <summary>
    /// The shared empty-history singleton, used as the default so any
    /// <see cref="Trick"/> created without a driver wiring history (unit tests,
    /// the baseline/greedy paths that never call <c>SetHistory</c>) still returns
    /// a safe, non-null, empty history. The single backing array is
    /// allocation-free and immutable.
    /// </summary>
    public sealed class EmptyRoundHistory : IRoundHistory
    {
        public static readonly EmptyRoundHistory Instance = new EmptyRoundHistory();

        private EmptyRoundHistory()
        {
        }

        public IReadOnlyList<PlayedCard> PlayedCards { get; } = System.Array.Empty<PlayedCard>();
    }
}
