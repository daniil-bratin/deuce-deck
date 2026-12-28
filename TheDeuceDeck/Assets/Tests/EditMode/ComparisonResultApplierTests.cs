using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.Tests.EditMode
{
    public class ComparisonResultApplierTests
    {
        private GameState _state;
        private CardComparisonEngine _engine;
        private ComparisonResultApplier _applier;

        [SetUp]
        public void SetUp()
        {
            _state = new GameState();
            _engine = new CardComparisonEngine();
            _applier = new ComparisonResultApplier();
        }

        private static Card C(CardRank rank, CardSuit suit) => new(rank, suit);

        private DeucedPair AddPair(
            int id, CardRank first, CardRank second, CardSuit secondSuit = CardSuit.Spades)
        {
            var pair = new DeucedPair(id, C(first, CardSuit.Hearts), PlayerId.Player1,
                C(second, secondSuit), PlayerId.Player2);
            _state.AddDeucedPairToBothHands(pair);
            return pair;
        }

        [Test]
        public void Apply_NormalAgainstNormal_LeavesBothCardsAndChronologyOnTable()
        {
            Card attack = C(CardRank.Ten, CardSuit.Hearts);
            Card defence = C(CardRank.Jack, CardSuit.Hearts);
            _state.Player1.AddCard(attack);
            _state.Player2.AddCard(defence);
            _state.PlayNormalCard(PlayerId.Player1, attack);
            _state.PlayNormalCard(PlayerId.Player2, defence);

            _applier.Apply(_state, _engine.CompareNormalAgainstNormal(
                attack, PlayerId.Player1, defence, PlayerId.Player2));

            CollectionAssert.AreEqual(new[] { attack, defence }, _state.TableNormalCards);
            Assert.That(_state.DiscardPile, Is.Empty);
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(2));
        }

        [Test]
        public void Apply_DeucedAgainstNormal_KeepsBeatenHalfAndDefenceAndReturnsOther()
        {
            DeucedPair pair = AddPair(1, CardRank.Seven, CardRank.Nine);
            Card defence = C(CardRank.Eight, CardSuit.Hearts);
            _state.Player2.AddCard(defence);
            _state.PlayDeucedPair(pair.Id);
            _state.PlayNormalCard(PlayerId.Player2, defence);

            _applier.Apply(_state, _engine.CompareDeucedAgainstNormal(
                pair, defence, PlayerId.Player2));

            Assert.That(_state.TableDeucedPairs, Is.Empty);
            Assert.That(_state.Player1.DeucedCardCount, Is.Zero);
            Assert.That(_state.Player2.DeucedCardCount, Is.Zero);
            CollectionAssert.Contains(_state.TableNormalCards, pair.FirstHalf);
            CollectionAssert.Contains(_state.Player2.NormalCards, pair.SecondHalf);
            CollectionAssert.Contains(_state.TableNormalCards, defence);
            Assert.That(_state.Player2.NormalCardCount, Is.EqualTo(1));
            Assert.That(_state.TablePlayOrder.Select(entry => entry.Card.Value),
                Is.EqualTo(new[] { pair.FirstHalf, defence }));
            AssertUniqueLocations(pair.FirstHalf, pair.SecondHalf, defence);
        }

        [Test]
        public void Apply_DeucedAgainstNormal_BothHalvesBeatenKeepsHigherAndPreservesOrder()
        {
            Card earlier = C(CardRank.Six, CardSuit.Clubs);
            _state.Player1.AddCard(earlier);
            _state.PlayNormalCard(PlayerId.Player1, earlier);
            DeucedPair pair = AddPair(2, CardRank.Seven, CardRank.Nine, CardSuit.Hearts);
            Card defence = C(CardRank.Ten, CardSuit.Hearts);
            _state.Player2.AddCard(defence);
            _state.PlayDeucedPair(pair.Id);
            _state.PlayNormalCard(PlayerId.Player2, defence);

            _applier.Apply(_state, _engine.CompareDeucedAgainstNormal(
                pair, defence, PlayerId.Player2));

            CollectionAssert.Contains(_state.Player1.NormalCards, pair.FirstHalf);
            Assert.That(_state.TablePlayOrder.Select(entry => entry.Card.Value),
                Is.EqualTo(new[] { earlier, pair.SecondHalf, defence }));
            AssertUniqueLocations(pair.FirstHalf, pair.SecondHalf, earlier, defence);
        }

        [Test]
        public void Apply_NormalAgainstDeuced_KeepsAttackAndStrongerHalfAndReturnsOther()
        {
            Card attack = C(CardRank.Eight, CardSuit.Spades);
            _state.Player1.AddCard(attack);
            _state.PlayNormalCard(PlayerId.Player1, attack);
            DeucedPair pair = AddPair(3, CardRank.Seven, CardRank.Jack);
            _state.PlayDeucedPair(pair.Id);

            _applier.Apply(_state, _engine.CompareNormalAgainstDeuced(
                attack, PlayerId.Player1, pair));

            Assert.That(_state.TableDeucedPairs, Is.Empty);
            Assert.That(_state.TablePlayOrder.Select(entry => entry.Card.Value),
                Is.EqualTo(new[] { attack, pair.SecondHalf }));
            CollectionAssert.Contains(_state.TableNormalCards, attack);
            CollectionAssert.Contains(_state.TableNormalCards, pair.SecondHalf);
            CollectionAssert.Contains(_state.Player1.NormalCards, pair.FirstHalf);
            Assert.That(_state.Player1.NormalCardCount, Is.EqualTo(1));
            AssertUniqueLocations(attack, pair.FirstHalf, pair.SecondHalf);
        }

        [Test]
        public void Apply_NormalAgainstDeuced_BothHalvesStrongerReturnsHigherAndKeepsLowerAndAttack()
        {
            Card attack = C(CardRank.Ten, CardSuit.Hearts);
            _state.Player1.AddCard(attack);
            _state.PlayNormalCard(PlayerId.Player1, attack);
            DeucedPair pair = AddPair(4, CardRank.Jack, CardRank.Ace, CardSuit.Hearts);
            _state.PlayDeucedPair(pair.Id);

            _applier.Apply(_state, _engine.CompareNormalAgainstDeuced(
                attack, PlayerId.Player1, pair));

            CollectionAssert.Contains(_state.TableNormalCards, attack);
            CollectionAssert.Contains(_state.TableNormalCards, pair.FirstHalf);
            CollectionAssert.Contains(_state.Player2.NormalCards, pair.SecondHalf);
            Assert.That(_state.Player1.NormalCardCount, Is.Zero);
            Assert.That(_state.Player2.NormalCardCount, Is.EqualTo(1));
            AssertUniqueLocations(attack, pair.FirstHalf, pair.SecondHalf);
        }

        [Test]
        public void Apply_NormalAgainstDeuced_HigherHalfOfAnotherSuitReturns()
        {
            Card attack = C(CardRank.Ten, CardSuit.Hearts);
            _state.Player1.AddCard(attack);
            _state.PlayNormalCard(PlayerId.Player1, attack);
            DeucedPair pair = AddPair(5, CardRank.Jack, CardRank.Ace);
            _state.PlayDeucedPair(pair.Id);

            _applier.Apply(_state, _engine.CompareNormalAgainstDeuced(
                attack, PlayerId.Player1, pair));

            CollectionAssert.Contains(_state.TableNormalCards, attack);
            CollectionAssert.Contains(_state.TableNormalCards, pair.FirstHalf);
            CollectionAssert.Contains(_state.Player2.NormalCards, pair.SecondHalf);
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(2));
            AssertUniqueLocations(attack, pair.FirstHalf, pair.SecondHalf);
        }

        [Test]
        public void Apply_FuzzyStateMarksBothPairsWithoutMovingThem()
        {
            DeucedPair attacking = AddPair(6, CardRank.Seven, CardRank.Nine);
            DeucedPair defending = AddPair(7, CardRank.Eight, CardRank.Ten);
            _state.PlayDeucedPair(attacking.Id);
            _state.PlayDeucedPair(defending.Id);

            _applier.Apply(_state, _engine.CompareDeucedAgainstDeuced(attacking, defending));

            Assert.That(_state.FuzzyPairs, Has.Count.EqualTo(2));
            CollectionAssert.Contains(_state.TableDeucedPairs, attacking);
            CollectionAssert.Contains(_state.TableDeucedPairs, defending);
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(2));
            Assert.That(_state.DiscardPile, Is.Empty);
        }

        [Test]
        public void Apply_InvalidDefenceThrowsWithoutChangingState()
        {
            Card card = C(CardRank.Six, CardSuit.Hearts);
            _state.Player1.AddCard(card);
            ComparisonResult invalid = _engine.CompareNormalAgainstNormal(
                C(CardRank.Ten, CardSuit.Clubs), PlayerId.Player1,
                C(CardRank.Nine, CardSuit.Clubs), PlayerId.Player2);

            Assert.Throws<InvalidOperationException>(() => _applier.Apply(_state, invalid));
            CollectionAssert.Contains(_state.Player1.NormalCards, card);
            Assert.That(_state.TablePlayOrder, Is.Empty);
            Assert.That(_state.DiscardPile, Is.Empty);
        }

        [Test]
        public void Apply_IncompletePairResolutionDoesNotPartiallyDiscardNormalCard()
        {
            Card attack = C(CardRank.Ten, CardSuit.Clubs);
            _state.Player1.AddCard(attack);
            _state.PlayNormalCard(PlayerId.Player1, attack);
            DeucedPair pair = AddPair(8, CardRank.Seven, CardRank.Nine);
            _state.PlayDeucedPair(pair.Id);
            var malformed = new ComparisonResult(ComparisonStatus.ValidDefence,
                new List<CardResolution>
                {
                    new(attack, PlayerId.Player1, CardDisposition.Discard),
                    new(pair.FirstHalf, PlayerId.Player1, CardDisposition.Discard)
                }, "The second pair half is omitted.");

            Assert.Throws<InvalidOperationException>(() => _applier.Apply(_state, malformed));

            CollectionAssert.Contains(_state.TableNormalCards, attack);
            CollectionAssert.Contains(_state.TableDeucedPairs, pair);
            Assert.That(_state.DiscardPile, Is.Empty);
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(2));
        }

        [Test]
        public void Apply_DuplicateCardResolutionIsRejectedBeforeMutation()
        {
            Card card = C(CardRank.Queen, CardSuit.Diamonds);
            _state.Player1.AddCard(card);
            _state.PlayNormalCard(PlayerId.Player1, card);
            var malformed = new ComparisonResult(ComparisonStatus.ValidDefence,
                new List<CardResolution>
                {
                    new(card, PlayerId.Player1, CardDisposition.Discard),
                    new(card, PlayerId.Player1, CardDisposition.RemainOnTable)
                }, "Duplicate card.");

            Assert.Throws<InvalidOperationException>(() => _applier.Apply(_state, malformed));
            CollectionAssert.Contains(_state.TableNormalCards, card);
            Assert.That(_state.DiscardPile, Is.Empty);
        }

        private void AssertUniqueLocations(params Card[] cards)
        {
            foreach (Card card in cards)
            {
                int locations = 0;
                if (_state.Player1.HasNormalCard(card)) locations++;
                if (_state.Player2.HasNormalCard(card)) locations++;
                if (_state.TableNormalCards.Contains(card)) locations++;
                if (_state.DiscardPile.Contains(card)) locations++;
                foreach (DeucedPair pair in _state.TableDeucedPairs)
                {
                    if (pair.FirstHalf.Equals(card) || pair.SecondHalf.Equals(card)) locations++;
                }
                foreach (DeucedPair pair in _state.Player1.DeucedCards)
                {
                    if (pair.FirstHalf.Equals(card) || pair.SecondHalf.Equals(card)) locations++;
                }
                Assert.That(locations, Is.EqualTo(1), $"{card} has {locations} active locations.");
            }
        }
    }
}
