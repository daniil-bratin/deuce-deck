using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;

namespace TheDeucesDeck.UI
{
    public enum CardPlace
    {
        Deck,
        Hand,
        Table
    }

    /// <summary>Where a card was on an earlier table, so that it can slide from there.</summary>
    public readonly struct CardOrigin
    {
        public CardPlace Place { get; }

        /// <summary>Whose hand it was. Only for CardPlace.Hand.</summary>
        public PlayerId Player { get; }

        /// <summary>The position in TableCards. Only for CardPlace.Table.</summary>
        public int TableIndex { get; }

        private CardOrigin(CardPlace place, PlayerId player, int tableIndex)
        {
            Place = place;
            Player = player;
            TableIndex = tableIndex;
        }

        public static CardOrigin Deck => new(CardPlace.Deck, default, -1);
        public static CardOrigin Hand(PlayerId player) => new(CardPlace.Hand, player, -1);
        public static CardOrigin Table(int index) => new(CardPlace.Table, default, index);

        /// <summary>Every DEUCED half and every card in play, in drawing order.</summary>
        public static IReadOnlyList<Card> TableCards(TableSnapshot table) =>
            table.UnplayedPairs.SelectMany(pair => new[] { pair.FirstHalf, pair.SecondHalf })
                .Concat(table.Plays.SelectMany(play => play.Cards).Select(played => played.Card))
                .ToArray();

        /// <summary>Origins of all cards in TableCards(now).</summary>
        /// <param name="before">The earlier table, or null at the start of a game.</param>
        public static IReadOnlyList<CardOrigin> OfTableCards(TableSnapshot before, TableSnapshot now)
        {
            return TableCards(now)
                .Select(card => before == null ? Deck : FromAnywhere(before, card)).ToArray();
        }

        /// <summary>Origin of a card now in this player's hand.</summary>
        public static CardOrigin OfHandCard(TableSnapshot before, PlayerId player, Card card)
        {
            if (before == null)
                return Deck;
            return before.GetHand(player).Contains(card)
                ? Hand(player)
                : FromAnywhere(before, card);
        }

        /// <summary>
        /// Origins for a face-down hand. New cards always come last, because their
        /// real place in the sorted hand would hint at their rank.
        /// </summary>
        public static IReadOnlyList<CardOrigin> OfHiddenHand(
            TableSnapshot before, TableSnapshot now, PlayerId player) =>
            now.GetHand(player)
                .Select(card => OfHandCard(before, player, card))
                .OrderBy(origin => origin.IsHandOf(player) ? 0 : 1)
                .ThenBy(origin => origin.Place)
                .ThenBy(origin => origin.TableIndex)
                .ToArray();

        /// <summary>The cards discarded since the earlier table, with their origins.</summary>
        public static IReadOnlyList<(Card Card, CardOrigin Origin)> OfDiscards(
            TableSnapshot before, TableSnapshot now) =>
            before == null
                ? new (Card, CardOrigin)[0]
                : now.DiscardPile.Except(before.DiscardPile)
                    .Select(card => (card, FromAnywhere(before, card))).ToArray();

        public bool IsHandOf(PlayerId player) => Place == CardPlace.Hand && Player == player;

        private static CardOrigin FromAnywhere(TableSnapshot before, Card card)
        {
            int index = TableCards(before).ToList().IndexOf(card);
            return index >= 0 ? Table(index) : FromHandOrDeck(before, card);
        }

        private static CardOrigin FromHandOrDeck(TableSnapshot before, Card card)
        {
            if (before.GetHand(PlayerId.Player1).Contains(card))
                return Hand(PlayerId.Player1);
            return before.GetHand(PlayerId.Player2).Contains(card) ? Hand(PlayerId.Player2) : Deck;
        }
    }
}
