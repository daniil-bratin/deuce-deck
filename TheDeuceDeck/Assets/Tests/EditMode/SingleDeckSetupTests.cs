using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;

namespace TheDeucesDeck.Tests.EditMode
{
    public sealed class SingleDeckSetupTests
    {
        [Test]
        public void InitializeDeck_CreatesEveryRankAndSuitExactlyOnce_AndShufflesOnce()
        {
            int randomCalls = 0;
            var state = new GameState();
            var deck = new DeckManager(max =>
            {
                randomCalls++;
                return 0;
            });

            deck.InitializeDeck(state);

            Assert.That(deck.RemainingDrawPileCount, Is.EqualTo(36));
            Assert.That(state.DrawPile.Count, Is.EqualTo(36));
            Assert.That(state.DrawPile.Distinct().Count(), Is.EqualTo(36));
            Assert.That(randomCalls, Is.EqualTo(35));
            foreach (CardSuit suit in Enum.GetValues(typeof(CardSuit)))
            foreach (CardRank rank in Enum.GetValues(typeof(CardRank)))
                Assert.That(state.DrawPile.Count(card => card.Suit == suit && card.Rank == rank), Is.EqualTo(1));
        }

        [Test]
        public void TryDrawNextCard_RemovesTopCardAndUpdatesCount()
        {
            var state = new GameState();
            var deck = new DeckManager(max => max - 1);
            deck.InitializeDeck(state);
            Card top = state.DrawPile[0];

            Assert.That(deck.TryDrawNextCard(out Card drawn), Is.True);
            Assert.That(drawn, Is.EqualTo(top));
            Assert.That(deck.RemainingDrawPileCount, Is.EqualTo(35));
            Assert.That(state.DrawPile.Contains(top), Is.False);
        }

        [Test]
        public void EmptyDrawPileReturnsFalseWithoutProducingDuplicates()
        {
            var state = new GameState();
            var deck = new DeckManager(max => max - 1);
            deck.InitializeDeck(state);
            var drawn = new HashSet<Card>();

            while (deck.TryDrawNextCard(out Card card))
                Assert.That(drawn.Add(card), Is.True);

            Assert.That(drawn.Count, Is.EqualTo(36));
            Assert.That(deck.RemainingDrawPileCount, Is.Zero);
            Assert.That(deck.TryDrawNextCard(out _), Is.False);
            Assert.That(deck.RemainingDrawPileCount, Is.Zero);
        }

        [Test]
        public void InitializeDeck_CannotInitializeSameGameStateTwiceAfterPileWasConsumed()
        {
            var state = new GameState();
            var deck = new DeckManager(max => max - 1);
            deck.InitializeDeck(state);
            while (deck.TryDrawNextCard(out _)) { }

            Assert.Throws<InvalidOperationException>(() => deck.InitializeDeck(state));
        }

        [TestCase(6, 2, SetupParticipant.FirstRoller)]
        [TestCase(2, 6, SetupParticipant.SecondRoller)]
        public void CreateNewGame_HigherRollerBecomesPlayerOneAndInitialAttacker(
            int firstRoll, int secondRoll, SetupParticipant expectedPlayerOne)
        {
            var rolls = new Queue<int>(new[] { firstRoll, secondRoll });
            var setup = CreateSetup(rolls.Dequeue);

            GameSetupResult result = setup.CreateNewGame();

            Assert.That(result.Player1Participant, Is.EqualTo(expectedPlayerOne));
            Assert.That(result.GameState.InitialAttacker, Is.EqualTo(PlayerId.Player1));
            Assert.That(result.GameState.InitialDefender, Is.EqualTo(PlayerId.Player2));
        }

        [Test]
        public void CreateNewGame_RollsBothPlayersAgainAfterTie()
        {
            int calls = 0;
            var rolls = new Queue<int>(new[] { 4, 4, 2, 6 });
            var setup = CreateSetup(() => { calls++; return rolls.Dequeue(); });

            GameSetupResult result = setup.CreateNewGame();

            Assert.That(calls, Is.EqualTo(4));
            Assert.That(result.FirstRoll, Is.EqualTo(2));
            Assert.That(result.SecondRoll, Is.EqualTo(6));
            Assert.That(result.Player1Participant, Is.EqualTo(SetupParticipant.SecondRoller));
        }

        [Test]
        public void CreateNewGame_DealsTwelveCardsAndPairsBySpecifiedDrawOrder()
        {
            var rolls = new Queue<int>(new[] { 6, 1 });
            var setup = CreateSetup(rolls.Dequeue);

            GameState state = setup.CreateNewGame().GameState;

            Assert.That(state.Player1.NormalCardCount, Is.EqualTo(4));
            Assert.That(state.Player2.NormalCardCount, Is.EqualTo(4));
            Assert.That(state.TableDeucedPairs.Count, Is.EqualTo(2));
            Assert.That(state.DrawPileCount, Is.EqualTo(24));
            Assert.That(state.GetPlayerCardCountIncludingTableDeucedParticipation(PlayerId.Player1), Is.EqualTo(6));
            Assert.That(state.GetPlayerCardCountIncludingTableDeucedParticipation(PlayerId.Player2), Is.EqualTo(6));

            // The injected no-op shuffle leaves the standard suit/rank sequence intact.
            DeucedPair first = state.TableDeucedPairs[0];
            DeucedPair second = state.TableDeucedPairs[1];
            Assert.That(state.Player1.DeucedCards, Is.Empty);
            Assert.That(state.Player2.DeucedCards, Is.Empty);
            Assert.That(state.TablePlayOrder[0].Type, Is.EqualTo(TablePlayType.DeucedPair));
            Assert.That(state.TablePlayOrder[1].Type, Is.EqualTo(TablePlayType.DeucedPair));
            Assert.That(ReferenceEquals(state.TablePlayOrder[0].Pair, first), Is.True);
            Assert.That(ReferenceEquals(state.TablePlayOrder[1].Pair, second), Is.True);
            Assert.That(first.Id, Is.EqualTo(1));
            Assert.That(first.FirstHalf, Is.EqualTo(new Card(CardRank.Ace, CardSuit.Hearts))); // P1-A
            Assert.That(first.FirstOwner, Is.EqualTo(PlayerId.Player1));
            Assert.That(first.SecondHalf, Is.EqualTo(new Card(CardRank.Seven, CardSuit.Diamonds))); // P2-A
            Assert.That(first.SecondOwner, Is.EqualTo(PlayerId.Player2));
            Assert.That(second.Id, Is.EqualTo(2));
            Assert.That(second.FirstHalf, Is.EqualTo(new Card(CardRank.Six, CardSuit.Diamonds))); // P1-B
            Assert.That(second.FirstOwner, Is.EqualTo(PlayerId.Player1));
            Assert.That(second.SecondHalf, Is.EqualTo(new Card(CardRank.Eight, CardSuit.Diamonds))); // P2-B
            Assert.That(second.SecondOwner, Is.EqualTo(PlayerId.Player2));
            Assert.That(state.Player1.NormalCards, Is.EquivalentTo(new[]
            {
                new Card(CardRank.Six, CardSuit.Hearts), new Card(CardRank.Seven, CardSuit.Hearts),
                new Card(CardRank.Eight, CardSuit.Hearts), new Card(CardRank.Nine, CardSuit.Hearts)
            }));
            Assert.That(state.Player2.NormalCards, Is.EquivalentTo(new[]
            {
                new Card(CardRank.Ten, CardSuit.Hearts), new Card(CardRank.Jack, CardSuit.Hearts),
                new Card(CardRank.Queen, CardSuit.Hearts), new Card(CardRank.King, CardSuit.Hearts)
            }));
        }

        [Test]
        public void CreateNewGame_AccountsForEveryCardAcrossHandsTableDrawPileAndDiscard()
        {
            // Setup rerolls ties without a retry limit. Give the injected roller
            // distinct results so this inventory test does not loop forever.
            var rolls = new Queue<int>(new[] { 6, 1 });
            GameState state = CreateSetup(rolls.Dequeue).CreateNewGame().GameState;
            var allCards = new List<Card>();
            allCards.AddRange(state.DrawPile);
            allCards.AddRange(state.DiscardPile);
            allCards.AddRange(state.TableNormalCards);
            allCards.AddRange(state.Player1.NormalCards);
            allCards.AddRange(state.Player2.NormalCards);
            foreach (DeucedPair pair in state.TableDeucedPairs)
            {
                allCards.Add(pair.FirstHalf);
                allCards.Add(pair.SecondHalf);
            }

            Assert.That(allCards.Count, Is.EqualTo(36));
            Assert.That(allCards.Distinct().Count(), Is.EqualTo(36));
        }

        [Test]
        public void CreateNewGame_InvalidDiceRollDoesNotReturnPartialGame()
        {
            var setup = CreateSetup(() => 7);
            GameSetupResult result = null;

            Assert.Throws<InvalidOperationException>(() => result = setup.CreateNewGame());
            Assert.That(result, Is.Null);
        }

        [Test]
        public void CreateNewGame_AbortsAfterMaximumTiedRoleRollAttempts()
        {
            int calls = 0;
            var setup = CreateSetup(() => { calls++; return 3; });
            GameSetupResult result = null;

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
                () => result = setup.CreateNewGame());

            Assert.That(calls, Is.EqualTo(GameSetupManager.MaximumTieRollAttempts * 2));
            Assert.That(exception.Message, Does.Contain("role-roll attempts"));
            Assert.That(result, Is.Null);
        }

        private static GameSetupManager CreateSetup(Func<int> roll)
        {
            return new GameSetupManager(new DeckManager(max => max - 1), roll);
        }
    }
}
