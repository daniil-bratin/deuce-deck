using System;
using System.Collections.Generic;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.Tests.EditMode
{
    public class AttackHistoryTests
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
                _state, new CardComparisonEngine(), new ComparisonResultApplier(), RollD6);
        }

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);
        private int RollD6() => _rolls.Count == 0 ? 1 : _rolls.Dequeue();

        private DeucedPair AddPair(int id, CardRank first, CardRank second)
        {
            var pair = new DeucedPair(
                id,
                C(first, CardSuit.Hearts), PlayerId.Player1,
                C(second, CardSuit.Diamonds), PlayerId.Player2);
            _state.AddDeucedPairToBothHands(pair);
            return pair;
        }

        private void BeginWithNormalDefence(CardRank attackRank, CardRank defenceRank)
        {
            _state.Player1.AddCard(C(attackRank, CardSuit.Hearts));
            _state.Player1.AddCard(C(CardRank.Queen, CardSuit.Diamonds));
            _state.Player2.AddCard(C(defenceRank, CardSuit.Hearts));
            _state.Player2.AddCard(C(CardRank.Ace, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            Assert.That(_manager.TryPlayAttackingCard(PlayerId.Player1,
                C(attackRank, CardSuit.Hearts)).Succeeded, Is.True);
            Assert.That(_manager.PlayDefendingCard(PlayerId.Player2,
                C(defenceRank, CardSuit.Hearts)).IsValidDefence, Is.True);
        }

        [Test]
        public void FirstAttackingCardIsUnrestrictedAndRecordedOnce()
        {
            Card first = C(CardRank.Ace, CardSuit.Diamonds);
            _state.Player1.AddCard(first);
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);

            AttackPlayResult result = _manager.TryPlayAttackingCard(PlayerId.Player1, first);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(1));
            Assert.That(_manager.AttackHistory[0].Card, Is.EqualTo(first));
            Assert.That(_manager.AttackHistory[0].OriginalOwner, Is.EqualTo(PlayerId.Player1));
            Assert.That(_manager.AttackHistory[0].PlayedBy, Is.EqualTo(PlayerId.Player1));
            Assert.That(_manager.AttackHistory[0].IsDeucedHalf, Is.False);
            Assert.That(_manager.AttackHistory[0].WasAttackingPlay, Is.True);

            Assert.That(_manager.TryPlayAttackingCard(PlayerId.Player1, first).Succeeded, Is.False);
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(1));
        }

        [Test]
        public void SubsequentNormalAttackWithMatchingRankIsAcceptedAndSuitIsIgnored()
        {
            Card next = C(CardRank.Seven, CardSuit.Clubs);
            _state.Player1.AddCard(next);
            BeginWithNormalDefence(CardRank.Seven, CardRank.Eight);

            AttackPlayResult result = _manager.TryPlayAttackingCard(PlayerId.Player1, next);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(3));
            Assert.That(_manager.AttackHistory[2].Card.Suit, Is.EqualTo(CardSuit.Clubs));
            Assert.That(_manager.AttackHistory[2].Card.Rank, Is.EqualTo(CardRank.Seven));
        }

        [Test]
        public void SubsequentNormalAttackWithoutMatchingRankIsRejectedWithoutMutation()
        {
            Card rejected = C(CardRank.Nine, CardSuit.Clubs);
            _state.Player1.AddCard(rejected);
            BeginWithNormalDefence(CardRank.Seven, CardRank.Eight);
            int playerCards = _state.Player1.CardCount;
            int tableCards = _state.TablePlayOrder.Count;
            AttackPhase phase = _manager.Phase;
            AttackOutcome? outcome = _state.CurrentAttackOutcome;
            AttackHistoryEntry[] history = new List<AttackHistoryEntry>(_manager.AttackHistory).ToArray();

            AttackPlayResult result = _manager.TryPlayAttackingCard(PlayerId.Player1, rejected);

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Reason, Does.Contain("No card of rank Nine"));
            Assert.That(_state.Player1.HasNormalCard(rejected), Is.True);
            Assert.That(_state.Player1.CardCount, Is.EqualTo(playerCards));
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(tableCards));
            Assert.That(_manager.Phase, Is.EqualTo(phase));
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(outcome));
            CollectionAssert.AreEqual(history, _manager.AttackHistory);
        }

        [Test]
        public void SubsequentDeucedAttackIsAcceptedWhenEitherHalfMatchesHistory()
        {
            DeucedPair pair = AddPair(20, CardRank.Six, CardRank.Eight);
            BeginWithNormalDefence(CardRank.Seven, CardRank.Eight);

            AttackPlayResult result = _manager.TryPlayAttackingDeucedPair(PlayerId.Player1, pair.Id);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(4));
            Assert.That(_manager.AttackHistory[2].Card, Is.EqualTo(pair.FirstHalf));
            Assert.That(_manager.AttackHistory[3].Card, Is.EqualTo(pair.SecondHalf));
            Assert.That(_manager.AttackHistory[2].IsDeucedHalf, Is.True);
            Assert.That(_manager.AttackHistory[3].DeucedPairId, Is.EqualTo(pair.Id));
        }

        [Test]
        public void SubsequentDeucedAttackWithoutEitherMatchingHalfIsRejectedWithoutMutation()
        {
            DeucedPair pair = AddPair(2, CardRank.Nine, CardRank.Ten);
            BeginWithNormalDefence(CardRank.Seven, CardRank.Eight);
            int playerCards = _state.Player1.CardCount;
            int tableCards = _state.TablePlayOrder.Count;
            int historyCount = _manager.AttackHistory.Count;
            AttackPhase phase = _manager.Phase;

            AttackPlayResult result = _manager.TryPlayAttackingDeucedPair(PlayerId.Player1, pair.Id);

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Reason, Does.Contain("Neither DEUCED half matches"));
            Assert.That(_state.Player1.HasDeucedPair(pair.Id), Is.True);
            Assert.That(_state.Player2.HasDeucedPair(pair.Id), Is.True);
            Assert.That(_state.Player1.CardCount, Is.EqualTo(playerCards));
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(tableCards));
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(historyCount));
            Assert.That(_manager.Phase, Is.EqualTo(phase));
        }

        [Test]
        public void NormalDefenceIsRecordedWithDefenderAsPlayerAndOwner()
        {
            BeginWithNormalDefence(CardRank.Seven, CardRank.Eight);

            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(2));
            AttackHistoryEntry defence = _manager.AttackHistory[1];
            Assert.That(defence.Card.Rank, Is.EqualTo(CardRank.Eight));
            Assert.That(defence.OriginalOwner, Is.EqualTo(PlayerId.Player2));
            Assert.That(defence.PlayedBy, Is.EqualTo(PlayerId.Player2));
            Assert.That(defence.WasAttackingPlay, Is.False);
            Assert.That(defence.IsDeucedHalf, Is.False);
        }

        [Test]
        public void BothDefendingDeucedHalvesAreRecordedWithTheirOwners()
        {
            DeucedPair attacking = AddPair(3, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddPair(4, CardRank.Ten, CardRank.Jack);
            _state.Player2.AddCard(C(CardRank.Six, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attacking.Id);

            _manager.PlayDefendingDeucedPair(PlayerId.Player2, defending.Id);

            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(4));
            Assert.That(_manager.AttackHistory[2].Card, Is.EqualTo(defending.FirstHalf));
            Assert.That(_manager.AttackHistory[2].OriginalOwner, Is.EqualTo(defending.FirstOwner));
            Assert.That(_manager.AttackHistory[2].PlayedBy, Is.EqualTo(PlayerId.Player2));
            Assert.That(_manager.AttackHistory[3].Card, Is.EqualTo(defending.SecondHalf));
            Assert.That(_manager.AttackHistory[3].OriginalOwner, Is.EqualTo(defending.SecondOwner));
            Assert.That(_manager.AttackHistory[3].PlayedBy, Is.EqualTo(PlayerId.Player2));
            Assert.That(_manager.AttackHistory[2].IsDeucedHalf, Is.True);
            Assert.That(_manager.AttackHistory[3].DeucedPairId, Is.EqualTo(defending.Id));
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
        }

        [Test]
        public void CardsOfADecidedDeucedFightStayAndCanMatchLaterAttack()
        {
            Card firstAttack = C(CardRank.Ten, CardSuit.Hearts);
            Card laterAttack = C(CardRank.Ten, CardSuit.Diamonds);
            DeucedPair defence = AddPair(5, CardRank.Jack, CardRank.Six);
            _state.Player1.AddCard(firstAttack);
            _state.Player1.AddCard(laterAttack);
            _state.Player2.AddCard(C(CardRank.Ace, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingCard(PlayerId.Player1, firstAttack);

            ComparisonResult result = _manager.PlayDefendingDeucedPair(PlayerId.Player2, defence.Id);
            Assert.That(result.IsValidDefence, Is.True);
            Assert.That(_state.DiscardPile, Is.Empty);
            Assert.That(_state.TableNormalCards, Is.EqualTo(new[] { firstAttack, defence.FirstHalf }));
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(3));
            Assert.That(_manager.AttackHistory[0].Card, Is.EqualTo(firstAttack));

            AttackPlayResult next = _manager.TryPlayAttackingCard(PlayerId.Player1, laterAttack);

            Assert.That(next.Succeeded, Is.True);
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(4));
        }

        [Test]
        public void ReturnedDeucedHalfCannotBeMatchedButTheHalfThatStayedCan()
        {
            Card firstAttack = C(CardRank.Ten, CardSuit.Hearts);
            Card laterAttack = C(CardRank.Six, CardSuit.Clubs);
            Card matchingAttack = C(CardRank.Jack, CardSuit.Clubs);
            _state.Player1.AddCard(matchingAttack);
            DeucedPair defence = AddPair(6, CardRank.Jack, CardRank.Six);
            _state.Player1.AddCard(firstAttack);
            _state.Player1.AddCard(laterAttack);
            _state.Player2.AddCard(C(CardRank.Ace, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingCard(PlayerId.Player1, firstAttack);
            _manager.PlayDefendingDeucedPair(PlayerId.Player2, defence.Id);

            Assert.That(_state.Player2.NormalCards, Does.Contain(defence.SecondHalf));
            Assert.That(_manager.AttackHistory[2].Card, Is.EqualTo(defence.SecondHalf));
            Assert.That(_manager.AttackHistory[2].OriginalOwner, Is.EqualTo(PlayerId.Player2));

            Assert.That(_manager.TryPlayAttackingCard(PlayerId.Player1, laterAttack).Succeeded, Is.False);
            Assert.That(_manager.TryPlayAttackingCard(PlayerId.Player1, matchingAttack).Succeeded, Is.True);
        }

        [Test]
        public void HistorySurvivesFuzzyStateAndAutoHandOfGodResolution()
        {
            DeucedPair attacking = AddPair(7, CardRank.Seven, CardRank.Eight);
            DeucedPair defending = AddPair(8, CardRank.Ten, CardRank.Jack);
            _state.Player2.AddCard(C(CardRank.Six, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attacking.Id);
            _manager.PlayDefendingDeucedPair(PlayerId.Player2, defending.Id);
            AttackHistoryEntry[] beforeAuto = new List<AttackHistoryEntry>(_manager.AttackHistory).ToArray();

            Assert.That(_state.IsFuzzyState, Is.True);
            _manager.StopAttack(PlayerId.Player1);
            _rolls.Enqueue(6); // Defender wins the first duel.
            _rolls.Enqueue(1); // Attacker loses the first duel.
            _manager.ExecuteAutoHandOfGod();

            CollectionAssert.AreEqual(beforeAuto, _manager.AttackHistory);
        }

        [Test]
        public void NewAttackClearsPreviousAttackHistory()
        {
            Card first = C(CardRank.Ace, CardSuit.Hearts);
            _state.Player1.AddCard(first);
            _state.Player1.AddCard(C(CardRank.King)); // Keeps the game going.
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingCard(PlayerId.Player1, first);
            _manager.DefenderCannotBeat(PlayerId.Player2);
            new AttackFinalizationService(new ReplenishmentManager(_state))
                .FinalizeAttack(_manager);

            _manager.BeginAttack(PlayerId.Player2, PlayerId.Player1);

            Assert.That(_manager.AttackHistory, Is.Empty);
            Card newFirst = C(CardRank.Six, CardSuit.Spades);
            _state.Player2.AddCard(newFirst);
            Assert.That(_manager.TryPlayAttackingCard(PlayerId.Player2, newFirst).Succeeded, Is.True);
            Assert.That(_manager.AttackHistory, Has.Count.EqualTo(1));
        }
    }
}
