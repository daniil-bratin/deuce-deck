using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.Tests.EditMode
{
    public class AutoHandOfGodTests
    {
        private GameState _state;
        private Queue<int> _rolls;
        private AttackManager _manager;

        [SetUp]
        public void SetUp()
        {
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
            if (_rolls.Count == 0)
                throw new InvalidOperationException("The test did not provide enough D6 rolls.");
            return _rolls.Dequeue();
        }

        private void EnqueueRolls(params int[] rolls)
        {
            foreach (int roll in rolls)
                _rolls.Enqueue(roll);
        }

        private DeucedPair AddPair(
            int id,
            CardRank firstRank,
            CardRank secondRank,
            CardSuit firstSuit = CardSuit.Hearts,
            CardSuit? secondSuit = null)
        {
            var pair = new DeucedPair(
                id,
                C(firstRank, firstSuit),
                PlayerId.Player1,
                C(secondRank, secondSuit ?? firstSuit),
                PlayerId.Player2);
            _state.AddDeucedPairToBothHands(pair);
            return pair;
        }

        private void BeginAttack()
        {
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
        }

        private void PlayFuzzyComparison(DeucedPair attacking, DeucedPair defending)
        {
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attacking.Id);
            ComparisonResult result = _manager.PlayDefendingDeucedPair(
                PlayerId.Player2, defending.Id);
            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.FuzzyStateCreated));
        }

        private void StopWithPendingAuto(DeucedPair attacking, DeucedPair defending)
        {
            _state.Player2.AddCard(C(CardRank.Six, CardSuit.Clubs));
            BeginAttack();
            PlayFuzzyComparison(attacking, defending);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
            _manager.StopAttack(PlayerId.Player1);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.PendingAutoHandOfGod));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
        }

        [Test]
        public void HigherDefenderRollLeavesDefenderOwnedHalfAsNormalDefendingCard()
        {
            _rolls.Enqueue(6); // Defender
            _rolls.Enqueue(2); // Attacker
            DeucedPair attacking = AddPair(1, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddPair(2, CardRank.Ten, CardRank.Jack);
            StopWithPendingAuto(attacking, defending);

            _manager.ExecuteAutoHandOfGod();

            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Failed));
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.Ended));
            CollectionAssert.Contains(_state.TableNormalCards, defending.SecondHalf);
            CollectionAssert.Contains(_state.Player1.NormalCards, attacking.FirstHalf);
            CollectionAssert.Contains(_state.TableNormalCards, attacking.SecondHalf);
            CollectionAssert.Contains(_state.Player1.NormalCards, defending.FirstHalf);
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(2));
            Assert.That(_state.TablePlayOrder[0].Card.Value, Is.EqualTo(attacking.SecondHalf));
            Assert.That(_state.TablePlayOrder[1].Card.Value, Is.EqualTo(defending.SecondHalf));
            Assert.That(_state.FuzzyPairs, Is.Empty);
        }

        [Test]
        public void HigherAttackerRollLeavesAttackerOwnedHalfAsNormalDefendingCard()
        {
            _rolls.Enqueue(2); // Defender
            _rolls.Enqueue(6); // Attacker
            DeucedPair attacking = AddPair(3, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddPair(4, CardRank.Queen, CardRank.Six);
            StopWithPendingAuto(attacking, defending);

            _manager.ExecuteAutoHandOfGod();

            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Failed));
            CollectionAssert.Contains(_state.TableNormalCards, defending.FirstHalf);
            CollectionAssert.Contains(_state.Player2.NormalCards, defending.SecondHalf);
            CollectionAssert.Contains(_state.Player1.NormalCards, attacking.FirstHalf);
            CollectionAssert.Contains(_state.TableNormalCards, attacking.SecondHalf);
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(2));
            Assert.That(_state.TablePlayOrder[0].Card.Value, Is.EqualTo(attacking.SecondHalf));
            Assert.That(_state.TablePlayOrder[1].Card.Value, Is.EqualTo(defending.FirstHalf));
            Assert.That(_state.FuzzyPairs, Is.Empty);
        }

        [Test]
        public void SurvivingHalfOfAnotherSuit_CannotBeatTheAttackingPair()
        {
            EnqueueRolls(6, 2); // The defender keeps the Ace of spades.
            DeucedPair attacking = AddPair(1, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddPair(
                2, CardRank.Ten, CardRank.Ace, CardSuit.Hearts, CardSuit.Spades);
            StopWithPendingAuto(attacking, defending);

            _manager.ExecuteAutoHandOfGod();

            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Successful));
            CollectionAssert.Contains(_state.TableNormalCards, defending.SecondHalf);
            Assert.That(_state.TableDeucedPairs, Does.Contain(attacking));
        }

        [Test]
        public void EqualRollsCauseBothPlayersToRerollUntilDefenderWins()
        {
            EnqueueRolls(3, 3, 5, 2);
            DeucedPair attacking = AddPair(23, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddPair(24, CardRank.Ten, CardRank.Jack);
            StopWithPendingAuto(attacking, defending);

            _manager.ExecuteAutoHandOfGod();

            Assert.That(_rolls, Is.Empty);
            Assert.That(_state.TablePlayOrder[1].Card.Value, Is.EqualTo(defending.SecondHalf));
            CollectionAssert.Contains(_state.Player1.NormalCards, defending.FirstHalf);
        }

        [Test]
        public void MultipleConsecutiveDrawsCauseBothPlayersToRerollEachTime()
        {
            EnqueueRolls(2, 2, 4, 4, 6, 1);
            DeucedPair attacking = AddPair(25, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddPair(26, CardRank.Ten, CardRank.Jack);
            StopWithPendingAuto(attacking, defending);

            _manager.ExecuteAutoHandOfGod();

            Assert.That(_rolls, Is.Empty);
            Assert.That(_state.TablePlayOrder[1].Card.Value, Is.EqualTo(defending.SecondHalf));
        }

        [Test]
        public void AttackerWinsAfterRerollAndKeepsTheirHalfOnTable()
        {
            EnqueueRolls(4, 4, 2, 5);
            DeucedPair attacking = AddPair(27, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddPair(28, CardRank.Queen, CardRank.Six);
            StopWithPendingAuto(attacking, defending);

            _manager.ExecuteAutoHandOfGod();

            Assert.That(_rolls, Is.Empty);
            Assert.That(_state.TablePlayOrder[1].Card.Value, Is.EqualTo(defending.FirstHalf));
            CollectionAssert.Contains(_state.Player2.NormalCards, defending.SecondHalf);
        }

        [Test]
        public void SuccessfulDefence_ContinuesFromLatestToEarlierComparison()
        {
            EnqueueRolls(6, 1, 1, 6); // Defender wins the latest duel, attacker the earlier one.
            _state.Player2.AddCard(C(CardRank.Six, CardSuit.Clubs));
            DeucedPair attackOne = AddPair(5, CardRank.Seven, CardRank.Eight);
            DeucedPair defenceOne = AddPair(6, CardRank.Ten, CardRank.Jack);
            DeucedPair attackTwo = AddPair(7, CardRank.Jack, CardRank.Queen, CardSuit.Spades);
            DeucedPair defenceTwo = AddPair(8, CardRank.King, CardRank.Ace, CardSuit.Spades);
            BeginAttack();
            PlayFuzzyComparison(attackOne, defenceOne);
            PlayFuzzyComparison(attackTwo, defenceTwo);
            _manager.StopAttack(PlayerId.Player1);

            _manager.ExecuteAutoHandOfGod();

            Assert.That(_rolls, Is.Empty);
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Failed));
            Assert.That(_state.FuzzyPairs, Is.Empty);
            Assert.That(_state.TableDeucedPairs, Is.Empty);
            Assert.That(_state.TablePlayOrder.Select(entry => entry.Card.Value), Is.EqualTo(new[]
            {
                attackOne.SecondHalf, defenceOne.FirstHalf, attackTwo.SecondHalf, defenceTwo.SecondHalf
            }));
        }

        [Test]
        public void FailedDefenceOfLatestComparison_EndsSuccessfulAndLeavesOtherPairsOnTable()
        {
            EnqueueRolls(1, 6, 6, 1); // Attacker wins the latest duel; six cannot beat jack/queen.
            _state.Player2.AddCard(C(CardRank.Six, CardSuit.Clubs));
            DeucedPair attackOne = AddPair(9, CardRank.Ten, CardRank.Jack);
            DeucedPair defenceOne = AddPair(10, CardRank.King, CardRank.Ace);
            DeucedPair attackTwo = AddPair(11, CardRank.Jack, CardRank.Queen, CardSuit.Spades);
            DeucedPair defenceTwo = AddPair(12, CardRank.Six, CardRank.King, CardSuit.Spades);
            BeginAttack();
            PlayFuzzyComparison(attackOne, defenceOne);
            PlayFuzzyComparison(attackTwo, defenceTwo);
            _manager.StopAttack(PlayerId.Player1);

            _manager.ExecuteAutoHandOfGod();

            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Successful));
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.Ended));
            Assert.That(_rolls, Has.Count.EqualTo(2));
            Assert.That(_state.FuzzyPairs, Is.Empty);
            Assert.That(_state.TableDeucedPairs,
                Is.EquivalentTo(new[] { attackOne, defenceOne, attackTwo }));
            CollectionAssert.Contains(_state.Player2.NormalCards, defenceTwo.SecondHalf);
            CollectionAssert.Contains(_state.TableNormalCards, defenceTwo.FirstHalf);
        }

        [Test]
        public void AllFuzzyComparisonsSuccessfullyDefended_FinalOutcomeIsFailedAndCannotResolveTwice()
        {
            EnqueueRolls(6, 1);
            DeucedPair attacking = AddPair(13, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddPair(14, CardRank.Ten, CardRank.Jack);
            StopWithPendingAuto(attacking, defending);

            _manager.ExecuteAutoHandOfGod();

            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Failed));
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.Ended));
            Assert.That(_state.IsFuzzyState, Is.False);
            Assert.Throws<InvalidOperationException>(() => _manager.ExecuteAutoHandOfGod());
        }

        [Test]
        public void AutoResolution_PreservesEarlierNormalTableCardsAndTheirChronologicalOrder()
        {
            EnqueueRolls(6, 1);
            Card firstNormal = C(CardRank.Six, CardSuit.Clubs);
            Card secondNormal = C(CardRank.Seven, CardSuit.Clubs);
            _state.Player1.AddCard(firstNormal);
            _state.Player2.AddCard(secondNormal);
            _state.Player2.AddCard(C(CardRank.Queen, CardSuit.Clubs));
            DeucedPair attacking = AddPair(21, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddPair(22, CardRank.Ten, CardRank.Jack);
            BeginAttack();
            _manager.PlayAttackingCard(PlayerId.Player1, firstNormal);
            _manager.PlayDefendingCard(PlayerId.Player2, secondNormal);
            PlayFuzzyComparison(attacking, defending);
            _manager.StopAttack(PlayerId.Player1);

            _manager.ExecuteAutoHandOfGod();

            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(4));
            Assert.That(_state.TablePlayOrder[0].Card.Value, Is.EqualTo(firstNormal));
            Assert.That(_state.TablePlayOrder[1].Card.Value, Is.EqualTo(secondNormal));
            Assert.That(_state.TablePlayOrder[2].Card.Value, Is.EqualTo(attacking.SecondHalf));
            Assert.That(_state.TablePlayOrder[3].Card.Value, Is.EqualTo(defending.SecondHalf));
            CollectionAssert.Contains(_state.Player1.NormalCards, attacking.FirstHalf);
            CollectionAssert.Contains(_state.TableNormalCards, attacking.SecondHalf);
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Failed));
        }

        [Test]
        public void SuccessfulAttackWithFuzzyPairs_DoesNotRollOrEnterPendingAutoState()
        {
            DeucedPair attacking = AddPair(15, CardRank.Seven, CardRank.Nine);
            DeucedPair defending = AddPair(16, CardRank.Eight, CardRank.Ten);
            Card latestAttack = C(CardRank.Nine, CardSuit.Diamonds);
            Card cannotDefend = C(CardRank.Six, CardSuit.Clubs);
            _state.Player1.AddCard(latestAttack);
            _state.Player2.AddCard(cannotDefend);
            BeginAttack();
            PlayFuzzyComparison(attacking, defending);
            _manager.PlayAttackingCard(PlayerId.Player1, latestAttack);

            _manager.TakeCards(PlayerId.Player2);

            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.Ended));
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Successful));
            Assert.That(_state.FuzzyPairs, Is.Empty);
            Assert.That(_rolls, Is.Empty);
            Assert.That(_state.TableDeucedPairs, Is.EquivalentTo(new[] { attacking, defending }));
            Assert.Throws<InvalidOperationException>(() => _manager.ExecuteAutoHandOfGod());
        }

        [Test]
        public void NoFuzzyPairs_DoesNotTriggerAutoAndInvalidExecutionDoesNotMutateState()
        {
            Card attack = C(CardRank.Ten, CardSuit.Hearts);
            Card defence = C(CardRank.Jack, CardSuit.Hearts);
            _state.Player1.AddCard(attack);
            _state.Player2.AddCard(defence);
            _state.Player2.AddCard(C(CardRank.Queen, CardSuit.Clubs));
            BeginAttack();
            _manager.PlayAttackingCard(PlayerId.Player1, attack);
            _manager.PlayDefendingCard(PlayerId.Player2, defence);
            _manager.StopAttack(PlayerId.Player1);
            int tableCount = _state.TablePlayOrder.Count;
            int p1Count = _state.Player1.CardCount;
            int p2Count = _state.Player2.CardCount;
            AttackOutcome? outcome = _state.CurrentAttackOutcome;

            Assert.Throws<InvalidOperationException>(() => _manager.ExecuteAutoHandOfGod());

            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(tableCount));
            Assert.That(_state.Player1.CardCount, Is.EqualTo(p1Count));
            Assert.That(_state.Player2.CardCount, Is.EqualTo(p2Count));
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(outcome));
            Assert.That(_rolls, Is.Empty);
        }

        [Test]
        public void PendingAutoWithNoFuzzyPairs_RejectsExecutionWithoutMutation()
        {
            DeucedPair attacking = AddPair(17, CardRank.Seven, CardRank.Nine);
            DeucedPair defending = AddPair(18, CardRank.Eight, CardRank.Ten);
            StopWithPendingAuto(attacking, defending);
            foreach (DeucedPair pair in new List<DeucedPair>(_state.FuzzyPairs))
                _state.ResolveFuzzyPair(pair.Id);
            int tableCount = _state.TablePlayOrder.Count;
            int p1Count = _state.Player1.CardCount;
            int p2Count = _state.Player2.CardCount;

            Assert.Throws<InvalidOperationException>(() => _manager.ExecuteAutoHandOfGod());

            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.PendingAutoHandOfGod));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(tableCount));
            Assert.That(_state.Player1.CardCount, Is.EqualTo(p1Count));
            Assert.That(_state.Player2.CardCount, Is.EqualTo(p2Count));
            Assert.That(_rolls, Is.Empty);
        }

        [Test]
        public void InvalidD6Value_LeavesPendingGameStateUnchanged()
        {
            _rolls.Enqueue(7);
            DeucedPair attacking = AddPair(19, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddPair(20, CardRank.Ten, CardRank.Jack);
            StopWithPendingAuto(attacking, defending);
            int tableCount = _state.TablePlayOrder.Count;
            int fuzzyCount = _state.FuzzyPairs.Count;

            Assert.Throws<InvalidOperationException>(() => _manager.ExecuteAutoHandOfGod());

            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.PendingAutoHandOfGod));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(tableCount));
            Assert.That(_state.FuzzyPairs, Has.Count.EqualTo(fuzzyCount));
            Assert.That(_state.TableDeucedPairs, Has.Count.EqualTo(2));
        }
    }
}
