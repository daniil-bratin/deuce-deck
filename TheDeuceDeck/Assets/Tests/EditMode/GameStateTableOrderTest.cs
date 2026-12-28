
using NUnit.Framework;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.Tests.EditMode
{
    public class GameStateTableOrderTests
    {
        private GameState _gameState;

        [SetUp]
        public void SetUp()
        {
            _gameState = new GameState();
        }

        [Test]
        public void PlayingCards_RecordsCorrectChronologicalOrder()
        {
            Card normalCard = new Card(
                CardRank.Ten, CardSuit.Hearts);

            var pair = new DeucedPair(
                1,
                new Card(CardRank.Seven, CardSuit.Clubs),
                PlayerId.Player1,
                new Card(CardRank.Nine, CardSuit.Spades),
                PlayerId.Player2);

            Card lastCard = new Card(
                CardRank.Queen, CardSuit.Diamonds);

            _gameState.Player1.AddCard(normalCard);
            _gameState.AddDeucedPairToBothHands(pair);
            _gameState.Player2.AddCard(lastCard);

            _gameState.PlayNormalCard(
                PlayerId.Player1, normalCard);

            _gameState.PlayDeucedPair(pair.Id);

            _gameState.PlayNormalCard(
                PlayerId.Player2, lastCard);

            Assert.That(_gameState.TablePlayOrder.Count, Is.EqualTo(3));

            Assert.That(
                _gameState.TablePlayOrder[0].Type,
                Is.EqualTo(TablePlayType.NormalCard));

            Assert.That(
                _gameState.TablePlayOrder[1].Type,
                Is.EqualTo(TablePlayType.DeucedPair));

            Assert.That(
                _gameState.TablePlayOrder[2].Type,
                Is.EqualTo(TablePlayType.NormalCard));

            Assert.That(
                _gameState.TablePlayOrder[0].Card.Value,
                Is.EqualTo(normalCard));

            Assert.That(
                _gameState.TablePlayOrder[1].Pair.Id,
                Is.EqualTo(pair.Id));

            Assert.That(
                _gameState.TablePlayOrder[2].Card.Value,
                Is.EqualTo(lastCard));
        }

        [Test]
        public void ReturningCardToHand_RemovesItFromTablePlayOrder()
        {
            Card card = new Card(
                CardRank.Ten, CardSuit.Hearts);

            _gameState.Player1.AddCard(card);

            _gameState.PlayNormalCard(
                PlayerId.Player1, card);

            _gameState.ReturnNormalCardToHand(
                PlayerId.Player1, card);

            Assert.That(_gameState.TablePlayOrder, Is.Empty);

            Assert.That(
                _gameState.Player1.NormalCards,
                Does.Contain(card));
        }
    }
}
