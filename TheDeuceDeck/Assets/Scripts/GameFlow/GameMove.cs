using System;
using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.GameFlow
{
    public enum GameMoveType
    {
        AttackWithCard,
        /// <summary>Several normal cards of the same rank at once.</summary>
        AttackWithCards,
        AttackWithPair,
        StopAttack,
        DefendWithCard,
        DefendWithPair,
        Hex,
        TakeCards
    }

    /// <summary>One decision by one player. Moves compare by value.</summary>
    public sealed class GameMove : IEquatable<GameMove>
    {
        public GameMoveType Type { get; }
        public PlayerId Player { get; }

        /// <summary>Set for moves that use one normal card.</summary>
        public Card? Card { get; }

        /// <summary>Set for moves that use a DEUCED pair.</summary>
        public int? PairId { get; }

        /// <summary>The cards of AttackWithCards, ordered by suit. Otherwise empty.</summary>
        public IReadOnlyList<Card> Cards { get; }

        /// <summary>
        /// The attacking card a defence or HEX is played against. Set only when
        /// more than one has to be beaten.
        /// </summary>
        public Card? Target { get; }

        private GameMove(
            GameMoveType type, PlayerId player, Card? card, int? pairId,
            Card? target = null, IReadOnlyList<Card> cards = null)
        {
            Target = target;
            Cards = cards ?? Array.Empty<Card>();
            Type = type;
            Player = player;
            Card = card;
            PairId = pairId;
        }

        public static GameMove AttackWithCard(PlayerId player, Card card) =>
            new(GameMoveType.AttackWithCard, player, card, null);

        public static GameMove AttackWithCards(PlayerId player, IEnumerable<Card> cards) =>
            new(GameMoveType.AttackWithCards, player, null, null,
                cards: cards.OrderBy(card => card.Suit).ToArray());

        public static GameMove AttackWithPair(PlayerId player, int pairId) =>
            new(GameMoveType.AttackWithPair, player, null, pairId);

        public static GameMove StopAttack(PlayerId player) =>
            new(GameMoveType.StopAttack, player, null, null);

        public static GameMove DefendWithCard(PlayerId player, Card card, Card? target = null) =>
            new(GameMoveType.DefendWithCard, player, card, null, target);

        public static GameMove DefendWithPair(PlayerId player, int pairId, Card? target = null) =>
            new(GameMoveType.DefendWithPair, player, null, pairId, target);

        public static GameMove Hex(PlayerId player, Card card, Card? target = null) =>
            new(GameMoveType.Hex, player, card, null, target);

        public static GameMove TakeCards(PlayerId player) =>
            new(GameMoveType.TakeCards, player, null, null);

        public bool Equals(GameMove other) =>
            other != null && Type == other.Type && Player == other.Player &&
            Nullable.Equals(Card, other.Card) && PairId == other.PairId &&
            Nullable.Equals(Target, other.Target) && Cards.SequenceEqual(other.Cards);

        public override bool Equals(object obj) => Equals(obj as GameMove);

        public override int GetHashCode() => HashCode.Combine(
            Type, Player, Card, PairId, Target, Cards.Count);

        public override string ToString()
        {
            string used = Card.HasValue ? $" {Card.Value}"
                : PairId.HasValue ? $" pair {PairId}"
                : Cards.Count > 0 ? $" {string.Join(", ", Cards)}" : "";
            return $"{Player} {Type}{used}{(Target.HasValue ? $" against {Target.Value}" : "")}";
        }
    }
}
