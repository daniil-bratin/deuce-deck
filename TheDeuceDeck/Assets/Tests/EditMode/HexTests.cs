using System;
using System.Collections.Generic;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.Tests.EditMode
{
    public class HexTests
    {
        private GameState _state;
        private AttackManager _manager;
        private Queue<int> _rolls;
        private int _rollCalls;

        [SetUp]
        public void SetUp()
        {
            _rollCalls = 0;
            _state = new GameState();
            _rolls = new Queue<int>();
            _manager = new AttackManager(
                _state,
                new CardComparisonEngine(),
                new ComparisonResultApplier(),
                RollD6);
        }

        private static Card C(CardRank rank, CardSuit suit) => new(rank, suit);

        private int RollD6()
        {
            _rollCalls++;
            return _rolls.Dequeue();
        }

        private void BeginNormalAttack(Card attack, params Card[] defenceCards)
        {
            _state.Player1.AddCard(attack);
            foreach (Card card in defenceCards)
                _state.Player2.AddCard(card);
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingCard(PlayerId.Player1, attack);
        }

        private DeucedPair AddPair(int id, Card first, Card second)
        {
            var pair = new DeucedPair(
                id, first, PlayerId.Player1, second, PlayerId.Player2);
            _state.AddDeucedPairToBothHands(pair);
            return pair;
        }

        [Test]
        public void HexIsAvailableAgainstNormalAttackWhenNoProperDefenceExists()
        {
            Card attack = C(CardRank.Ten, CardSuit.Hearts);
            Card defence = C(CardRank.Six, CardSuit.Hearts);
            BeginNormalAttack(attack, defence);
            _rolls.Enqueue(4);

            HexResult result = _manager.AttemptHex(PlayerId.Player2, defence);

            Assert.That(result.Attempted, Is.True);
            Assert.That(result.Succeeded, Is.True);
            Assert.That(result.Difficulty, Is.EqualTo(4));
            Assert.That(result.DiceRoll, Is.EqualTo(4));
            Assert.That(_state.TableNormalCards, Does.Contain(defence));
            Assert.That(_manager.LatestDefendingCard, Is.EqualTo(defence));
        }

        [Test]
        public void HexIsRejectedAgainstAttackingDeucedPair()
        {
            DeucedPair attack = AddPair(1,
                C(CardRank.Seven, CardSuit.Hearts), C(CardRank.Eight, CardSuit.Spades));
            Card defence = C(CardRank.Six, CardSuit.Clubs);
            _state.Player2.AddCard(defence);
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attack.Id);

            HexResult result = _manager.AttemptHex(PlayerId.Player2, defence);

            Assert.That(result.Attempted, Is.False);
            Assert.That(_rollCalls, Is.Zero);
            Assert.That(_state.Player2.HasNormalCard(defence), Is.True);
        }

        [Test]
        public void HexIsRejectedWhenAProperNormalDefenceIsAvailableWithoutMutation()
        {
            Card attack = C(CardRank.Ten, CardSuit.Hearts);
            Card weak = C(CardRank.Six, CardSuit.Clubs);
            Card proper = C(CardRank.Jack, CardSuit.Hearts);
            BeginNormalAttack(attack, weak, proper);
            var beforeOrder = new List<TablePlayEntry>(_state.TablePlayOrder);
            var beforeHistory = new List<AttackHistoryEntry>(_manager.AttackHistory);
            AttackPhase beforePhase = _manager.Phase;

            HexResult result = _manager.AttemptHex(PlayerId.Player2, weak);

            Assert.That(result.Attempted, Is.False);
            Assert.That(_rollCalls, Is.Zero);
            Assert.That(_state.Player2.HasNormalCard(weak), Is.True);
            CollectionAssert.AreEqual(beforeOrder, _state.TablePlayOrder);
            CollectionAssert.AreEqual(beforeHistory, _manager.AttackHistory);
            Assert.That(_manager.Phase, Is.EqualTo(beforePhase));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
        }

        [Test]
        public void HexIsRejectedWhenAProperHandDeucedDefenceIsAvailable()
        {
            Card attack = C(CardRank.Seven, CardSuit.Hearts);
            Card weak = C(CardRank.Six, CardSuit.Clubs);
            DeucedPair proper = AddPair(2,
                C(CardRank.Eight, CardSuit.Hearts), C(CardRank.Ten, CardSuit.Spades));
            BeginNormalAttack(attack, weak);

            HexResult result = _manager.AttemptHex(PlayerId.Player2, weak);

            Assert.That(result.Attempted, Is.False);
            Assert.That(_state.Player2.HasDeucedPair(proper.Id), Is.True);
            Assert.That(_rollCalls, Is.Zero);
        }

        [Test]
        public void HexIsRejectedWhenAProperTableDeucedDefenceIsAvailable()
        {
            Card attack = C(CardRank.Seven, CardSuit.Hearts);
            Card weak = C(CardRank.Six, CardSuit.Clubs);
            DeucedPair proper = AddPair(3,
                C(CardRank.Eight, CardSuit.Hearts), C(CardRank.Ten, CardSuit.Spades));
            _state.PlayDeucedPair(proper.Id);
            BeginNormalAttack(attack, weak);

            HexResult result = _manager.AttemptHex(PlayerId.Player2, weak);

            Assert.That(result.Attempted, Is.False);
            Assert.That(_state.TableDeucedPairs, Does.Contain(proper));
            Assert.That(_rollCalls, Is.Zero);
        }

        [Test]
        public void HexIsRejectedOutsideDefencePhaseOrForUnownedCard()
        {
            _state.Player2.AddCard(C(CardRank.Six, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            HexResult wrongPhase = _manager.AttemptHex(
                PlayerId.Player2, C(CardRank.Six, CardSuit.Clubs));
            Assert.That(wrongPhase.Attempted, Is.False);

            Card attack = C(CardRank.Ten, CardSuit.Hearts);
            Card notOwned = C(CardRank.Six, CardSuit.Diamonds);
            _state.Player1.AddCard(attack);
            _manager.PlayAttackingCard(PlayerId.Player1, attack);
            HexResult missingCard = _manager.AttemptHex(PlayerId.Player2, notOwned);

            Assert.That(missingCard.Attempted, Is.False);
            Assert.That(_rollCalls, Is.Zero);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingDefenderPlay));
        }

        [TestCase(CardRank.Ten, CardSuit.Hearts, CardRank.Eight, CardSuit.Hearts, 2)]
        [TestCase(CardRank.Ten, CardSuit.Hearts, CardRank.Eight, CardSuit.Spades, 5)]
        [TestCase(CardRank.Ten, CardSuit.Hearts, CardRank.Ten, CardSuit.Hearts, 0)]
        [TestCase(CardRank.Ten, CardSuit.Hearts, CardRank.Ten, CardSuit.Clubs, 3)]
        [TestCase(CardRank.Ace, CardSuit.Hearts, CardRank.Six, CardSuit.Hearts, 8)]
        [TestCase(CardRank.King, CardSuit.Hearts, CardRank.Ten, CardSuit.Clubs, 6)]
        [TestCase(CardRank.Ten, CardSuit.Hearts, CardRank.King, CardSuit.Spades, 3)]
        [TestCase(CardRank.Ten, CardSuit.Hearts, CardRank.Ace, CardSuit.Spades, 3)]
        public void DifficultyUsesNumericRankDifferenceAndSuitPenalty(
            CardRank attackRank,
            CardSuit attackSuit,
            CardRank defenceRank,
            CardSuit defenceSuit,
            int expectedDifficulty)
        {
            Card attack = C(attackRank, attackSuit);
            Card defence = C(defenceRank, defenceSuit);

            Assert.That(
                AttackManager.CalculateHexDifficulty(attack, defence),
                Is.EqualTo(expectedDifficulty));
        }

        [TestCase(3, true)]
        [TestCase(2, false)]
        public void HigherCardOfAnotherSuit_NeedsHexToBeatTheAttack(int roll, bool expectedSuccess)
        {
            Card attack = C(CardRank.Ten, CardSuit.Hearts);
            Card defence = C(CardRank.Queen, CardSuit.Spades);
            BeginNormalAttack(attack, defence, C(CardRank.Six, CardSuit.Clubs));
            _rolls.Enqueue(roll);
            Assert.That(_manager.PlayDefendingCard(PlayerId.Player2, defence).IsValidDefence, Is.False);
            Assert.That(_manager.GetLegalMoves(), Does.Contain(GameMove.Hex(PlayerId.Player2, defence)));

            HexResult result = _manager.AttemptHex(PlayerId.Player2, defence);

            Assert.That(result.Attempted, Is.True);
            Assert.That(result.Succeeded, Is.EqualTo(expectedSuccess));
        }

        [TestCase(2, true)]
        [TestCase(5, true)]
        [TestCase(1, false)]
        public void DiceRollIsComparedAgainstDifficultyAndCalledOnce(int roll, bool expectedSuccess)
        {
            Card attack = C(CardRank.Ten, CardSuit.Hearts);
            Card defence = C(CardRank.Eight, CardSuit.Hearts);
            BeginNormalAttack(attack, defence);
            _rolls.Enqueue(roll);

            HexResult result = _manager.AttemptHex(PlayerId.Player2, defence);

            Assert.That(result.Difficulty, Is.EqualTo(2));
            Assert.That(result.DiceRoll, Is.EqualTo(roll));
            Assert.That(result.Succeeded, Is.EqualTo(expectedSuccess));
            Assert.That(_rollCalls, Is.EqualTo(1));
        }

        [Test]
        public void DifficultyAboveSixCannotSucceedWithD6()
        {
            Card attack = C(CardRank.Ace, CardSuit.Hearts);
            Card defence = C(CardRank.Six, CardSuit.Hearts);
            BeginNormalAttack(attack, defence);
            _rolls.Enqueue(6);

            HexResult result = _manager.AttemptHex(PlayerId.Player2, defence);

            Assert.That(result.Difficulty, Is.EqualTo(8));
            Assert.That(result.Succeeded, Is.False);
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Successful));
            Assert.That(_rollCalls, Is.EqualTo(1));
        }

        [Test]
        public void SuccessfulHexAllowsOnlyMatchingRankAttacksToContinue()
        {
            Card attack = C(CardRank.Ten, CardSuit.Hearts);
            Card defence = C(CardRank.Six, CardSuit.Hearts);
            Card spareDefence = C(CardRank.Six, CardSuit.Diamonds);
            Card matchingNextAttack = C(CardRank.Ten, CardSuit.Clubs);
            Card mismatchingNextAttack = C(CardRank.Jack, CardSuit.Clubs);
            BeginNormalAttack(attack, defence, spareDefence);
            _state.Player1.AddCard(matchingNextAttack);
            _state.Player1.AddCard(mismatchingNextAttack);
            _rolls.Enqueue(4);

            HexResult result = _manager.AttemptHex(PlayerId.Player2, defence);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
            Assert.That(_manager.TryPlayAttackingCard(
                PlayerId.Player1, mismatchingNextAttack).Succeeded, Is.False);
            Assert.That(_manager.TryPlayAttackingCard(
                PlayerId.Player1, matchingNextAttack).Succeeded, Is.True);
        }

        [Test]
        public void FailedHexEndsAttackAsSuccessfulAndBlocksFurtherPlays()
        {
            Card attack = C(CardRank.Ten, CardSuit.Hearts);
            Card defence = C(CardRank.Six, CardSuit.Hearts);
            Card laterAttack = C(CardRank.Ten, CardSuit.Clubs);
            BeginNormalAttack(attack, defence);
            _state.Player1.AddCard(laterAttack);
            _rolls.Enqueue(3);

            HexResult result = _manager.AttemptHex(PlayerId.Player2, defence);

            Assert.That(result.Succeeded, Is.False);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.Ended));
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Successful));
            Assert.That(_manager.LatestDefendingCard, Is.EqualTo(defence));
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(2));
            Assert.Throws<InvalidOperationException>(
                () => _manager.PlayAttackingCard(PlayerId.Player1, laterAttack));
        }

        [Test]
        public void SuccessfulHexAgainstLatestNormalAttackLeavesEarlierFuzzyPairsTracked()
        {
            DeucedPair attacking = AddPair(4,
                C(CardRank.Seven, CardSuit.Hearts), C(CardRank.Eight, CardSuit.Spades));
            DeucedPair defending = AddPair(5,
                C(CardRank.Ten, CardSuit.Hearts), C(CardRank.Jack, CardSuit.Spades));
            Card nextAttack = C(CardRank.Seven, CardSuit.Clubs);
            Card hexDefence = C(CardRank.Six, CardSuit.Hearts);
            Card spareDefence = C(CardRank.Six, CardSuit.Diamonds);
            _state.Player1.AddCard(nextAttack);
            _state.Player2.AddCard(hexDefence);
            _state.Player2.AddCard(spareDefence);
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attacking.Id);
            Assert.That(_manager.PlayDefendingDeucedPair(
                PlayerId.Player2, defending.Id).CreatesFuzzyState, Is.True);
            _manager.PlayAttackingCard(PlayerId.Player1, nextAttack);
            _rolls.Enqueue(4);

            HexResult result = _manager.AttemptHex(PlayerId.Player2, hexDefence);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(_state.FuzzyPairs, Has.Count.EqualTo(2));
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
            Assert.That(_manager.LatestDefendingCard, Is.EqualTo(hexDefence));
        }
    }
}
