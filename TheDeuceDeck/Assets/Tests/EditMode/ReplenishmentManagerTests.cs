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
        public void AttackerReplenishesToHandSizeIncludingTablePairs()
        {
            GameState state = CreateGameWithTablePairs();
            GiveNormalCards(state, PlayerId.Player1, 2);
            GiveNormalCards(state, PlayerId.Player2, 3);
            EndAttack(state);

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.EqualTo(1));
            Assert.That(result.DefenderNormalCardsDrawn, Is.Zero);
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(7));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(7));
        }

        [Test]
        public void DefenderReplenishesToHandSizeIndependently()
        {
            GameState state = CreateGameWithTablePairs();
            GiveNormalCards(state, PlayerId.Player1, 3);
            GiveNormalCards(state, PlayerId.Player2, 2);
            EndAttack(state);

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.Zero);
            Assert.That(result.DefenderNormalCardsDrawn, Is.EqualTo(1));
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(7));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(7));
        }

        [Test]
        public void ExistingTableDeucedParticipationCountsTowardHandSize()
        {
            GameState state = CreateGameWithTablePairs();
            GiveNormalCards(state, PlayerId.Player1, 3);
            GiveNormalCards(state, PlayerId.Player2, 3);
            EndAttack(state);
            int pileBefore = state.DrawPileCount;

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.Zero);
            Assert.That(result.DefenderNormalCardsDrawn, Is.Zero);
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(7));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(7));
            Assert.That(result.RemainingDrawPileCount, Is.EqualTo(pileBefore));
        }

        [Test]
        public void PlayersAtOrAboveHandSizeDrawNothing()
        {
            GameState state = CreateGameWithTablePairs();
            GiveNormalCards(state, PlayerId.Player1, 4);
            GiveNormalCards(state, PlayerId.Player2, 5);
            EndAttack(state);
            int pileBefore = state.DrawPileCount;

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.Zero);
            Assert.That(result.DefenderNormalCardsDrawn, Is.Zero);
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(8));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(9));
            Assert.That(result.RemainingDrawPileCount, Is.EqualTo(pileBefore));
        }

        [Test]
        public void PlayersReplenishIndependentlyToTheirOwnNeeds()
        {
            GameState state = CreateGameWithTablePairs();
            GiveNormalCards(state, PlayerId.Player1, 2); // 6 including pairs
            GiveNormalCards(state, PlayerId.Player2, 1); // 5 including pairs
            EndAttack(state);

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.EqualTo(1));
            Assert.That(result.DefenderNormalCardsDrawn, Is.EqualTo(2));
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(7));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(7));
        }

        [Test]
        public void EmptyDrawPileReturnsResultWithoutThrowing()
        {
            GameState state = CreateGameWithTablePairs();
            GiveNormalCards(state, PlayerId.Player1, 0);
            GiveNormalCards(state, PlayerId.Player2, 0);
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
            GameState state = CreateGameWithTablePairs();
            GiveNormalCards(state, PlayerId.Player1, 2);
            GiveNormalCards(state, PlayerId.Player2, 2);
            DiscardUntilDrawPileCount(state, 1);
            EndAttack(state);

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.AttackerNormalCardsDrawn, Is.EqualTo(1));
            Assert.That(result.DefenderNormalCardsDrawn, Is.Zero);
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(7));
            Assert.That(result.DefenderFinalCardCount, Is.EqualTo(6));
            Assert.That(result.LimitedByDeckExhaustion, Is.True);
            Assert.That(result.RemainingDrawPileCount, Is.Zero);
        }

        [Test]
        public void InsufficientCardsSkipPairCreationWithoutCreatingOneHalf()
        {
            GameState state = CreateGame();
            GiveNormalCards(state, PlayerId.Player1, 7);
            GiveNormalCards(state, PlayerId.Player2, 7);
            DiscardUntilDrawPileCount(state, 1);
            EndAttack(state);

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.DeucedStatus, Is.EqualTo(DeucedMaintenanceStatus.SkippedInsufficientCards));
            Assert.That(result.CreatedPairCount, Is.Zero);
            Assert.That(state.TableDeucedPairs, Is.Empty);
            Assert.That(result.RemainingDrawPileCount, Is.EqualTo(1));
            Assert.That(result.LimitedByDeckExhaustion, Is.True);
        }

        [Test]
        public void CreatesOwnedSharedPairsOnTableWhenNoneRemain()
        {
            GameState state = CreateGame();
            GiveNormalCards(state, PlayerId.Player1, 4);
            GiveNormalCards(state, PlayerId.Player2, 4);
            EndAttack(state);
            Card expectedAttackerHalf = state.DrawPile[0];
            Card expectedDefenderHalf = state.DrawPile[1];

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.DeucedStatus, Is.EqualTo(DeucedMaintenanceStatus.Created));
            Assert.That(result.CreatedPairCount, Is.EqualTo(4));
            Assert.That(state.TableDeucedPairs.Count, Is.EqualTo(4));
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
        public void FourTablePairsPreventCreatingAnother()
        {
            GameState state = CreateGameWithTablePairs();
            EndAttack(state);
            DeucedPair existingPair = state.TableDeucedPairs[0];
            int pileBefore = state.DrawPileCount;

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.DeucedStatus, Is.EqualTo(DeucedMaintenanceStatus.ExistingPairsPreserved));
            Assert.That(result.CreatedPairCount, Is.Zero);
            Assert.That(state.TableDeucedPairs.Count, Is.EqualTo(4));
            Assert.That(ReferenceEquals(state.TableDeucedPairs[0], existingPair), Is.True);
            Assert.That(result.RemainingDrawPileCount, Is.EqualTo(pileBefore - 6));
        }

        [Test]
        public void MaintenanceDrawOrderIsPairsThenAttackerThenDefenderAndPreservesAllCards()
        {
            GameState state = CreateGame();
            GiveNormalCards(state, PlayerId.Player1, 1);
            GiveNormalCards(state, PlayerId.Player2, 1);
            EndAttack(state);
            Card[] originalDrawOrder = state.DrawPile.ToArray();

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(state.TableDeucedPairs.SelectMany(pair => new[] { pair.FirstHalf, pair.SecondHalf }),
                Is.EqualTo(originalDrawOrder.Take(8)));
            Assert.That(state.Player1.NormalCards.Skip(1), Is.EqualTo(originalDrawOrder.Skip(8).Take(2)));
            Assert.That(state.Player2.NormalCards.Skip(1), Is.EqualTo(originalDrawOrder.Skip(10).Take(2)));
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
            GameState state = CreateGameWithTablePairs();
            GiveNormalCards(state, PlayerId.Player1, 1);
            state.BeginAttack(PlayerId.Player1, PlayerId.Player2);
            int pileBefore = state.DrawPileCount;

            Assert.Throws<InvalidOperationException>(() => new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2));

            Assert.That(state.DrawPileCount, Is.EqualTo(pileBefore));
            Assert.That(state.Player1.NormalCardCount, Is.EqualTo(1));
        }

        [Test]
        public void LinkedPairInHandCountsTowardFour()
        {
            GameState state = CreateGameWithTablePairs();
            DeucedPair existingPair = state.TableDeucedPairs[0];
            state.ReturnDeucedPairToBothHands(existingPair.Id);
            EndAttack(state);
            int pileBefore = state.DrawPileCount;

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.DeucedStatus, Is.EqualTo(DeucedMaintenanceStatus.ExistingPairsPreserved));
            Assert.That(result.CreatedPairCount, Is.Zero);
            Assert.That(state.TableDeucedPairs.Count, Is.EqualTo(3));
            Assert.That(state.Player1.DeucedCards.Single(), Is.SameAs(existingPair));
            Assert.That(result.RemainingDrawPileCount, Is.EqualTo(pileBefore - 6));
        }

        [TestCase(1, 20, 3)]
        [TestCase(3, 20, 1)]
        [TestCase(1, 5, 2)] // Two pairs, then one card for the attacker.
        public void MissingPairsAreToppedUpWhileTheDeckLasts(int existing, int drawPile, int created)
        {
            GameState state = CreateGameWithTablePairs(existing);
            DiscardUntilDrawPileCount(state, drawPile);
            EndAttack(state);

            ReplenishmentResult result = new ReplenishmentManager(state)
                .ReplenishAfterAttack(PlayerId.Player1, PlayerId.Player2);

            Assert.That(result.DeucedStatus, Is.EqualTo(DeucedMaintenanceStatus.Created));
            Assert.That(result.CreatedPairCount, Is.EqualTo(created));
            Assert.That(state.TableDeucedPairs.Select(pair => pair.Id),
                Is.EqualTo(Enumerable.Range(1, existing + created)));
            Assert.That(result.LimitedByDeckExhaustion, Is.EqualTo(drawPile == 5));
            Assert.That(result.AttackerFinalCardCount, Is.EqualTo(drawPile == 5 ? 4 : 7));
        }

        private static GameState CreateGame()
        {
            var state = new GameState();
            new DeckManager(max => max - 1).InitializeDeck(state);
            return state;
        }

        private static GameState CreateGameWithTablePairs(int pairs = 4)
        {
            GameState state = CreateGame();
            for (int id = 1; id <= pairs; id++)
            {
                state.AddDeucedPairToBothHands(new DeucedPair(
                    id, DrawOne(state), PlayerId.Player1, DrawOne(state), PlayerId.Player2));
                state.PlayDeucedPair(id);
            }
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
