using System;
using System.Collections.Generic;
using System.Linq;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;

namespace TheDeucesDeck.UI
{
    /// <summary>All wording that depends on the state of the game.</summary>
    public static class GameText
    {
        public const string Title = "The Deuce's Deck";
        public const string Introduction = "A card game for two players";
        public const string ConfirmNewGame = "Start a new game?";
        public const string ConfirmNewGameWarning = "The current game will be lost.";

        public static string Rank(CardRank rank) => rank switch
        {
            CardRank.Jack => "J",
            CardRank.Queen => "Q",
            CardRank.King => "K",
            CardRank.Ace => "A",
            _ => ((int)rank).ToString()
        };

        public static string CardName(Card card) =>
            $"{Rank(card.Rank)} of {card.Suit.ToString().ToLowerInvariant()}";

        /// <param name="cardsToBeat">How many attacking cards the defender still has to beat.</param>
        public static string Turn(
            PlayerId player, bool isAttacking, PlayerNames names = default, int cardsToBeat = 1) =>
            $"{names[player]}'s turn: {(isAttacking ? "attack" : "defend")}" +
            (cardsToBeat > 1 ? $", {cardsToBeat} cards to beat" : "");

        public static string SelectAttack(CardRank rank, int count) =>
            $"Attack with {count} {(count == 1 ? "card" : "cards")} of rank {Rank(rank)}";

        public const string ChooseTarget = "Choose the card to beat";

        public static string PassTo(PlayerId player, PlayerNames names = default) => $"Pass to {names[player]}";

        public static IReadOnlyList<string> GameSummary(
            int rounds, PlayerId loser, int cardsLeft, PlayerNames names = default) => new[]
        {
            cardsLeft == 0
                ? "Both players ran out of cards, so the attacker wins"
                : $"{names[loser]} had {(cardsLeft == 1 ? "1 card" : $"{cardsLeft} cards")} left",
            $"Rounds played: {rounds}"
        };

        public static string HandsSwitch(bool showBothHands) =>
            showBothHands ? "Hide opponent's hand" : "Show both hands";

        public static string HexPrompt(Card card, int difficulty) => difficulty <= 6
            ? $"HEX with {CardName(card)}: roll {difficulty} or more"
            : $"HEX with {CardName(card)} needs {difficulty}: a die cannot reach it";

        public const string StartRolling = "Rolling for the first attack";
        public const string StartRollRule =
            "The higher roll attacks first";

        public static string StartRollResult(IReadOnlyList<int> rolls) => rolls[0] > rolls[1]
            ? $"Player 1 wins {rolls[0]} to {rolls[1]}"
            : $"Player 2 wins {rolls[1]} to {rolls[0]}";

        public static string HexRolling(PlayerId player, PlayerNames names = default) =>
            $"{names[player]} rolls for HEX";

        public static string HexResult(HexRoll hex) =>
            $"Rolled {hex.Rolled}: HEX {(hex.Succeeded ? "succeeded" : "failed")}";

        public static IReadOnlyList<string> HexDetails(HexRoll hex) => new[]
        {
            $"{CardName(hex.DefendingCard)} against {CardName(hex.AttackingCard)}",
            hex.Needed <= 6
                ? $"Needs {hex.Needed} or more"
                : $"Needs {hex.Needed}: a die cannot reach it"
        };

        public static string Button(TableAction action) => action switch
        {
            TableAction.Beaten => "Beaten",
            TableAction.TakeCards => "Take cards",
            TableAction.Attack => "Attack",
            TableAction.RollHex => "Roll for HEX",
            TableAction.Cancel => "Cancel",
            TableAction.Continue => "Continue",
            TableAction.Ready => "Ready",
            TableAction.NewGame => "New game",
            TableAction.PlayComputer => "Play the computer",
            TableAction.TwoPlayers => "Two players",
            TableAction.Menu => "Menu",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };

        /// <summary>Describes one event, or returns null if it needs no message.</summary>
        /// <param name="before">The table before the move, used to name pairs.</param>
        public static string Describe(
            GameEvent e, TableSnapshot before, PlayerNames names = default)
        {
            switch (e.Type)
            {
                case GameEventType.MovePlayed:
                    return DescribeMove(e.Move, before, names);
                case GameEventType.DiceRolled:
                    return $"{names[e.Player.Value]} rolled {e.Value}";
                case GameEventType.HexResolved:
                    return $"HEX needed {e.Value}: {(e.Succeeded.Value ? "attack beaten" : "failed")}";
                case GameEventType.AutoHandOfGodStarted:
                    return "HAND OF GOD settles the DEUCED fights";
                case GameEventType.AttackEnded:
                    return AttackResult(e, names);
                case GameEventType.RoundStarted:
                    return $"Round {e.Value}: {names[e.Player.Value]} attacks";
                case GameEventType.GameWon:
                    return $"{names[e.Player.Value]} wins the game";
                default:
                    return null;
            }
        }

        /// <summary>Describes a card that a comparison or HAND OF GOD sent back to a hand.</summary>
        public static string DescribeReturn(GameEvent e, PlayerNames names = default) =>
            e.Type == GameEventType.CardMoved && e.To.Value.Zone == CardZone.Hand &&
            e.From.Value.Zone is CardZone.Table or CardZone.TablePair or CardZone.HandPair
                ? $"{CardName(e.Card.Value)} returns to {names[e.To.Value.Player.Value]}"
                : null;

        /// <summary>Names the DEUCED cards created from the deck, or returns null.</summary>
        public static string DescribeNewPairs(IEnumerable<GameEvent> events)
        {
            // The two halves are always dealt one after the other.
            string[] ranks = events
                .Where(e => e.Type == GameEventType.CardMoved &&
                    e.From.Value.Zone == CardZone.DrawPile && e.To.Value.Zone == CardZone.TablePair)
                .Select(e => Rank(e.Card.Value.Rank)).ToArray();
            return ranks.Length == 0
                ? null
                : "New DEUCED: " + string.Join(", ", Enumerable.Range(0, ranks.Length / 2)
                    .Select(i => $"{ranks[2 * i]}/{ranks[2 * i + 1]}"));
        }

        public static string AttackResult(GameEvent attackEnded, PlayerNames names = default) =>
            attackEnded.Outcome == AttackOutcome.Successful
                ? $"Attack succeeded: {names[attackEnded.Table.Defender]} takes the cards"
                : $"Attack beaten by {names[attackEnded.Table.Defender]}";

        private static string DescribeMove(
            GameMove move, TableSnapshot before, PlayerNames names)
        {
            string player = names[move.Player];
            string target = move.Card.HasValue
                ? CardName(move.Card.Value)
                : move.PairId.HasValue ? PairName(move.PairId.Value, before)
                : string.Join(", ", move.Cards.Select(CardName));
            string against = move.Target.HasValue ? $" against {CardName(move.Target.Value)}" : "";
            return move.Type switch
            {
                GameMoveType.AttackWithCard or GameMoveType.AttackWithCards or GameMoveType.AttackWithPair =>
                    $"{player} attacks with {target}",
                GameMoveType.DefendWithCard or GameMoveType.DefendWithPair =>
                    $"{player} defends with {target}{against}",
                GameMoveType.StopAttack => $"{player} says: beaten",
                GameMoveType.TakeCards => $"{player} cannot beat the attack",
                GameMoveType.Hex => $"{player} tries HEX with {target}{against}",
                _ => throw new ArgumentOutOfRangeException(nameof(move))
            };
        }

        private static string PairName(int pairId, TableSnapshot table)
        {
            DeucedPair pair = table.UnplayedPairs.FirstOrDefault(p => p.Id == pairId);
            IEnumerable<Card> halves = pair != null
                ? new[] { pair.FirstHalf, pair.SecondHalf }
                : table.Plays.First(play => play.PairId == pairId).Cards.Select(played => played.Card);
            return $"the {string.Join("/", halves.Select(card => Rank(card.Rank)))} pair";
        }
    }
}
