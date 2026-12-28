using System;
using System.Collections.Generic;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.Tests.EditMode
{
    public class TableDeucedDefenceTests
    {
        private GameState _state;
        private AttackManager _manager;

        [SetUp]
        public void SetUp()
        {
            _state = new GameState();
            _manager = new AttackManager(
                _state, new CardComparisonEngine(), new ComparisonResultApplier(), () => 1);
        }

        private static Card C(CardRank rank, CardSuit suit) => new(rank, suit);

        private DeucedPair Pair(
            int id, CardRank first, CardRank second, CardSuit secondSuit = CardSuit.Spades) => new(
            id,
            C(first, CardSuit.Hearts), PlayerId.Player1,
            C(second, secondSuit), PlayerId.Player2);

        private void PutPairOnTable(DeucedPair pair)
        {
            _state.AddDeucedPairToBothHands(pair);
            _state.PlayDeucedPair(pair.Id);
        }

        private void BeginNormalAttack(Card attack)
        {
            _state.Player1.AddCard(attack);
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingCard(PlayerId.Player1, attack);
        }

        [TestCase(PlayerId.Player1)]
        [TestCase(PlayerId.Player2)]
        public void EitherPlayerCanUseTablePairAsValidDefence(PlayerId playerId)
        {
            DeucedPair pair = Pair(1, CardRank.Eight, CardRank.Nine, CardSuit.Hearts);
            PutPairOnTable(pair);
            BeginNormalAttack(C(CardRank.Seven, CardSuit.Hearts));

            ComparisonResult result = _manager.PlayDefendingTableDeucedPair(playerId, pair.Id);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(3));
            Assert.That(_manager.AttackHistory[1].Card, Is.EqualTo(pair.FirstHalf));
            Assert.That(_manager.AttackHistory[1].OriginalOwner, Is.EqualTo(PlayerId.Player1));
            Assert.That(_manager.AttackHistory[1].PlayedBy, Is.EqualTo(playerId));
            Assert.That(_manager.AttackHistory[1].IsDeucedHalf, Is.True);
            Assert.That(_manager.AttackHistory[1].DeucedPairId, Is.EqualTo(pair.Id));
            Assert.That(_manager.AttackHistory[1].WasAttackingPlay, Is.False);
            Assert.That(_manager.AttackHistory[2].Card, Is.EqualTo(pair.SecondHalf));
            Assert.That(_manager.AttackHistory[2].OriginalOwner, Is.EqualTo(PlayerId.Player2));
            Assert.That(_manager.AttackHistory[2].PlayedBy, Is.EqualTo(playerId));
            Assert.That(_manager.AttackHistory[2].DeucedPairId, Is.EqualTo(pair.Id));
            Assert.That(_state.TableNormalCards, Does.Contain(pair.FirstHalf));
            Assert.That(_state.Player2.NormalCards, Does.Contain(pair.SecondHalf));
        }

        [Test]
        public void TablePairIsRemovedFromOldPositionAndOtherTableOrderIsPreserved()
        {
            Card earlierNormal = C(CardRank.Six, CardSuit.Clubs);
            _state.Player1.AddCard(earlierNormal);
            _state.PlayNormalCard(PlayerId.Player1, earlierNormal);

            DeucedPair selected = Pair(2, CardRank.Ten, CardRank.Jack);
            DeucedPair attackPair = Pair(3, CardRank.Seven, CardRank.Eight);
            PutPairOnTable(selected);
            _state.AddDeucedPairToBothHands(attackPair);
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attackPair.Id);

            ComparisonResult result = _manager.PlayDefendingTableDeucedPair(
                PlayerId.Player2, selected.Id);

            Assert.That(result.CreatesFuzzyState, Is.True);
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(3));
            Assert.That(_state.TablePlayOrder[0].Card, Is.EqualTo(earlierNormal));
            Assert.That(_state.TablePlayOrder[1].Pair, Is.SameAs(attackPair));
            Assert.That(_state.TablePlayOrder[2].Pair, Is.SameAs(selected));
            Assert.That(_state.TableDeucedPairs, Does.Contain(selected));
            Assert.That(_state.FuzzyPairs, Does.Contain(selected));
        }

        [Test]
        public void MissingTablePairAndFuzzyPairAreRejectedWithoutMutation()
        {
            DeucedPair attackPair = Pair(6, CardRank.Seven, CardRank.Eight);
            DeucedPair fuzzyDefence = Pair(7, CardRank.Ten, CardRank.Jack);
            _state.AddDeucedPairToBothHands(attackPair);
            _state.AddDeucedPairToBothHands(fuzzyDefence);
            _state.Player2.AddCard(C(CardRank.Ace, CardSuit.Clubs));
            _state.Player1.AddCard(C(CardRank.Seven, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attackPair.Id);
            Assert.That(_manager.PlayDefendingDeucedPair(
                PlayerId.Player2, fuzzyDefence.Id).CreatesFuzzyState, Is.True);
            _manager.PlayAttackingCard(PlayerId.Player1,
                C(CardRank.Seven, CardSuit.Clubs));

            DeucedPair noLongerOnTable = Pair(10, CardRank.Queen, CardRank.King);
            PutPairOnTable(noLongerOnTable);
            Assert.That(_state.ReturnDeucedPairToBothHands(noLongerOnTable.Id), Is.True);

            TablePlayEntry[] beforeOrder = new List<TablePlayEntry>(_state.TablePlayOrder).ToArray();
            AttackHistoryEntry[] beforeHistory =
                new List<AttackHistoryEntry>(_manager.AttackHistory).ToArray();
            int tablePairCount = _state.TableDeucedPairs.Count;
            int fuzzyPairCount = _state.FuzzyPairs.Count;
            AttackPhase phase = _manager.Phase;

            Assert.Throws<InvalidOperationException>(() =>
                _manager.PlayDefendingTableDeucedPair(PlayerId.Player2, fuzzyDefence.Id));
            Assert.Throws<InvalidOperationException>(() =>
                _manager.PlayDefendingTableDeucedPair(PlayerId.Player2, noLongerOnTable.Id));

            CollectionAssert.AreEqual(beforeOrder, _state.TablePlayOrder);
            CollectionAssert.AreEqual(beforeHistory, _manager.AttackHistory);
            Assert.That(_state.TableDeucedPairs, Has.Count.EqualTo(tablePairCount));
            Assert.That(_state.FuzzyPairs, Has.Count.EqualTo(fuzzyPairCount));
            Assert.That(_manager.Phase, Is.EqualTo(phase));
        }

        [Test]
        public void InvalidComparisonDoesNotMovePairOrRecordHistory()
        {
            DeucedPair pair = Pair(8, CardRank.Six, CardRank.Seven);
            PutPairOnTable(pair);
            BeginNormalAttack(C(CardRank.Eight, CardSuit.Hearts));
            TablePlayEntry[] beforeOrder = new List<TablePlayEntry>(_state.TablePlayOrder).ToArray();
            AttackHistoryEntry[] beforeHistory =
                new List<AttackHistoryEntry>(_manager.AttackHistory).ToArray();

            ComparisonResult result = _manager.PlayDefendingTableDeucedPair(
                PlayerId.Player1, pair.Id);

            Assert.That(result.IsValidDefence, Is.False);
            CollectionAssert.AreEqual(beforeOrder, _state.TablePlayOrder);
            CollectionAssert.AreEqual(beforeHistory, _manager.AttackHistory);
            Assert.That(_state.TableDeucedPairs, Does.Contain(pair));
        }

        [Test]
        public void TablePairDefencePreservesExistingComparisonOutcomeAndResolution()
        {
            DeucedPair pair = Pair(9, CardRank.Nine, CardRank.Eight, CardSuit.Hearts);
            PutPairOnTable(pair);
            Card attack = C(CardRank.Seven, CardSuit.Hearts);
            BeginNormalAttack(attack);

            ComparisonResult result = _manager.PlayDefendingTableDeucedPair(
                PlayerId.Player2, pair.Id);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            Assert.That(_state.TableNormalCards, Does.Contain(attack));
            Assert.That(_state.TableNormalCards, Does.Contain(pair.SecondHalf));
            Assert.That(_state.Player1.NormalCards, Does.Contain(pair.FirstHalf));
            Assert.That(_state.TableDeucedPairs.Count, Is.EqualTo(0));
        }
    }
}
