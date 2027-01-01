using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;
using TheDeucesDeck.UI;

namespace TheDeucesDeck.Tests.EditMode
{
    public class CardOriginTests
    {
        private const PlayerId P1 = PlayerId.Player1;
        private const PlayerId P2 = PlayerId.Player2;

        private static Card C(CardRank rank, CardSuit suit = CardSuit.Hearts) => new(rank, suit);

        // See TestDecks.Stacked for the cards.
        private static GameSession Stacked()
        {
            var rolls = new Queue<int>(new[] { 6, 1 });
            return new GameSession(TestDecks.Stacked(), rolls.Dequeue);
        }

        [Test]
        public void NewGame_DealsEverythingFromTheDeck()
        {
            TableSnapshot now = Stacked().CaptureTable();

            Assert.That(CardOrigin.OfTableCards(null, now), Is.EqualTo(new[]
            {
                CardOrigin.Deck, CardOrigin.Deck, CardOrigin.Deck, CardOrigin.Deck,
                CardOrigin.Deck, CardOrigin.Deck, CardOrigin.Deck, CardOrigin.Deck
            }));
            Assert.That(CardOrigin.OfHandCard(null, P1, C(CardRank.Six)), Is.EqualTo(CardOrigin.Deck));
            Assert.That(CardOrigin.OfHiddenHand(null, now, P2).All(o => o.Equals(CardOrigin.Deck)), Is.True);
            Assert.That(CardOrigin.OfDiscards(null, now).Count, Is.EqualTo(0));
        }

        [Test]
        public void PlayedCard_ComesFromItsOwnersHandAndPairsStay()
        {
            GameSession session = Stacked();
            TableSnapshot before = session.CaptureTable();
            session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));

            Assert.That(CardOrigin.OfTableCards(before, session.CaptureTable()), Is.EqualTo(new[]
            {
                CardOrigin.Table(0), CardOrigin.Table(1), CardOrigin.Table(2), CardOrigin.Table(3),
                CardOrigin.Table(4), CardOrigin.Table(5), CardOrigin.Table(6), CardOrigin.Table(7),
                CardOrigin.Hand(P1)
            }));
        }

        [Test]
        public void DefendingPair_SplitsFromItsPlaceAndDiscardsLeaveTheTable()
        {
            GameSession session = Stacked();
            session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));
            TableSnapshot before = session.CaptureTable();
            session.Play(GameMove.DefendWithPair(P2, 1));
            TableSnapshot now = session.CaptureTable();

            // Now: pairs 2 to 4, the attack, then the ace half of pair 1.
            Assert.That(CardOrigin.OfTableCards(before, now), Is.EqualTo(new[]
            {
                CardOrigin.Table(2), CardOrigin.Table(3), CardOrigin.Table(4), CardOrigin.Table(5),
                CardOrigin.Table(6), CardOrigin.Table(7), CardOrigin.Table(8),
                CardOrigin.Table(0)
            }));
            Assert.That(CardOrigin.OfHandCard(before, P2, C(CardRank.Seven, CardSuit.Diamonds)),
                Is.EqualTo(CardOrigin.Table(1)));
            Assert.That(CardOrigin.OfDiscards(before, now), Is.Empty);

            session.Play(GameMove.StopAttack(P1));
            Assert.That(CardOrigin.OfDiscards(now, session.CaptureTable()), Is.EquivalentTo(new[]
            {
                (C(CardRank.Nine), CardOrigin.Table(6)), (C(CardRank.Ace), CardOrigin.Table(7))
            }));
        }

        [Test]
        public void HiddenHand_ShowsNewCardsLastWhateverTheirRank()
        {
            GameSession session = Stacked();
            session.Play(GameMove.AttackWithCard(P1, C(CardRank.Nine)));
            session.Play(GameMove.DefendWithCard(P2, C(CardRank.Ten)));
            TableSnapshot before = session.CaptureTable();
            session.Play(GameMove.StopAttack(P1));

            // Player2 keeps J and K and draws one card of another suit.
            Assert.That(CardOrigin.OfHiddenHand(before, session.CaptureTable(), P2), Is.EqualTo(new[]
            {
                CardOrigin.Hand(P2), CardOrigin.Hand(P2), CardOrigin.Deck
            }));
        }

        [Test]
        public void RandomGames_EveryOriginIsWhereTheCardReallyWas()
        {
            for (int seed = 0; seed < 100; seed++)
            {
                var random = new Random(seed);
                GameSession session = GameSession.CreateNew(seed);
                TableSnapshot before = session.CaptureTable();
                while (!session.IsGameOver)
                {
                    session.Play(session.LegalMoves[random.Next(session.LegalMoves.Count)]);
                    TableSnapshot now = session.CaptureTable();

                    IReadOnlyList<Card> table = CardOrigin.TableCards(now);
                    IReadOnlyList<CardOrigin> origins = CardOrigin.OfTableCards(before, now);
                    Assert.That(origins.Count, Is.EqualTo(table.Count));
                    Assert.That(origins.Where(o => o.Place == CardPlace.Table).Distinct().Count(),
                        Is.EqualTo(origins.Count(o => o.Place == CardPlace.Table)));
                    for (int i = 0; i < table.Count; i++)
                        AssertWasThere(before, table[i], origins[i], seed);

                    foreach (PlayerId player in new[] { P1, P2 })
                    {
                        foreach (Card card in now.GetHand(player))
                            AssertWasThere(before, card, CardOrigin.OfHandCard(before, player, card), seed);
                        Assert.That(CardOrigin.OfHiddenHand(before, now, player).Count,
                            Is.EqualTo(now.GetHand(player).Count));
                    }
                    foreach ((Card card, CardOrigin origin) in CardOrigin.OfDiscards(before, now))
                        AssertWasThere(before, card, origin, seed);
                    before = now;
                }
            }
        }

        private static void AssertWasThere(TableSnapshot before, Card card, CardOrigin origin, int seed)
        {
            IReadOnlyList<Card> table = CardOrigin.TableCards(before);
            bool isRight = origin.Place switch
            {
                CardPlace.Table => table[origin.TableIndex].Equals(card),
                CardPlace.Hand => before.GetHand(origin.Player).Contains(card),
                _ => !table.Contains(card) && !before.GetHand(P1).Contains(card) &&
                    !before.GetHand(P2).Contains(card) && !before.DiscardPile.Contains(card)
            };
            if (!isRight)
                Assert.Fail($"Seed {seed}: {card} did not come from {origin.Place}.");
        }
    }
}
