using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.UI;

namespace TheDeucesDeck.Tests.EditMode
{
    /// <summary>
    /// DEUCED pairs may be created only in the initial draft and while hands
    /// are replenished after an attack. Nothing else may link cards.
    /// </summary>
    public class DeucedCreationTests
    {
        private const int Games = 300;

        /// <summary>One move in a random game, with the pairs that existed around it.</summary>
        private sealed class Step
        {
            public string Name;
            public GameMove Move;
            public IReadOnlyList<GameEvent> Events;
            public TableSnapshot TableBefore;
            public Dictionary<int, string> PairsBefore;
            public Dictionary<int, string> PairsAfter;
            public int DrawPileBefore;
            public int DrawPileAfter;

            public GameEvent AttackEnded =>
                Events.FirstOrDefault(e => e.Type == GameEventType.AttackEnded);

            public IEnumerable<GameEvent> CardMoves(bool afterAttackEnded) => Events
                .SkipWhile(e => afterAttackEnded && e.Type != GameEventType.AttackEnded)
                .TakeWhile(e => afterAttackEnded || e.Type != GameEventType.AttackEnded)
                .Where(e => e.Type == GameEventType.CardMoved);

            public IEnumerable<int> CreatedPairs => PairsAfter.Keys.Except(PairsBefore.Keys);
        }

        private static IEnumerable<Step> RandomSteps()
        {
            for (int seed = 0; seed < Games; seed++)
            {
                var random = new Random(seed);
                GameSession session = GameSession.CreateNew(seed);
                for (int i = 1; !session.IsGameOver; i++)
                {
                    GameMove move = ChooseMove(session, random, preferPairs: seed % 2 == 1);
                    var step = new Step
                    {
                        Name = $"Seed {seed}, move {i} ({move})",
                        Move = move,
                        TableBefore = session.CaptureTable(),
                        PairsBefore = Pairs(session),
                        DrawPileBefore = session.DrawPileCount
                    };
                    step.Events = session.Play(move);
                    step.PairsAfter = Pairs(session);
                    step.DrawPileAfter = session.DrawPileCount;
                    yield return step;
                }
            }
        }

        // Purely random games almost never fight DEUCED against DEUCED and then
        // fail a HEX, so half of the games look for that.
        private static GameMove ChooseMove(GameSession session, Random random, bool preferPairs)
        {
            IReadOnlyList<GameMove> moves = session.LegalMoves;
            if (preferPairs)
            {
                var preferred = new[]
                {
                    new[] { GameMoveType.AttackWithPair, GameMoveType.DefendWithPair },
                    new[] { GameMoveType.Hex },
                    new[] { GameMoveType.AttackWithCard, GameMoveType.DefendWithCard }
                };
                foreach (GameMoveType[] types in preferred)
                {
                    GameMove[] matching = moves.Where(m => types.Contains(m.Type)).ToArray();
                    if (matching.Length > 0)
                        return matching[random.Next(matching.Length)];
                }
            }
            return moves[random.Next(moves.Count)];
        }

        // Every linked pair, on the table or in hand, with the cards it joins.
        private static Dictionary<int, string> Pairs(GameSession session) =>
            session.TablePairs.Concat(session.HandPairs).ToDictionary(
                pair => pair.Id, pair => $"{pair.FirstHalf} + {pair.SecondHalf}");

        private static bool IsPair(CardLocation? location) =>
            location.Value.Zone is CardZone.TablePair or CardZone.HandPair;

        [Test]
        public void InitialDraft_CreatesExactlyFourPairs()
        {
            for (int seed = 0; seed < Games; seed++)
            {
                GameSession session = GameSession.CreateNew(seed);
                Assert.That(session.TablePairs.Count, Is.EqualTo(4));
                Assert.That(session.HandPairs.Count, Is.EqualTo(0));
            }
        }

        [Test]
        public void NoMove_CreatesAPairWhileTheAttackIsStillGoing()
        {
            foreach (Step step in RandomSteps())
            {
                if (step.AttackEnded == null && step.CreatedPairs.Any())
                    Assert.Fail($"{step.Name} created a pair during an attack.");

                // Covers the part of a final move before replenishment too.
                if (step.CardMoves(afterAttackEnded: false)
                    .Any(e => IsPair(e.To) && !IsPair(e.From)))
                    Assert.Fail($"{step.Name} linked cards before the attack had ended.");
            }
        }

        [Test]
        public void Hex_NeverCreatesAPairItself()
        {
            // Whether HEX worked, for each HEX played with no DEUCED pair left.
            var resultsWithoutPairs = new List<bool>();
            foreach (Step step in RandomSteps().Where(s => s.Move.Type == GameMoveType.Hex))
            {
                bool succeeded = step.Events
                    .Single(e => e.Type == GameEventType.HexResolved).Succeeded.Value;
                if (step.PairsBefore.Count == 0)
                {
                    resultsWithoutPairs.Add(succeeded);
                    if (step.AttackEnded?.Table.UnplayedPairs.Count > 0)
                        Assert.Fail($"{step.Name} showed a new pair before replenishment.");
                }
                if (step.AttackEnded == null && step.DrawPileAfter != step.DrawPileBefore)
                    Assert.Fail($"{step.Name} drew cards during an attack.");
            }

            Assert.That(resultsWithoutPairs, Does.Contain(true));
            Assert.That(resultsWithoutPairs, Does.Contain(false));
        }

        [Test]
        public void Replenishment_TopsUpToFourPairsFromTheDeckWhileItLasts()
        {
            int toppedUp = 0, limitedByDeck = 0;
            foreach (Step step in RandomSteps().Where(s => s.AttackEnded != null))
            {
                List<GameEvent> linked = step.CardMoves(afterAttackEnded: true)
                    .Where(e => IsPair(e.To)).ToList();
                if (linked.Any(e => e.From.Value.Zone != CardZone.DrawPile))
                    Assert.Fail($"{step.Name} linked cards that did not come from the deck.");
                if (linked.Count != 2 * step.CreatedPairs.Count())
                    Assert.Fail($"{step.Name} created {step.CreatedPairs.Count()} pairs.");

                // Pairs on the table or in hand that were left over count too.
                int created = step.CreatedPairs.Count();
                int missing = 4 - (step.PairsAfter.Count - created);
                if (created != Math.Min(missing, step.DrawPileBefore / 2))
                    Assert.Fail($"{step.Name} created {created} of {missing} missing pairs " +
                        $"with {step.DrawPileBefore} cards in the deck.");
                if (created > 0)
                    toppedUp++;
                if (created < missing)
                    limitedByDeck++;
            }
            Assert.That(toppedUp, Is.GreaterThan(0));
            Assert.That(limitedByDeck, Is.GreaterThan(0));
        }

        [Test]
        public void ExistingPairs_NeverChangeTheirCards()
        {
            foreach (Step step in RandomSteps())
                foreach (KeyValuePair<int, string> pair in step.PairsAfter)
                    if (step.PairsBefore.TryGetValue(pair.Key, out string cards) && cards != pair.Value)
                        Assert.Fail($"{step.Name} changed pair {pair.Key}.");
        }

        // Taking cards splits every DEUCED pair that was played, including both
        // pairs of an unsettled fight. Pairs that were not played stay linked.
        [Test]
        public void TakingCards_GivesTheDefenderBothHalvesOfEveryPlayedPair()
        {
            int singlePairs = 0, failedHexesDuringFights = 0;
            foreach (Step step in RandomSteps().Where(s => s.AttackEnded != null))
            {
                TableSnapshot final = step.AttackEnded.Table;
                if (final.UnplayedPairs.Any(pair => step.TableBefore.UnplayedPairs.All(old => old.Id != pair.Id)))
                    Assert.Fail($"{step.Name}: a pair appeared before replenishment.");
                if (step.Events.Any(e => e.Type == GameEventType.CardMoved &&
                    e.To.Value.Zone == CardZone.HandPair))
                    Assert.Fail($"{step.Name} returned a linked pair to the players.");
                if (step.AttackEnded.Outcome != AttackOutcome.Successful)
                    continue;

                foreach (Card card in final.Plays.SelectMany(play => play.Cards)
                    .Select(played => played.Card))
                {
                    GameEvent moved = step.CardMoves(afterAttackEnded: true)
                        .Single(e => e.Card.Value.Equals(card));
                    if (moved.To.Value.Zone != CardZone.Hand || moved.To.Value.Player != final.Defender)
                        Assert.Fail($"{step.Name}: {card} went to {moved.To}.");
                }

                int linked = final.Plays.Count(play => play.IsLinkedPair);
                if (linked == 1)
                    singlePairs++;
                if (linked > 1 && step.Move.Type == GameMoveType.Hex)
                    failedHexesDuringFights++;
            }
            Assert.That(singlePairs, Is.GreaterThan(0));
            Assert.That(failedHexesDuringFights, Is.GreaterThan(0));
        }

        [Test]
        public void Messages_NameEveryNewPair()
        {
            foreach (Step step in RandomSteps())
            {
                string message = GameText.DescribeNewPairs(step.Events);
                if ((message?.Count(c => c == '/') ?? 0) != step.CreatedPairs.Count())
                    Assert.Fail($"{step.Name}: '{message}'.");
            }
        }
    }
}
