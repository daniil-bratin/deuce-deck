using TheDeucesDeck.GameFlow;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheDeucesDeck.UI
{
    /// <summary>Connects the game to the table in the scene.</summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class GameTable : MonoBehaviour
    {
        [SerializeField, Min(0)]
        [Tooltip("Seconds before each computer move, after the cards have stopped.")]
        private float _computerMoveDelay = 1f;

        [SerializeField, Min(0)]
        [Tooltip("Seconds a card takes to slide to its place. Zero turns this off.")]
        private float _cardMoveSeconds = 0.35f;

        [SerializeField, Min(0)]
        [Tooltip("Seconds the dice roll for HEX, HAND OF GOD and at the start of a game. Zero shows the result at once.")]
        private float _dieRollSeconds = 1.5f;

        private GameTableView _view;
        private VisualElement _root;
        private IVisualElementScheduledItem _computerMove;

        public GameTableController Controller { get; private set; }

        private void OnEnable()
        {
            Controller ??= new GameTableController(
                rules => GameSession.CreateNew(rules: rules), rules: SavedRules.Load());

            // UIDocument rebuilds its elements whenever it is enabled.
            _root = GetComponent<UIDocument>().rootVisualElement;
            _view = new GameTableView(_root) 
            {
                CardMoveSeconds = _cardMoveSeconds,
                DieRollSeconds = _dieRollSeconds
            };
            _view.CardClicked += Controller.ClickCard;
            _view.PairClicked += Controller.ClickPair;
            _view.ActionClicked += Controller.Press;
            _view.HandsSwitchClicked += Controller.ToggleHands;
            _view.NewGameRequested += Controller.RequestNewGame;
            _view.HandSizeClicked += Controller.ChangeHandSize;
            _view.DeucedPairsClicked += Controller.ChangeDeucedPairs;
            if (Application.isMobilePlatform)
            {
                Application.targetFrameRate = 60; // Phones default to 30.
                _root.RegisterCallback<GeometryChangedEvent>(_ => FitPhone());
                FitPhone();
            }
            Controller.Changed += Render;
            Controller.RulesChanged += Save;
            Render();
        }

        private void OnDisable()
        {
            Controller.Changed -= Render;
            Controller.RulesChanged -= Save;
            _computerMove?.Pause();
        }

        private static void Save(GameRules rules) => SavedRules.Save(rules);

        private void FitPhone() =>
            PhoneLayout.Apply(_root, Screen.safeArea, new Vector2(Screen.width, Screen.height));

        private void Render()
        {
            _view.Render(Controller.Display);

            // Any change restarts the wait, so at most one move is ever pending.
            _computerMove?.Pause();
            _computerMove = null;
            if (Controller.Display.IsComputerTurn)
            {
                _computerMove = _root.schedule.Execute(Controller.PlayComputerMove)
                    .StartingIn((long)((_computerMoveDelay + _view.MovementSeconds) * 1000));
            }
        }
    }
}
