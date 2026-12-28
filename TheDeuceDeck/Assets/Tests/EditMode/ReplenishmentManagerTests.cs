using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;

namespace TheDeucesDeck.Tests.EditMode
{
    public sealed class ReplenishmentManagerTests
    {
        [Test]
        public void AttackerReplenishesToSixIncludingTablePairParticipation()
        {
            GameState state = CreateGameWithTablePair();
            GiveNormalCards(state, PlayerId.Player1, 4);
            GiveNormalCards(state, PlayerId.Player2, 5);
            EndAttack(state);

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.EqualTo(1));
            Assert.That(result.DefenderNormalCardsDrawn, Is.Zero);
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(6));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(6));
        }

        [Test]
        public void DefenderReplenishesToSixIndependently()
        {
            GameState state = CreateGameWithTablePair();
            GiveNormalCards(state, PlayerId.Player1, 5);
            GiveNormalCards(state, PlayerId.Player2, 4);
            EndAttack(state);

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.Zero);
            Assert.That(result.DefenderNormalCardsDrawn, Is.EqualTo(1));
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(6));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(6));
        }

        [Test]
        public void ExistingTableDeucedParticipationCountsTowardSix()
        {
            GameState state = CreateGameWithTablePair();
            GiveNormalCards(state, PlayerId.Player1, 5);
            GiveNormalCards(state, PlayerId.Player2, 5);
            EndAttack(state);
            int pileBefore = state.DrawPileCount;

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.Zero);
            Assert.That(result.DefenderNormalCardsDrawn, Is.Zero);
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(6));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(6));
            Assert.That(result.RemainingDrawPileCount, Is.EqualTo(pileBefore));
        }

        [Test]
        public void PlayersAtOrAboveSixDrawNothing()
        {
            GameState state = CreateGameWithTablePair();
            GiveNormalCards(state, PlayerId.Player1, 6);
            GiveNormalCards(state, PlayerId.Player2, 7);
            EndAttack(state);
            int pileBefore = state.DrawPileCount;

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.Zero);
            Assert.That(result.DefenderNormalCardsDrawn, Is.Zero);
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(7));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(8));
            Assert.That(result.RemainingDrawPileCount, Is.EqualTo(pileBefore));
        }

        [Test]
        public void PlayersReplenishIndependentlyToTheirOwnNeeds()
        {
            GameState state = CreateGameWithTablePair();
            GiveNormalCards(state, PlayerId.Player1, 4); // 5 including pair
            GiveNormalCards(state, PlayerId.Player2, 3); // 4 including pair
            EndAttack(state);

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.EqualTo(1));
            Assert.That(result.DefenderNormalCardsDrawn, Is.EqualTo(2));
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(6));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(6));
        }

        [Test]
        public void EmptyDrawPileReturnsResultWithoutThrowing()
        {
            GameState state = CreateGameWithTablePair();
            GiveNormalCards(state, PlayerId.Player1, 2);
            GiveNormalCards(state, PlayerId.Player2, 2);
            DiscardUntilDrawPileCount(state, 0);
            EndAttack(state);

            ReplenishmentResult result = null;
            Assert.DoesNotThrow(() => result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2));

            Assert.That(result.AttackerNormalCardsDrawn, Is.Zero);
            Assert.That(result.DefenderNormalCardsDrawn, Is.Zero);
            Assert.That(result.LimitedByDeckExhaustion, Is.True);
            Assert.That(result.RemainingDrawPileCount, Is.Zero);
        }

        [Test]
        public void PartialReplenishmentUsesAvailableCardsInAttackerThenDefenderOrder()
        {
            GameState state = CreateGameWithTablePair();
            GiveNormalCards(state, PlayerId.Player1, 4);
            GiveNormalCards(state, PlayerId.Player2, 4);
            DiscardUntilDrawPileCount(state, 1);
            EndAttack(state);

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.EqualTo(1));
            Assert.That(result.DefenderNormalCardsDrawn, Is.Zero);
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(6));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(5));
            Assert.That(result.LimitedByDeckExhaustion, Is.True);
            Assert.That(result.RemainingDrawPileCount, Is.Zero);
        }

        [Test]
        public void InsufficientCardsSkipPairCreationWithoutCreatingOneHalf()
        {
            GameState state = CreateGame();
            GiveNormalCards(state, PlayerId.Player1, 6);
            GiveNormalCards(state, PlayerId.Player2, 6);
            DiscardUntilDrawPileCount(state, 1);
            EndAttack(state);

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.DeucedStatus, Is.EqualTo(DeucedMaintenanceStatus.SkippedInsufficientCards));
            Assert.That(result.CreatedPairId, Is.Null);
            Assert.That(state.TableDeucedPairs, Is.Empty);
            Assert.That(result.RemainingDrawPileCount, Is.EqualTo(1));
            Assert.That(result.LimitedByDeckExhaustion, Is.True);
        }

        [Test]
        public void CreatesOwnedSharedPairOnTableWhenNoPairRemains()
        {
            GameState state = CreateGame();
            GiveNormalCards(state, PlayerId.Player1, 3);
            GiveNormalCards(state, PlayerId.Player2, 3);
            EndAttack(state);
            Card expectedAttackerHalf = state.DrawPile[0];
            Card expectedDefenderHalf = state.DrawPile[1];

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.DeucedStatus, Is.EqualTo(DeucedMaintenanceStatus.Created));
            Assert.That(result.CreatedPairId, Is.EqualTo(1));
            Assert.That(state.TableDeucedPairs.Count, Is.EqualTo(1));
            DeucedPair pair = state.TableDeucedPairs[0];
            Assert.That(pair.FirstHalf, Is.EqualTo(expectedAttackerHalf));
            Assert.That(pair.FirstOwner, Is.EqualTo(PlayerId.Player1));
            Assert.That(pair.SecondHalf, Is.EqualTo(expectedDefenderHalf));
            Assert.That(pair.SecondOwner, Is.EqualTo(PlayerId.Player2));
            Assert.That(state.Player1.HasDeucedPair(pair.Id), Is.False);
            Assert.That(state.Player2.HasDeucedPair(pair.Id), Is.False);
            Assert.That(state.TablePlayOrder.Any(entry =>
                entry.Type == TablePlayType.DeucedPair && ReferenceEquals(entry.Pair, pair)), Is.True);
        }

        [Test]
        public void ExistingTablePairPreventsCreatingAnother()
        {
            GameState state = CreateGameWithTablePair();
            GiveNormalCards(state, PlayerId.Player1, 2);
            GiveNormalCards(state, PlayerId.Player2, 2);
            EndAttack(state);
            DeucedPair existingPair = state.TableDeucedPairs[0];
            int pileBefore = state.DrawPileCount;

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.DeucedStatus, Is.EqualTo(DeucedMaintenanceStatus.ExistingPairPreserved));
            Assert.That(result.CreatedPairId, Is.Null);
            Assert.That(state.TableDeucedPairs.Count, Is.EqualTo(1));
            Assert.That(ReferenceEquals(state.TableDeucedPairs[0], existingPair), Is.True);
            Assert.That(result.RemainingDrawPileCount, Is.EqualTo(pileBefore - 6));
        }

        [Test]
        public void MaintenanceDrawOrderIsPairThenAttackerThenDefenderAndPreservesAllCards()
        {
            GameState state = CreateGame();
            GiveNormalCards(state, PlayerId.Player1, 3);
            GiveNormalCards(state, PlayerId.Player2, 3);
            EndAttack(state);
            Card[] originalDrawOrder = state.DrawPile.ToArray();

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            DeucedPair pair = state.TableDeucedPairs[0];
            Assert.That(pair.FirstHalf, Is.EqualTo(originalDrawOrder[0]));
            Assert.That(pair.SecondHalf, Is.EqualTo(originalDrawOrder[1]));
            Assert.That(state.Player1.NormalCards.Skip(3).Take(2), Is.EqualTo(originalDrawOrder.Skip(2).Take(2)));
            Assert.That(state.Player2.NormalCards.Skip(3).Take(2), Is.EqualTo(originalDrawOrder.Skip(4).Take(2)));
            Assert.That(result.AttackerNormalCardsDrawn, Is.EqualTo(2));
            Assert.That(result.DefenderNormalCardsDrawn, Is.EqualTo(2));

            var allCards = new List<Card>();
            allCards.AddRange(state.DrawPile);
            allCards.AddRange(state.DiscardPile);
            allCards.AddRange(state.TableNormalCards);
            allCards.AddRange(state.Player1.NormalCards);
            allCards.AddRange(state.Player2.NormalCards);
            foreach (DeucedPair tablePair in state.TableDeucedPairs)
            {
                allCards.Add(tablePair.FirstHalf);
                allCards.Add(tablePair.SecondHalf);
            }
            Assert.That(allCards.Count, Is.EqualTo(DeckManager.TotalDeckSize));
            Assert.That(allCards.Distinct().Count(), Is.EqualTo(DeckManager.TotalDeckSize));
        }

        [Test]
        public void UnresolvedAttackOutcomeDoesNotMutateGameState()
        {
            GameState state = CreateGameWithTablePair();
            GiveNormalCards(state, PlayerId.Player1, 3);
            state.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            int pileBefore = state.DrawPileCount;

            Assert.Throws<InvalidOperationException>(() => new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2));

            Assert.That(state.DrawPileCount, Is.EqualTo(pileBefore));
            Assert.That(state.Player1.NormalCardCount, Is.EqualTo(3));
        }

        [Test]
        public void LinkedPairInHandPreventsCreatingAnother()
        {
            GameState state = CreateGameWithTablePair();
            DeucedPair existingPair = state.TableDeucedPairs[0];
            state.ReturnDeucedPairToBothHands(existingPair.Id);
            GiveNormalCards(state, PlayerId.Player1, 2);
            GiveNormalCards(state, PlayerId.Player2, 2);
            EndAttack(state);
            int pileBefore = state.DrawPileCount;

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.DeucedStatus, Is.EqualTo(DeucedMaintenanceStatus.ExistingPairPreserved));
            Assert.That(result.CreatedPairId, Is.Null);
            Assert.That(state.TableDeucedPairs.Count, Is.EqualTo(0));
            Assert.That(state.Player1.DeucedCards.Single(), Is.SameAs(existingPair));
            Assert.That(result.RemainingDrawPileCount, Is.EqualTo(pileBefore - 6));
        }

        private static GameState CreateGame()
        {
            var state = new GameState();
            new DeckManager(max => max - 1).InitializeDeck(state);
            return state;
        }

        private static GameState CreateGameWithTablePair()
        {
            GameState state = CreateGame();
            Card firstHalf = DrawOne(state);
            Card secondHalf = DrawOne(state);
            var pair = new DeucedPair(
                1,
                firstHalf,
                PlayerId.Player1,
                secondHalf,
                PlayerId.Player2);
            state.AddDeucedPairToBothHands(pair);
            state.PlayDeucedPair(pair.Id);
            return state;
        }

        private static void GiveNormalCards(GameState state, PlayerId playerId, int count)
        {
            PlayerState player = state.GetPlayer(playerId);
            for (int i = 0; i < count; i++)
                player.AddCard(DrawOne(state));
        }

        private static Card DrawOne(GameState state)
        {
            Assert.That(state.TryDrawTopCard(out Card card), Is.True);
            return card;
        }

        private static void DiscardUntilDrawPileCount(GameState state, int targetCount)
        {
            while (state.DrawPileCount > targetCount)
                state.AddToDiscardPile(DrawOne(state));
        }

        private static void EndAttack(GameState state)
        {
            state.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            state.SetAttackOutcome(AttackOutcome.Failed);
        }
    }
}
