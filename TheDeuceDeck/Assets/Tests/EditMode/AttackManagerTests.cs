using System;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.Rules;

namespace TheDeucesDeck.Tests.EditMode
{
    public class AttackManagerTests
    {
        private GameState _state;
        private AttackManager _manager;

        [SetUp]
        public void SetUp()
        {
            _state = new GameState();
            _manager = new AttackManager(
                _state,
                new CardComparisonEngine(),
                new ComparisonResultApplier());
        }

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);

        private DeucedPair Pair(int id, CardRank first, CardRank second)
        {
            var pair = new DeucedPair(id, C(first), PlayerId.Player1, C(second, CardSuit.Spades), PlayerId.Player2);
            _state.AddDeucedPairToBothHands(pair);
            return pair;
        }

        private void BeginWithNormalAttack(Card attack, Card defense)
        {
            _state.Player1.AddCard(attack);
            _state.Player2.AddCard(defense);
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingCard(PlayerId.Player1, attack);
        }

        [Test]
        public void Constructor_RejectsNullDependencies()
        {
            Assert.Throws<ArgumentNullException>(() => new AttackManager(null, new CardComparisonEngine(), new ComparisonResultApplier()));
            Assert.Throws<ArgumentNullException>(() => new AttackManager(new GameState(), null, new ComparisonResultApplier()));
            Assert.Throws<ArgumentNullException>(() => new AttackManager(new GameState(), new CardComparisonEngine(), null));
        }

        [Test]
        public void BeginAttack_SetsRolesAndAttackerPhase_AndRejectsSecondActiveAttack()
        {
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
            Assert.That(_state.CurrentAttacker, Is.EqualTo(PlayerId.Player1));
            Assert.That(_state.CurrentDefender, Is.EqualTo(PlayerId.Player2));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
            Assert.Throws<InvalidOperationException>(() => _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2));
        }

        [Test]
        public void BeginAttack_RejectsSamePlayer()
        {
            Assert.Throws<ArgumentException>(() => _manager.BeginAttack(PlayerId.Player1, PlayerId.Player1));
            Assert.That(_state.CurrentAttacker, Is.Null);
        }

        [Test]
        public void PlayValidation_RejectsWrongPlayerAndWrongPhase()
        {
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            Assert.Throws<InvalidOperationException>(() => _manager.PlayAttackingCard(PlayerId.Player2, C(CardRank.Ten)));
            Assert.Throws<InvalidOperationException>(() => _manager.PlayDefendingCard(PlayerId.Player2, C(CardRank.Jack)));

            Card attack = C(CardRank.Ten);
            _state.Player1.AddCard(attack);
            _manager.PlayAttackingCard(PlayerId.Player1, attack);
            Assert.Throws<InvalidOperationException>(() => _manager.PlayAttackingCard(PlayerId.Player1, C(CardRank.Queen)));
            Assert.Throws<InvalidOperationException>(() => _manager.PlayDefendingCard(PlayerId.Player1, C(CardRank.Jack)));
        }

        [Test]
        public void NormalAgainstNormal_ValidDefenceReturnsToAttackerPhase()
        {
            BeginWithNormalAttack(C(CardRank.Ten), C(CardRank.Jack));
            _state.Player2.AddCard(C(CardRank.Queen));

            ComparisonResult result = _manager.PlayDefendingCard(PlayerId.Player2, C(CardRank.Jack));

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
            Assert.That(_state.TableNormalCards, Has.Count.EqualTo(2));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
            Assert.That(_manager.LatestAttackingCard.Value.Rank, Is.EqualTo(CardRank.Ten));
            Assert.That(_manager.LatestDefendingCard.Value.Rank, Is.EqualTo(CardRank.Jack));
        }

        [Test]
        public void DeucedAgainstNormal_ValidDefenceAppliesPairResolution()
        {
            DeucedPair attack = Pair(1, CardRank.Seven, CardRank.Nine);
            Card defense = C(CardRank.Eight);
            _state.Player2.AddCard(defense);
            _state.Player2.AddCard(C(CardRank.Queen, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attack.Id);

            ComparisonResult result = _manager.PlayDefendingCard(PlayerId.Player2, defense);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            Assert.That(_state.TableDeucedPairs, Is.Empty);
            CollectionAssert.Contains(_state.TableNormalCards, attack.FirstHalf);
            CollectionAssert.Contains(_state.Player2.NormalCards, attack.SecondHalf);
            CollectionAssert.Contains(_state.TableNormalCards, defense);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
        }

        [Test]
        public void NormalAgainstDeuced_ValidDefenceAppliesPairResolution()
        {
            Card attack = C(CardRank.Eight, CardSuit.Spades);
            _state.Player1.AddCard(attack);
            DeucedPair defense = Pair(2, CardRank.Seven, CardRank.Jack);
            _state.Player2.AddCard(C(CardRank.Queen, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingCard(PlayerId.Player1, attack);

            ComparisonResult result = _manager.PlayDefendingDeucedPair(PlayerId.Player2, defense.Id);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            Assert.That(_state.TableDeucedPairs, Is.Empty);
            CollectionAssert.Contains(_state.Player1.NormalCards, defense.FirstHalf);
            Assert.That(_state.TableNormalCards, Is.EquivalentTo(new[] { attack, defense.SecondHalf }));
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
        }

        [Test]
        public void DeucedAgainstDeuced_CreatesFuzzyPairsAndAllowsNextAttackerAndDefenderPlays()
        {
            DeucedPair attack = Pair(3, CardRank.Seven, CardRank.Nine);
            DeucedPair defense = Pair(4, CardRank.Eight, CardRank.Ten);
            Card nextAttack = C(CardRank.Nine, CardSuit.Diamonds);
            Card nextDefense = C(CardRank.Ace, CardSuit.Diamonds);
            _state.Player1.AddCard(nextAttack);
            _state.Player2.AddCard(nextDefense);
            _state.Player2.AddCard(C(CardRank.King, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attack.Id);

            ComparisonResult result = _manager.PlayDefendingDeucedPair(PlayerId.Player2, defense.Id);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.FuzzyStateCreated));
            Assert.That(_state.IsFuzzyState, Is.True);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
            Assert.That(_state.TableDeucedPairs, Has.Count.EqualTo(2));
            _manager.PlayAttackingCard(PlayerId.Player1, nextAttack);
            ComparisonResult nextResult = _manager.PlayDefendingCard(PlayerId.Player2, nextDefense);

            Assert.That(nextResult.Status, Is.EqualTo(ComparisonStatus.ValidDefence));
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
            Assert.That(_state.IsFuzzyState, Is.True);
            Assert.That(_state.FuzzyPairs, Has.Count.EqualTo(2));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
        }

        [Test]
        public void MultipleDeucedAgainstDeucedDefences_CoexistAsFuzzyPairs()
        {
            DeucedPair attackOne = Pair(5, CardRank.Seven, CardRank.Nine);
            DeucedPair defenceOne = Pair(6, CardRank.Eight, CardRank.Ten);
            DeucedPair attackTwo = Pair(7, CardRank.Eight, CardRank.Jack);
            DeucedPair defenceTwo = Pair(8, CardRank.King, CardRank.Ace);
            _state.Player2.AddCard(C(CardRank.Six, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);

            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attackOne.Id);
            _manager.PlayDefendingDeucedPair(PlayerId.Player2, defenceOne.Id);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attackTwo.Id);
            _manager.PlayDefendingDeucedPair(PlayerId.Player2, defenceTwo.Id);

            Assert.That(_state.FuzzyPairs, Has.Count.EqualTo(4));
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);

            Assert.That(_state.ResolveFuzzyPair(attackOne.Id), Is.True);
            Assert.That(_state.FuzzyPairs, Has.Count.EqualTo(3));
            Assert.That(_state.IsFuzzyState, Is.True);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
        }

        [Test]
        public void InvalidDefenceWhileFuzzyPairsExist_DoesNotMutateAttackOrGameState()
        {
            DeucedPair attack = Pair(13, CardRank.Seven, CardRank.Nine);
            DeucedPair defence = Pair(14, CardRank.Eight, CardRank.Ten);
            Card nextAttack = C(CardRank.Nine, CardSuit.Diamonds);
            Card invalidDefence = C(CardRank.Six, CardSuit.Diamonds);
            _state.Player1.AddCard(nextAttack);
            _state.Player2.AddCard(invalidDefence);
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attack.Id);
            _manager.PlayDefendingDeucedPair(PlayerId.Player2, defence.Id);
            _manager.PlayAttackingCard(PlayerId.Player1, nextAttack);

            int playerOneCards = _state.Player1.CardCount;
            int playerTwoCards = _state.Player2.CardCount;
            int tableEntries = _state.TablePlayOrder.Count;
            int fuzzyPairs = _state.FuzzyPairs.Count;
            AttackPhase phase = _manager.Phase;

            ComparisonResult result = _manager.PlayDefendingCard(
                PlayerId.Player2, invalidDefence);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.InvalidDefence));
            Assert.That(_state.Player1.CardCount, Is.EqualTo(playerOneCards));
            Assert.That(_state.Player2.CardCount, Is.EqualTo(playerTwoCards));
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(tableEntries));
            Assert.That(_state.FuzzyPairs, Has.Count.EqualTo(fuzzyPairs));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
            Assert.That(_manager.Phase, Is.EqualTo(phase));
            Assert.That(_manager.LatestAttackingCard, Is.EqualTo(nextAttack));
            Assert.That(_manager.LatestDefendingCard, Is.Null);
        }

        [Test]
        public void SuccessfulAttack_LeavesUnresolvedPairsAndNormalCardsOnTheTable()
        {
            Card attackOne = C(CardRank.Jack, CardSuit.Diamonds);
            Card defenceOne = C(CardRank.Queen, CardSuit.Diamonds);
            Card attackTwo = C(CardRank.Jack, CardSuit.Clubs);
            Card unableToDefend = C(CardRank.Six, CardSuit.Spades);
            _state.Player1.AddCard(attackOne);
            _state.Player1.AddCard(attackTwo);
            _state.Player2.AddCard(defenceOne);
            _state.Player2.AddCard(unableToDefend);

            DeucedPair fuzzyAttack = Pair(9, CardRank.Queen, CardRank.Nine);
            DeucedPair fuzzyDefence = Pair(10, CardRank.Eight, CardRank.Ten);

            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingCard(PlayerId.Player1, attackOne);
            _manager.PlayDefendingCard(PlayerId.Player2, defenceOne);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, fuzzyAttack.Id);
            _manager.PlayDefendingDeucedPair(PlayerId.Player2, fuzzyDefence.Id);
            _manager.PlayAttackingCard(PlayerId.Player1, attackTwo);

            _manager.TakeCards(PlayerId.Player2);

            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.Ended));
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Successful));
            Assert.That(_state.IsFuzzyState, Is.False);
            Assert.That(_state.TableDeucedPairs, Is.EquivalentTo(new[] { fuzzyAttack, fuzzyDefence }));
            Assert.That(_state.TableNormalCards, Has.Count.EqualTo(3));
            CollectionAssert.Contains(_state.TableNormalCards, attackOne);
            CollectionAssert.Contains(_state.TableNormalCards, defenceOne);
            CollectionAssert.Contains(_state.TableNormalCards, attackTwo);

            Assert.That(_state.Player1.DeucedCards, Is.Empty);
            Assert.Throws<InvalidOperationException>(
                () => _manager.TakeCards(PlayerId.Player2));
        }

        [Test]
        public void InvalidDefence_ReturnsResultWithoutMutatingGameState()
        {
            Card attack = C(CardRank.Ten);
            Card defense = C(CardRank.Nine);
            BeginWithNormalAttack(attack, defense);
            int p1Count = _state.Player1.CardCount;
            int p2Count = _state.Player2.CardCount;
            int tableCount = _state.TablePlayOrder.Count;

            ComparisonResult result = _manager.PlayDefendingCard(PlayerId.Player2, defense);

            Assert.That(result.Status, Is.EqualTo(ComparisonStatus.InvalidDefence));
            Assert.That(_state.Player1.CardCount, Is.EqualTo(p1Count));
            Assert.That(_state.Player2.CardCount, Is.EqualTo(p2Count));
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(tableCount));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
            CollectionAssert.Contains(_state.Player2.NormalCards, defense);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingDefenderPlay));
        }

        [Test]
        public void MissingCardOrPair_IsRejectedWithoutMovingCards()
        {
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            Assert.Throws<InvalidOperationException>(() => _manager.PlayAttackingCard(PlayerId.Player1, C(CardRank.Ten)));
            Assert.Throws<InvalidOperationException>(() => _manager.PlayAttackingDeucedPair(PlayerId.Player1, 999));
            Assert.That(_state.TablePlayOrder, Is.Empty);

            Card attack = C(CardRank.Ten);
            _state.Player1.AddCard(attack);
            _manager.PlayAttackingCard(PlayerId.Player1, attack);
            Assert.Throws<InvalidOperationException>(() => _manager.PlayDefendingCard(PlayerId.Player2, C(CardRank.Jack)));
            Assert.Throws<InvalidOperationException>(() => _manager.PlayDefendingDeucedPair(PlayerId.Player2, 999));
            Assert.That(_state.TablePlayOrder, Has.Count.EqualTo(1));
        }

        [Test]
        public void TakeCards_EndsWithProvisionalSuccessfulOutcome()
        {
            BeginWithNormalAttack(C(CardRank.Ten), C(CardRank.Nine));

            _manager.TakeCards(PlayerId.Player2);

            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.Ended));
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Successful));
            Assert.That(_state.TableNormalCards, Has.Count.EqualTo(1));
        }

        [Test]
        public void TakeCards_IsAllowedWhenLegalDefenceExistsButOnlyOnTheDefendersTurn()
        {
            BeginWithNormalAttack(C(CardRank.Ten), C(CardRank.Jack));

            Assert.Throws<InvalidOperationException>(() => _manager.TakeCards(PlayerId.Player1));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);

            _manager.TakeCards(PlayerId.Player2);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.Ended));
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Successful));
        }

        [Test]
        public void DefenderUsingLastNormalCard_EndsWithProvisionalFailedOutcome()
        {
            BeginWithNormalAttack(C(CardRank.Ten), C(CardRank.Jack));

            _manager.PlayDefendingCard(PlayerId.Player2, C(CardRank.Jack));

            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.Ended));
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Failed));
            Assert.That(_state.TableNormalCards, Has.Count.EqualTo(2));
        }

        [Test]
        public void FailedAttackWithUnresolvedFuzzyPairs_EntersPendingAutoHandOfGodState()
        {
            DeucedPair attack = Pair(11, CardRank.Seven, CardRank.Nine);
            DeucedPair defence = Pair(12, CardRank.Eight, CardRank.Ten);
            _state.Player2.AddCard(C(CardRank.Six, CardSuit.Clubs));
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attack.Id);
            _manager.PlayDefendingDeucedPair(PlayerId.Player2, defence.Id);

            _manager.StopAttack(PlayerId.Player1);

            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.PendingAutoHandOfGod));
            Assert.That(_manager.Phase, Is.Not.EqualTo(AttackPhase.Ended));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
            Assert.That(_state.FuzzyPairs, Has.Count.EqualTo(2));
            Assert.Throws<InvalidOperationException>(
                () => _manager.BeginAttack(PlayerId.Player2, PlayerId.Player1));
        }

        [Test]
        public void DefenderUsingLastDeucedCardWithFuzzyPairs_EntersPendingAutoHandOfGodState()
        {
            DeucedPair attack = Pair(15, CardRank.Seven, CardRank.Nine);
            DeucedPair defence = Pair(16, CardRank.Eight, CardRank.Ten);
            _manager.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            _manager.PlayAttackingDeucedPair(PlayerId.Player1, attack.Id);

            _manager.PlayDefendingDeucedPair(PlayerId.Player2, defence.Id);

            Assert.That(_state.Player2.CardCount, Is.Zero);
            Assert.That(_state.IsFuzzyState, Is.True);
            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.PendingAutoHandOfGod));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
        }

        [Test]
        public void AttackerCanStopAfterSuccessfulDefence_WithProvisionalFailedOutcome()
        {
            BeginWithNormalAttack(C(CardRank.Ten), C(CardRank.Jack));
            _state.Player2.AddCard(C(CardRank.Queen));
            _manager.PlayDefendingCard(PlayerId.Player2, C(CardRank.Jack));

            _manager.StopAttack(PlayerId.Player1);

            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.Ended));
            Assert.That(_state.CurrentAttackOutcome, Is.EqualTo(AttackOutcome.Failed));
        }

        [Test]
        public void EndedAttackCanBeFollowedByNewAttack()
        {
            _state.Player1.AddCard(C(CardRank.Six)); // Keeps the game going.
            BeginWithNormalAttack(C(CardRank.Ten), C(CardRank.Nine));
            _manager.TakeCards(PlayerId.Player2);
            Assert.Throws<InvalidOperationException>(() =>
                _manager.BeginAttack(PlayerId.Player2, PlayerId.Player1));
            new AttackFinalizationService(new ReplenishmentManager(_state))
                .FinalizeAttack(_manager);
            _manager.BeginAttack(PlayerId.Player2, PlayerId.Player1);

            Assert.That(_manager.Phase, Is.EqualTo(AttackPhase.AwaitingAttackerPlay));
            Assert.That(_state.CurrentAttacker, Is.EqualTo(PlayerId.Player2));
            Assert.That(_state.CurrentAttackOutcome, Is.Null);
        }
    }
}
