using System;
using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.GameFlow
{
    /// <summary>Everything visible on the table at one moment. It never changes.</summary>
    public sealed class TableSnapshot
    {
        private readonly IReadOnlyList<Card> _player1Hand;
        private readonly IReadOnlyList<Card> _player2Hand;

        public PlayerId Attacker { get; }
        public PlayerId Defender { get; }
        public int DrawPileCount { get; }
        public IReadOnlyList<Card> DiscardPile { get; }

        /// <summary>See GameSession.Plays.</summary>
        public IReadOnlyList<AttackPlay> Plays { get; }

        /// <summary>Linked pairs that are not part of the attack.</summary>
        public IReadOnlyList<DeucedPair> UnplayedPairs { get; }

        internal TableSnapshot(GameSession session)
        {
            Attacker = session.Attacker;
            Defender = session.Defender;
            DrawPileCount = session.DrawPileCount;
            DiscardPile = session.DiscardPile.ToArray();
            Plays = session.Plays;
            UnplayedPairs = session.UnplayedTablePairs.Concat(session.HandPairs).ToArray();
            _player1Hand = session.GetHand(PlayerId.Player1).ToArray();
            _player2Hand = session.GetHand(PlayerId.Player2).ToArray();
        }

        private TableSnapshot(
            TableSnapshot table,
            IReadOnlyList<AttackPlay> plays,
            IReadOnlyList<Card> discardPile,
            IReadOnlyList<Card> takenCards)
        {
            Attacker = table.Attacker;
            Defender = table.Defender;
            DrawPileCount = table.DrawPileCount;
            UnplayedPairs = table.UnplayedPairs;
            _player1Hand = table._player1Hand;
            _player2Hand = table._player2Hand;
            if (Defender == PlayerId.Player1)
                _player1Hand = _player1Hand.Concat(takenCards).ToArray();
            else
                _player2Hand = _player2Hand.Concat(takenCards).ToArray();
            Plays = plays;
            DiscardPile = discardPile;
        }

        /// <summary>
        /// The same table after a finished attack was cleared, before anyone draws.
        /// After a successful attack the defender has taken all of it.
        /// </summary>
        /// <param name="discardPile">The discard pile after the attack.</param>
        public TableSnapshot WithAttackCleared(
            AttackOutcome outcome, IReadOnlyList<Card> discardPile)
        {
            Card[] taken = outcome == AttackOutcome.Successful
                ? Plays.SelectMany(play => play.Cards).Select(card => card.Card).ToArray()
                : Array.Empty<Card>();
            return new TableSnapshot(
                this, Array.Empty<AttackPlay>(), discardPile.ToArray(), taken);
        }

        public IReadOnlyList<Card> GetHand(PlayerId player) =>
            player == PlayerId.Player1 ? _player1Hand : _player2Hand;
    }
}
