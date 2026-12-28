using System;
using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;

namespace TheDeucesDeck.AI
{
    /// <summary>
    /// A simple opponent. It gets rid of low cards first and saves high ones
    /// until the deck is empty. It uses only what a player at the table can
    /// see: its own legal moves, the cards in play and the size of the deck.
    /// </summary>
    public static class ComputerPlayer
    {
        // While cards can still be drawn, an attack is not continued with
        // anything higher than this.
        private const CardRank HighestSpareRank = CardRank.Ten;
        private const int HighestRoll = 6;

        public static GameMove ChooseMove(GameSession session)
        {
            if (session == null)
                throw new ArgumentNullException(nameof(session));
            if (!session.ActivePlayer.HasValue)
                throw new InvalidOperationException("The game is over.");

            return session.ActivePlayer == session.Attacker
                ? ChooseAttack(session)
                : ChooseDefence(session);
        }

        private static GameMove ChooseAttack(GameSession session)
        {
            IReadOnlyList<GameMove> moves = session.LegalMoves;
            GameMove lowestCard = LowestCard(moves, GameMoveType.AttackWithCard);
            bool isSpare = lowestCard != null && (session.DrawPileCount == 0 ||
                lowestCard.Card.Value.Rank <= HighestSpareRank);
            if (isSpare)
                return LargestGroup(moves, lowestCard.Card.Value.Rank) ?? lowestCard;

            return First(moves, GameMoveType.StopAttack) ??
                // Opening an attack: something has to be played.
                lowestCard ?? First(moves, GameMoveType.AttackWithPair) ?? moves[0];
        }

        // Several cards at once are harder to beat than one after another.
        private static GameMove LargestGroup(IReadOnlyList<GameMove> moves, CardRank rank) =>
            moves.Where(move => move.Type == GameMoveType.AttackWithCards && move.Cards[0].Rank == rank)
                .OrderByDescending(move => move.Cards.Count)
                .FirstOrDefault();

        private static GameMove ChooseDefence(GameSession session)
        {
            IReadOnlyList<GameMove> moves = session.LegalMoves;
            return LowestCard(moves, GameMoveType.DefendWithCard) ??
                First(moves, GameMoveType.DefendWithPair) ??
                EasiestHex(session) ??
                First(moves, GameMoveType.TakeCards) ??
                moves[0];
        }

        // A failed HEX costs no more than taking the cards, so it is worth
        // trying whenever the die can reach the difficulty.
        private static GameMove EasiestHex(GameSession session)
        {
            return session.LegalMoves
                .Where(move => move.Type == GameMoveType.Hex && Difficulty(move) <= HighestRoll)
                .OrderBy(Difficulty)
                .ThenBy(move => move.Card.Value.Rank)
                .FirstOrDefault();

            int Difficulty(GameMove move) => AttackManager.CalculateHexDifficulty(
                session.AttackToBeat(move).Value, move.Card.Value);
        }

        private static GameMove LowestCard(IReadOnlyList<GameMove> moves, GameMoveType type) =>
            moves.Where(move => move.Type == type)
                .OrderBy(move => move.Card.Value.Rank)
                .FirstOrDefault();

        private static GameMove First(IReadOnlyList<GameMove> moves, GameMoveType type) =>
            moves.FirstOrDefault(move => move.Type == type);
    }
}
