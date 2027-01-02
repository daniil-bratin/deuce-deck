using System.Collections.Generic;
using TheDeucesDeck.Core;

namespace TheDeucesDeck.GameFlow
{
    public enum GameEventType
    {
        /// <summary>A move was accepted. Uses Move and Player.</summary>
        MovePlayed,
        /// <summary>Uses Player (who rolled) and Value (1 to 6).</summary>
        DiceRolled,
        /// <summary>Uses Player, Value (the difficulty) and Succeeded (the attack was beaten).</summary>
        HexResolved,
        /// <summary>
        /// Automatic HAND OF GOD begins. Uses Duels and Table (as it was before
        /// them). Its rolls and card moves follow.
        /// </summary>
        AutoHandOfGodStarted,
        /// <summary>Uses Card, From and To.</summary>
        CardMoved,
        /// <summary>
        /// Uses Outcome and Table (as it was before cleanup). Cleanup and
        /// drawing follow as CardMoved events.
        /// </summary>
        AttackEnded,
        /// <summary>Uses Player (the attacker) and Value (the round number).</summary>
        RoundStarted,
        /// <summary>Uses Player (the winner).</summary>
        GameWon
    }

    public enum CardZone
    {
        DrawPile,
        DiscardPile,
        /// <summary>A normal card in the hand of the location's player.</summary>
        Hand,
        /// <summary>Half of a linked DEUCED pair held by both players.</summary>
        HandPair,
        /// <summary>A normal card on the table.</summary>
        Table,
        /// <summary>Half of a linked DEUCED pair on the table.</summary>
        TablePair
    }

    public readonly struct CardLocation
    {
        public CardZone Zone { get; }

        /// <summary>Set only for Hand.</summary>
        public PlayerId? Player { get; }

        public CardLocation(CardZone zone, PlayerId? player = null)
        {
            Zone = zone;
            Player = player;
        }

        public override string ToString() => Player.HasValue ? $"{Player} {Zone}" : Zone.ToString();
    }

    /// <summary>Something that happened in the game. See GameEventType for the values each one uses.</summary>
    public sealed class GameEvent
    {
        public GameEventType Type { get; }
        public PlayerId? Player { get; private set; }
        public GameMove Move { get; private set; }
        public int? Value { get; private set; }
        public bool? Succeeded { get; private set; }
        public Card? Card { get; private set; }
        public CardLocation? From { get; private set; }
        public CardLocation? To { get; private set; }
        public AttackOutcome? Outcome { get; private set; }
        public TableSnapshot Table { get; private set; }
        public IReadOnlyList<HandOfGodDuel> Duels { get; internal set; }

        private GameEvent(GameEventType type)
        {
            Type = type;
        }

        internal static GameEvent MovePlayed(GameMove move) =>
            new(GameEventType.MovePlayed) { Player = move.Player, Move = move };

        internal static GameEvent DiceRolled(PlayerId player, int value) =>
            new(GameEventType.DiceRolled) { Player = player, Value = value };

        internal static GameEvent HexResolved(PlayerId player, int difficulty, bool succeeded) =>
            new(GameEventType.HexResolved)
                { Player = player, Value = difficulty, Succeeded = succeeded };

        internal static GameEvent AutoHandOfGodStarted(TableSnapshot table) =>
            new(GameEventType.AutoHandOfGodStarted) { Table = table };

        internal static GameEvent CardMoved(Card card, CardLocation from, CardLocation to) =>
            new(GameEventType.CardMoved) { Card = card, From = from, To = to };

        internal static GameEvent AttackEnded(
            AttackOutcome outcome, TableSnapshot table) =>
            new(GameEventType.AttackEnded) { Outcome = outcome, Table = table };

        internal static GameEvent RoundStarted(PlayerId attacker, int round) =>
            new(GameEventType.RoundStarted) { Player = attacker, Value = round };

        internal static GameEvent GameWon(PlayerId winner) =>
            new(GameEventType.GameWon) { Player = winner };
    }
}
