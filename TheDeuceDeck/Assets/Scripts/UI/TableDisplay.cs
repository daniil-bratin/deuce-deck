using System;
using System.Collections.Generic;
using TheDeucesDeck.Core;
using TheDeucesDeck.GameFlow;

namespace TheDeucesDeck.UI
{
    public enum TableAction
    {
        Beaten,
        TakeCards,
        Attack,
        RollHex,
        Cancel,
        Continue,
        Ready,
        NewGame,
        PlayComputer,
        TwoPlayers,
        Menu,
        Settings,
        DefaultSettings,
        Done
    }

    /// <summary>A message with buttons that covers the table.</summary>
    public enum TableScreen
    {
        None,
        Start,
        Settings,
        Roll,
        Pass,
        ConfirmNewGame,
        Hex,
        HandOfGod,
        Won
    }

    /// <summary>A HEX that has been rolled and whose result is being shown.</summary>
    public sealed class HexRoll
    {
        public PlayerId Player { get; internal set; }
        public Card AttackingCard { get; internal set; }
        public Card DefendingCard { get; internal set; }
        public int Needed { get; internal set; }
        public int Rolled { get; internal set; }
        public bool Succeeded { get; internal set; }
    }

    /// <summary>One throw of both dice for HAND OF GOD, whose result is being shown.</summary>
    public sealed class HandOfGodThrow
    {
        public HandOfGodDuel Duel { get; internal set; }
        public PlayerId Defender { get; internal set; }
        public PlayerId Attacker { get; internal set; }
        public int DefenderRoll { get; internal set; }
        public int AttackerRoll { get; internal set; }
        public bool IsTie => DefenderRoll == AttackerRoll;
    }

    /// <summary>What the table should show and allow right now. Built by GameTableController.</summary>
    public sealed class TableDisplay
    {
        public TableSnapshot Table { get; internal set; }

        /// <summary>Changes whenever a new game is dealt.</summary>
        public int GameNumber { get; internal set; }

        /// <summary>The player at the bottom of the screen.</summary>
        public PlayerId Viewer { get; internal set; }

        /// <summary>The setting that shows every card and skips the pass screen.</summary>
        public bool ShowBothHands { get; internal set; }

        /// <summary>The players whose cards are face up. Empty on the screens that hide the table.</summary>
        public IReadOnlyCollection<PlayerId> VisibleHands { get; internal set; }

        /// <summary>The screen over the table. Its title is Status and its buttons are Actions.</summary>
        public TableScreen Screen { get; internal set; }
        public IReadOnlyList<string> ScreenMessages { get; internal set; }

        /// <summary>
        /// Set only on the Hex screen. The table and log do not show the result
        /// until Continue.
        /// </summary>
        public HexRoll HexRoll { get; internal set; }

        /// <summary>
        /// Set only on the HandOfGod screen. The table and log do not show the
        /// result until the last Continue.
        /// </summary>
        public HandOfGodThrow HandOfGod { get; internal set; }

        /// <summary>A message that would give the roll away, so it waits for the dice. May be null.</summary>
        public string RollOutcome { get; internal set; }

        /// <summary>
        /// The rolls of Player 1 and Player 2, in that order, for the first
        /// attack. Set only on the Roll screen.
        /// </summary>
        public IReadOnlyList<int> StartRolls { get; internal set; }

        /// <summary>The rules of the current game, which the Settings screen changes.</summary>
        public GameRules Rules { get; internal set; }

        /// <summary>True while the other player is being given the device.</summary>
        public bool IsPassing => Screen == TableScreen.Pass;

        /// <summary>Null while nobody has to move.</summary>
        public PlayerId? ActivePlayer { get; internal set; }

        public PlayerNames Names { get; internal set; }

        /// <summary>True when the computer moves next, by GameTableController.PlayComputerMove.</summary>
        public bool IsComputerTurn { get; internal set; }

        public string Status { get; internal set; }
        public IReadOnlyList<string> Log { get; internal set; }

        /// <summary>
        /// Cards that can be clicked: in the hand, or attacking cards in the play
        /// area while the defender chooses which one to beat.
        /// </summary>
        public IReadOnlyCollection<Card> PlayableCards { get; internal set; }

        /// <summary>
        /// Cards in the hand that are about to be played: picked for an attack with
        /// several cards, or waiting for a target or a HEX roll.
        /// </summary>
        public IReadOnlyCollection<Card> SelectedCards { get; internal set; } = Array.Empty<Card>();
        public IReadOnlyCollection<int> PlayablePairs { get; internal set; }
        public IReadOnlyList<TableAction> Actions { get; internal set; }
    }
}
