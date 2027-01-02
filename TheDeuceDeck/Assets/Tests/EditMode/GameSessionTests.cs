using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;

namespace TheDeucesDeck.Tests.EditMode
{
    public class GameSessionTests
    {
        private const PlayerId P1 = PlayerId.Player1;
        private const PlayerId P2 = PlayerId.Player2;

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);

        // See TestDecks.Stacked for the cards.
        private static GameSession StackedSession(params int[] rollsAfterSetup)
        {
            var rolls = new Queue<int>(new[] { 6, 1 }.Concat(rollsAfterSetup));
            return new GameSession(TestDecks.Stacked(), rolls.Dequeue);
        }

        private static IEnumerable<GameEventType> TypesWithoutCardMoves(IEnumerable<GameEvent> events) =>
            events.Select(e => e.Type).Where(type => type != GameEventType.CardMoved);

        [Test]
        public void NewSession_StartsRoundOneWithPlayerOneAttacking()
        {
            GameSession session = StackedSession();

            Assert.That(session.RoundNumber, Is.EqualTo(1));
            Assert.That(session.ActivePlayer, Is.EqualTo(P1));
            Assert.That(session.Defender, Is.EqualTo(P2));
            Assert.That(session.DrawPileCount, Is.EqualTo(22));
            Assert.That(session.GetCardCount(P1), Is.EqualTo(7));
            Assert.That(session.IsGameOver, Is.False);
            Assert.That(session.LegalMoves, Is.EquivalentTo(
                session.GetHand(P1).Select(card => GameMove.AttackWithCard(P1, card))
                    .Concat(new[]
                    {
                        GameMove.AttackWithPair(P1, 1), GameMove.AttackWithPair(P1, 2),
                        GameMove.AttackWithPair(P1, 3), GameMove.AttackWithPair(P1, 4)
                    })));
        }

        [Test]
        public void DefenderMoves_OfferWinningCardsAndPairsAndTakingTheCards()
        {
            GameSession session = StackedSession();
            session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));

            Assert.That(session.ActivePlayer, Is.EqualTo(P2));
            Assert.That(session.LegalMoves, Is.EquivalentTo(
                session.GetHand(P2).Select(card => GameMove.DefendWithCard(P2, card))
                    .Append(GameMove.DefendWithPair(P2, 1)) // Only the Ace half beats a Nine.
                    .Append(GameMove.TakeCards(P2))));
        }

        [Test]
        public void IllegalMove_ThrowsAndChangesNothing()
        {
            GameSession session = StackedSession();
            IReadOnlyList<GameMove> moves = session.LegalMoves;
            int notifications = 0;
            session.MoveCompleted += _ => notifications++;

            Assert.Throws<InvalidOperationException>(() =>
                session.Play(GameMove.AttackWithCard(P1, C(CardRank.Ace, CardSuit.Spades))));
            Assert.Throws<InvalidOperationException>(() =>
                session.Play(GameMove.DefendWithCard(P2, C(CardRank.King))));
            Assert.Throws<InvalidOperationException>(() => session.Play(GameMove.StopAttack(P1)));
            Assert.Throws<ArgumentNullException>(() => session.Play(null));

            Assert.That(session.LegalMoves, Is.SameAs(moves));
            Assert.That(session.GetHand(P1), Has.Count.EqualTo(3));
            Assert.That(session.Table, Has.Count.EqualTo(4));
            Assert.That(notifications, Is.Zero);
        }

        [Test]
        public void FailedAttack_ReportsCleanupDrawsAndNextRound()
        {
            GameSession session = StackedSession();
            session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));
            session.Play(GameMove.DefendWithCard(P2, C(CardRank.Ten)));
            IReadOnlyList<GameEvent> notified = null;
            session.MoveCompleted += events => notified = events;

            IReadOnlyList<GameEvent> result = session.Play(GameMove.StopAttack(P1));

            Assert.That(notified, Is.SameAs(result));
            Assert.That(TypesWithoutCardMoves(result), Is.EqualTo(new[]
            {
                GameEventType.MovePlayed, GameEventType.AttackEnded, GameEventType.RoundStarted
            }));
            Assert.That(result[1].Outcome, Is.EqualTo(AttackOutcome.Failed));
            Assert.That(result[1].Table.Plays.SelectMany(play => play.Cards).Select(played => played.Card),
                Is.EqualTo(new[] { C(CardRank.Nine), C(CardRank.Ten) }));
            Assert.That(result[1].Table.Plays.All(play => play.Cards.Count == 1), Is.True);
            Assert.That(result.Where(e => e.Type == GameEventType.CardMoved)
                    .Select(e => $"{e.Card}: {e.From} -> {e.To}"),
                Is.EqualTo(new[]
                {
                    "Nine of Hearts: Table -> DiscardPile",
                    "Ten of Hearts: Table -> DiscardPile",
                    "Nine of Diamonds: DrawPile -> Player1 Hand",
                    "Ten of Diamonds: DrawPile -> Player2 Hand"
                }));
            Assert.That(result[1].Table.DrawPileCount, Is.EqualTo(22));
            Assert.That(result[1].Table.GetHand(P1).Count, Is.EqualTo(2));
            Assert.That(session.GetHand(P1), Has.Count.EqualTo(3));
            Assert.That(session.RoundNumber, Is.EqualTo(2));
            Assert.That(session.ActivePlayer, Is.EqualTo(P2));
        }

        [TestCase(3, false)]
        [TestCase(4, true)]
        public void Hex_ReportsRollDifficultyAndResult(int roll, bool succeeds)
        {
            // Player2 wins round 1 and attacks with a Jack that Player1 cannot
            // beat. Seven against Jack of the same suit has difficulty 4.
            GameSession session = StackedSession(roll);
            session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));
            session.Play(GameMove.DefendWithPair(P2, 1));
            session.Play(GameMove.StopAttack(P1));
            session.Play(GameMove.AttackWithCard(P2, C(CardRank.Jack)));
            Assert.That(session.LegalMoves, Does.Contain(GameMove.TakeCards(P1)));

            IReadOnlyList<GameEvent> events = session.Play(GameMove.Hex(P1, C(CardRank.Seven)));

            Assert.That(events[1].Type, Is.EqualTo(GameEventType.DiceRolled));
            Assert.That(events[1].Player, Is.EqualTo(P1));
            Assert.That(events[1].Value, Is.EqualTo(roll));
            Assert.That(events[2].Type, Is.EqualTo(GameEventType.HexResolved));
            Assert.That(events[2].Value, Is.EqualTo(4));
            Assert.That(events[2].Succeeded, Is.EqualTo(succeeds));
            Assert.That(session.RoundNumber, Is.EqualTo(succeeds ? 2 : 3));
            Assert.That(session.ActivePlayer, Is.EqualTo(P2));
        }

        [Test]
        public void AutoHandOfGod_RunsInsideStopAndReportsWhoRolled()
        {
            // Pair 2 (6/8) attacks, pair 1 (A/7) defends. The defender's Seven
            // wins the duel after a tie and beats the Six.
            GameSession session = StackedSession(3, 3, 5, 2);
            session.Play(GameMove.AttackWithPair(P1, 2));
            session.Play(GameMove.DefendWithPair(P2, 1));
            Assert.That(session.FuzzyPairs, Has.Count.EqualTo(2));

            IReadOnlyList<GameEvent> events = session.Play(GameMove.StopAttack(P1));

            Assert.That(TypesWithoutCardMoves(events), Is.EqualTo(new[]
            {
                GameEventType.MovePlayed, GameEventType.AutoHandOfGodStarted,
                GameEventType.DiceRolled, GameEventType.DiceRolled,
                GameEventType.DiceRolled, GameEventType.DiceRolled,
                GameEventType.AttackEnded, GameEventType.RoundStarted
            }));
            Assert.That(events.Where(e => e.Type == GameEventType.DiceRolled).Select(e => e.Player),
                Is.EqualTo(new PlayerId?[] { P2, P1, P2, P1 }));
            Assert.That(session.FuzzyPairs, Is.Empty);
            Assert.That(session.GetHand(P1), Does.Contain(C(CardRank.Ace)));
            Assert.That(session.Attacker, Is.EqualTo(P2));

            GameEvent started = events.Single(e => e.Type == GameEventType.AutoHandOfGodStarted);
            Assert.That(started.Table.Plays.Select(play => play.IsLinkedPair), Is.EqualTo(new[] { true, true }));
            HandOfGodDuel duel = started.Duels.Single();
            Assert.That(duel.AttackingPair.Id, Is.EqualTo(2));
            Assert.That(duel.DefendingPair.Id, Is.EqualTo(1));
            Assert.That(duel.Throws, Is.EqualTo(new[] { (3, 3), (5, 2) }));
            Assert.That(duel.StayingCard, Is.EqualTo(C(CardRank.Seven, CardSuit.Diamonds)));
            Assert.That(duel.IsBeaten, Is.True);

            // The defending pair is settled first, then the attacking one.
            Assert.That(duel.Tables.Select(t => t.Plays.Count(play => play.IsLinkedPair)),
                Is.EqualTo(new[] { 1, 0 }));
            Assert.That(duel.Tables[0].Plays[0].IsLinkedPair, Is.True);
            Assert.That(duel.Tables[0].GetHand(P1), Does.Contain(C(CardRank.Ace)));
        }

        [Test]
        public void Plays_ShowAttacksDefencesAndWhatIsStillOnTheTable()
        {
            GameSession session = StackedSession();
            Assert.That(session.Plays, Is.Empty);
            Assert.That(session.UnplayedTablePairs.Select(pair => pair.Id), Is.EqualTo(new[] { 1, 2, 3, 4 }));

            // The Ace half beats the Nine and stays as a normal card; the
            // Seven half returns to Player2.
            session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));
            Assert.That(session.Plays.Single().Cards.Single().Card, Is.EqualTo(C(CardRank.Nine)));
            session.Play(GameMove.DefendWithPair(P2, 1));

            Assert.That(session.Plays.Select(play => play.IsAttack), Is.EqualTo(new[] { true, false }));
            Assert.That(session.Plays.Select(play => play.PlayedBy), Is.EqualTo(new[] { P1, P2 }));
            Assert.That(session.Plays[0].PairId, Is.Null);
            Assert.That(session.Plays[1].PairId, Is.EqualTo(1));
            Assert.That(session.Plays[1].IsLinkedPair, Is.False);
            Assert.That(session.Plays[1].Cards.Single().Card, Is.EqualTo(C(CardRank.Ace)));
            Assert.That(session.GetHand(P2), Does.Contain(C(CardRank.Seven, CardSuit.Diamonds)));
            Assert.That(session.DiscardPile, Is.Empty);
            Assert.That(session.UnplayedTablePairs.Select(pair => pair.Id), Is.EqualTo(new[] { 2, 3, 4 }));

            // Pair 2 (6/8) stays linked while it is the attack to beat.
            session.Play(GameMove.StopAttack(P1));
            Assert.That(session.Plays, Is.Empty);
            session.Play(GameMove.AttackWithPair(P2, 2));
            Assert.That(session.Plays.Single().IsLinkedPair, Is.True);
            Assert.That(session.Plays.Single().Cards.Count, Is.EqualTo(2));
            // Pair 5 replaced pair 1 when the attack ended.
            Assert.That(session.UnplayedTablePairs.Select(pair => pair.Id), Is.EqualTo(new[] { 3, 4, 5 }));
        }

        [Test]
        public void ReplayedHalf_IsShownOnlyInItsLatestPlay()
        {
            // A half that returned to its owner's hand can be played again in
            // the same attack. Random games reach this in many ways.
            int replays = 0;
            for (int seed = 0; seed < 200; seed++)
            {
                GameSession session = GameSession.CreateNew(seed);
                var random = new Random(seed);
                var returned = new HashSet<Card>();
                while (!session.IsGameOver)
                {
                    GameMove move = session.LegalMoves[random.Next(session.LegalMoves.Count)];
                    IReadOnlyList<GameEvent> events = session.Play(move);
                    if (events.Any(e => e.Type == GameEventType.AttackEnded))
                    {
                        returned.Clear();
                        continue;
                    }

                    foreach (GameEvent e in events.Where(e => e.Type == GameEventType.CardMoved &&
                        e.To.Value.Zone == CardZone.Hand))
                        returned.Add(e.Card.Value);
                    if (!move.Card.HasValue || !returned.Contains(move.Card.Value))
                        continue;
                    replays++;
                    if (session.Plays.Count(play => play.Cards.Any(c => c.Card.Equals(move.Card.Value))) != 1)
                        Assert.Fail($"Seed {seed} does not show {move.Card} exactly once.");
                }
            }

            Assert.That(replays, Is.GreaterThan(0));
        }

        [Test]
        public void SameSeedAndMoves_ProduceTheSameGame()
        {
            Assert.That(PlayFirstMoves(42), Is.EqualTo(PlayFirstMoves(42)));

            static string PlayFirstMoves(int seed)
            {
                GameSession session = GameSession.CreateNew(seed);
                var log = new List<string>();
                while (!session.IsGameOver && log.Count < 200)
                {
                    GameMove move = session.LegalMoves[log.Count % session.LegalMoves.Count];
                    session.Play(move);
                    log.Add(move.ToString());
                }
                return string.Join("\n", log);
            }
        }

        // Every listed move must be playable, and the events alone must be
        // enough to track where all 36 cards are.
        [Test]
        public void RandomGames_FinishAndEventsDescribeEveryCardMovement()
        {
            var playedTypes = new HashSet<GameMoveType>();
            for (int seed = 0; seed < 200; seed++)
            {
                var random = new Random(seed);
                GameSession session = GameSession.CreateNew(seed);
                Dictionary<Card, string> tracked = Locate(session);
                int moves = 0;
                while (!session.IsGameOver)
                {
                    Assert.That(++moves, Is.LessThan(5000), $"Seed {seed} did not finish.");
                    Assert.That(session.LegalMoves, Is.Not.Empty, $"Seed {seed} is stuck.");
                    Assert.That(session.LegalMoves.All(m => m.Player == session.ActivePlayer), Is.True);
                    GameMove move = session.LegalMoves[random.Next(session.LegalMoves.Count)];
                    playedTypes.Add(move.Type);

                    foreach (GameEvent e in session.Play(move))
                    {
                        if (e.Type != GameEventType.CardMoved)
                            continue;
                        if (tracked[e.Card.Value] != e.From.ToString())
                            Assert.Fail($"Seed {seed}: {e.Card} was not in {e.From}.");
                        tracked[e.Card.Value] = e.To.ToString();
                    }

                    Dictionary<Card, string> actual = Locate(session);
                    if (actual.Any(entry => tracked[entry.Key] != entry.Value))
                        Assert.Fail($"Seed {seed}: events do not match the game after {move}.");

                    // Plays plus the unplayed lists show each table card exactly once.
                    List<Card> shown = session.Plays.SelectMany(play => play.Cards)
                        .Select(played => played.Card)
                        .Concat(session.UnplayedTablePairs
                            .SelectMany(pair => new[] { pair.FirstHalf, pair.SecondHalf }))
                        .ToList();
                    var onTable = new HashSet<Card>(actual
                        .Where(entry => entry.Value.StartsWith("Table")).Select(entry => entry.Key));
                    if (shown.Count != onTable.Count || !onTable.SetEquals(shown))
                        Assert.Fail($"Seed {seed}: table view is wrong after {move}.");
                }

                Assert.That(session.LegalMoves, Is.Empty);
                Assert.That(session.ActivePlayer, Is.Null);
                Assert.That(session.GetCardCount(session.Winner.Value), Is.Zero);
            }

            Assert.That(playedTypes, Is.EquivalentTo(Enum.GetValues(typeof(GameMoveType))));
        }

        private static Dictionary<Card, string> Locate(GameSession session)
        {
            var locations = new Dictionary<Card, string>();
            void Add(IEnumerable<Card> cards, string where)
            {
                foreach (Card card in cards)
                    locations.Add(card, where);
            }
            IEnumerable<Card> Halves(IEnumerable<DeucedPair> pairs) =>
                pairs.SelectMany(pair => new[] { pair.FirstHalf, pair.SecondHalf });

            Add(session.GetHand(P1), "Player1 Hand");
            Add(session.GetHand(P2), "Player2 Hand");
            Add(Halves(session.HandPairs), "HandPair");
            Add(Halves(session.TablePairs), "TablePair");
            Add(session.Table.Where(entry => entry.Card.HasValue).Select(entry => entry.Card.Value), "Table");
            Add(session.DiscardPile, "DiscardPile");
            Add(session.Setup.GameState.DrawPile, "DrawPile");
            Assert.That(locations, Has.Count.EqualTo(DeckManager.TotalDeckSize));
            return locations;
        }
    }
}
