using System;
using System.Linq;
using CruceChaos.Core.Game;
using CruceChaos.Core.Players;
using CruceChaos.Core.Rules;

namespace CruceChaos.PlayConsole
{
    /// <summary>
    /// The AI-vs-AI seed-sweep benchmark (Part C of docs/ai/smart-heuristic.md).
    ///
    /// It drives SINGLE <see cref="RoundEngine"/> rounds (not <c>MatchEngine</c>,
    /// which exposes no per-round <see cref="RoundResult"/>): for each of
    /// <c>seeds</c> seeds × 2 seat orders (opener fixed per role via
    /// <c>startingBidderSeat</c> 0 then 1) it builds the round exactly as
    /// <c>Program.RunSingleRound</c> does, with <c>log: null</c>, verifies the
    /// 120-point checksum, and accumulates per seat role (seat 0 = first/lead,
    /// seat 1 = second) wins / ties / summed CapturedPoints — resolving each
    /// seat's points via <c>result.UnitOf(engine.Participants[seat])</c> (NOT
    /// positional ScoringUnits, whose order is a Dictionary.Values artefact).
    ///
    /// Headless and CI-runnable: depends only on Core and Console.WriteLine.
    /// </summary>
    internal static class Benchmark
    {
        /// <summary>
        /// Parse a <c>--benchmark</c> invocation out of the raw args and run it.
        /// Expected form:
        ///   --benchmark &lt;engineA&gt; &lt;engineB&gt; [--mode 1v1] [--seeds 50] [--raise]
        /// Returns the process exit code (0 = all checksums held).
        /// </summary>
        public static int Run(string[] args)
        {
            int idx = Array.FindIndex(args, a => string.Equals(a, "--benchmark", StringComparison.OrdinalIgnoreCase));
            if (idx < 0 || idx + 2 >= args.Length)
            {
                throw new ArgumentException(
                    "--benchmark needs two engine tokens, e.g. --benchmark s g.");
            }

            SeatKind engineA = Cli.ParseSeatToken(args[idx + 1]);
            SeatKind engineB = Cli.ParseSeatToken(args[idx + 2]);

            string modeStr = GetValue(args, "--mode") ?? "1v1";
            GameMode mode = ParseMode(modeStr);
            if (mode != GameMode.OneVsOne)
            {
                throw new ArgumentException(
                    "--benchmark currently supports --mode 1v1 only (the Smart-heuristic benchmark is 1v1).");
            }

            int seeds = ParseInt(GetValue(args, "--seeds"), 50);
            bool mustRaise = HasFlag(args, "--raise");

            var options = new RuleSetFactory.Options { MustRaiseWhenFollowing = mustRaise };
            MatchConfig match = GameModes.DefaultConfig(mode, options);

            Console.WriteLine(
                $"=== Benchmark: {Label(engineA)} vs {Label(engineB)} " +
                $"({mode}, {seeds} seeds, must-raise {(mustRaise ? "ON" : "off")}) ===\n");

            // Role tallies: index 0 = seat 0 (first/lead), index 1 = seat 1 (second).
            var aWins = new int[2];
            var bWins = new int[2];
            var ties = new int[2];
            var aPts = new long[2];
            var bPts = new long[2];

            bool checksumOk = true;
            int roundsRun = 0;

            for (int seed = 0; seed < seeds; seed++)
            {
                // Two seat orders: engine A in seat 0 (lead), then A in seat 1.
                // "order" is also the fixed opener (startingBidderSeat), so each
                // role's row is a single fixed-opener round, matching greedy.
                for (int order = 0; order < 2; order++)
                {
                    SeatKind seat0Kind = order == 0 ? engineA : engineB;
                    SeatKind seat1Kind = order == 0 ? engineB : engineA;

                    var players = new[] { new Player("Seat0"), new Player("Seat1") };
                    var controllers = new IPlayerController[]
                    {
                        RunConfig.ControllerFor(seat0Kind, "Seat0"),
                        RunConfig.ControllerFor(seat1Kind, "Seat1"),
                    };

                    RuleSet ruleSet = match.DealStrategy == DealStrategy.DrawPilePerTrick
                        ? RuleSetFactory.DrawPileRuleSet(match.RuleOptions)
                        : RuleSetFactory.NoDrawPile(match.RuleOptions);

                    var engine = new RoundEngine(
                        players, controllers, match, ruleSet,
                        seed: seed, log: null, startingBidderSeat: order);
                    RoundResult result = engine.Play();
                    roundsRun++;

                    // 120-point checksum (card points only, marriages excluded).
                    int checksum = result.ScoringUnits.Sum(u => u.CapturedPoints);
                    if (checksum != 120)
                    {
                        checksumOk = false;
                        Console.Error.WriteLine(
                            $"CHECKSUM FAILURE: seed {seed}, order {order}: " +
                            $"CapturedPoints sum to {checksum}, expected 120.");
                        return 2;
                    }

                    // Resolve each seat's captured points through the keyed API,
                    // NOT by positional ScoringUnits (whose order is not a
                    // documented seat order).
                    int seat0Pts = result.UnitOf(engine.Participants[0]).CapturedPoints;
                    int seat1Pts = result.UnitOf(engine.Participants[1]).CapturedPoints;

                    // Which physical seat holds engine A this order?
                    int aSeat = order == 0 ? 0 : 1;
                    int bSeat = order == 0 ? 1 : 0;
                    int aSeatPts = aSeat == 0 ? seat0Pts : seat1Pts;
                    int bSeatPts = bSeat == 0 ? seat0Pts : seat1Pts;

                    // Role row = the seat role engine A occupies this order
                    // (order 0 => A is seat 0 lead; order 1 => A is seat 1).
                    int role = aSeat;
                    aPts[role] += aSeatPts;
                    bPts[role] += bSeatPts;

                    if (aSeatPts > bSeatPts)
                    {
                        aWins[role]++;
                    }
                    else if (bSeatPts > aSeatPts)
                    {
                        bWins[role]++;
                    }
                    else
                    {
                        ties[role]++;
                    }
                }
            }

            PrintTable(engineA, engineB, seeds, aWins, bWins, ties, aPts, bPts);

            Console.WriteLine(
                $"\n{seeds} seeds; each row is {seeds} rounds ({roundsRun} total across both roles); " +
                $"the 120-point checksum {(checksumOk ? "held across all runs." : "FAILED.")}");

            return checksumOk ? 0 : 2;
        }

        /// <summary>
        /// Print the two Markdown tables in greedy-heuristic.md's exact column
        /// layout: one row per seat role (second player, then first player/lead).
        /// </summary>
        private static void PrintTable(
            SeatKind a, SeatKind b, int seeds,
            int[] aWins, int[] bWins, int[] ties, long[] aPts, long[] bPts)
        {
            string aName = Label(a);
            string bName = Label(b);

            Console.WriteLine($"### {aName} vs. {bName} ({seeds} seeds)");
            Console.WriteLine();
            Console.WriteLine($"| {aName} seat          | {aName} wins | {bName} wins | Ties | {aName} avg pts | {bName} avg pts |");
            Console.WriteLine("| ------------------- | ---------- | ----------- | ---- | ------------- | -------------- |");
            // Row order mirrors greedy's table: Second player first, then First.
            Console.WriteLine(Row("Second player      ", 1, aWins, bWins, ties, aPts, bPts, seeds));
            Console.WriteLine(Row("First player (lead)", 0, aWins, bWins, ties, aPts, bPts, seeds));
        }

        private static string Row(
            string label, int role,
            int[] aWins, int[] bWins, int[] ties, long[] aPts, long[] bPts, int seeds)
        {
            long aAvg = (aPts[role] + seeds / 2) / seeds; // rounded to nearest
            long bAvg = (bPts[role] + seeds / 2) / seeds;
            return $"| {label} | {aWins[role],-10} | {bWins[role],-11} | {ties[role],-4} | {aAvg,-13} | {bAvg,-14} |";
        }

        /// <summary>Human-readable engine name for the table headers.</summary>
        private static string Label(SeatKind kind) => kind switch
        {
            SeatKind.SmartAi => "Smart",
            SeatKind.GreedyAi => "Greedy",
            SeatKind.FirstLegalAi => "Baseline",
            SeatKind.Human => "Human",
            _ => kind.ToString(),
        };

        // ---- tiny arg helpers (local to keep Benchmark self-contained) ----

        private static GameMode ParseMode(string s) => s.Trim().ToLowerInvariant() switch
        {
            "1v1" => GameMode.OneVsOne,
            "2v2" => GameMode.TwoVsTwo,
            "2v2draft" => GameMode.TwoVsTwoDraft,
            "1v1v1" => GameMode.OneVsOneVsOne,
            "ffa4" => GameMode.FourPlayerIndividual,
            _ => throw new ArgumentException($"Unknown mode '{s}'. Use 1v1 | 2v2 | 2v2draft | 1v1v1 | ffa4."),
        };

        private static bool HasFlag(string[] args, string flag) =>
            Array.Exists(args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

        private static string GetValue(string[] args, string key)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        private static int ParseInt(string s, int dflt) =>
            int.TryParse((s ?? string.Empty).Trim(), out int v) ? v : dflt;
    }
}
