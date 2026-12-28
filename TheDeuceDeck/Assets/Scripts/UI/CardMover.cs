using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheDeucesDeck.UI
{
    /// <summary>
    /// Slides cards to where the layout has put them. Cards are in their final
    /// place from the start and only drawn elsewhere, so they stay clickable.
    /// </summary>
    internal sealed class CardMover
    {
        private const float DealInterval = 0.06f;
        private const float LongestStep = 0.05f;

        private sealed class Flight
        {
            public VisualElement Card;
            public Func<Rect> From;
            public float Delay;
            public bool IsHiddenUntilStart;
            public bool IsDone;
        }

        private readonly List<Flight> _flights = new();
        private readonly List<VisualElement> _temporary = new();
        private readonly IVisualElementScheduledItem _ticker;
        private float _elapsed;
        private int _dealt;

        /// <summary>How long one card takes. Zero turns movement off.</summary>
        public float MoveSeconds { get; set; }

        /// <summary>How long the cards that change place will take altogether.</summary>
        public float TotalSeconds { get; private set; }

        public CardMover(VisualElement root)
        {
            _ticker = root.schedule.Execute(Tick).Every(0);
            _ticker.Pause();
        }

        /// <summary>Forgets all movement. Call it when the cards are about to be redrawn.</summary>
        public void Clear()
        {
            _ticker.Pause();
            Finish();
            _flights.Clear();
            _elapsed = 0;
            _dealt = 0;
            TotalSeconds = 0;
        }

        /// <summary>Slides a card that keeps its place but may have shifted.</summary>
        public void Shift(VisualElement card, Rect from) => Add(card, () => from, 0, false);

        /// <summary>Slides a card from another place.</summary>
        public void Move(VisualElement card, Func<Rect> from)
        {
            Add(card, from, 0, false);
            TotalSeconds = Mathf.Max(TotalSeconds, MoveSeconds);
        }

        /// <summary>Slides a card from the deck, one after another.</summary>
        public void Deal(VisualElement card, Func<Rect> deck)
        {
            float delay = _dealt++ * DealInterval;
            Add(card, deck, delay, true);
            TotalSeconds = Mathf.Max(TotalSeconds, delay + MoveSeconds);
        }

        /// <summary>Removes an element when all cards have arrived.</summary>
        public void RemoveAfterwards(VisualElement element) => _temporary.Add(element);

        /// <summary>Where a card is drawn now, or null before its first layout.</summary>
        public Rect? CurrentRect(VisualElement card)
        {
            Rect rect = _flights.Exists(flight => flight.Card == card && !flight.IsDone)
                ? card.worldBound
                : card.parent.LocalToWorld(card.layout); // Ignores the hover effect.
            return float.IsNaN(rect.width) || rect.width <= 0 ? null : rect;
        }

        private void Add(VisualElement card, Func<Rect> from, float delay, bool isHiddenUntilStart)
        {
            _flights.Add(new Flight
            {
                Card = card, From = from, Delay = delay, IsHiddenUntilStart = isHiddenUntilStart
            });
            // Runs during layout, so a card is never drawn at its destination first.
            // The parent is included because a DEUCED pair moves as a whole.
            card.RegisterCallback<GeometryChangedEvent>(_ => Place());
            card.parent.RegisterCallback<GeometryChangedEvent>(_ => Place());
            _ticker.Resume();
        }

        private void Tick(TimerState time)
        {
            // A slow frame must not make cards skip their movement.
            _elapsed += Mathf.Min(time.deltaTime / 1000f, LongestStep);
            Place();
            if (_flights.TrueForAll(flight => flight.IsDone))
            {
                _ticker.Pause();
                Finish();
            }
        }

        private void Place()
        {
            foreach (Flight flight in _flights)
            {
                if (flight.IsDone)
                    continue;

                VisualElement card = flight.Card;
                float progress = Mathf.Clamp01((_elapsed - flight.Delay) / MoveSeconds);
                if (progress >= 1 || card.panel == null)
                {
                    flight.IsDone = true;
                    Reset(card);
                    continue;
                }

                Rect from = flight.From();
                if (float.IsNaN(card.layout.width) || card.layout.width <= 0 || float.IsNaN(from.width))
                    continue;

                Vector2 offset = card.parent.WorldToLocal(from.center) - card.layout.center;
                float scale = from.width / card.layout.width;
                if (offset.sqrMagnitude < 1 && Mathf.Abs(scale - 1) < 0.01f)
                {
                    Reset(card);
                    continue;
                }

                float remaining = Mathf.Pow(1 - progress, 3); // Fast at first, then settling.
                offset *= remaining;
                scale = Mathf.Lerp(1, scale, remaining);
                card.style.translate = new Translate(offset.x, offset.y);
                card.style.scale = new Scale(new Vector2(scale, scale));
                card.style.visibility = flight.IsHiddenUntilStart && _elapsed < flight.Delay
                    ? Visibility.Hidden
                    : StyleKeyword.Null;
            }
        }

        private static void Reset(VisualElement card)
        {
            card.style.translate = StyleKeyword.Null;
            card.style.scale = StyleKeyword.Null;
            card.style.visibility = StyleKeyword.Null;
        }

        private void Finish()
        {
            foreach (VisualElement element in _temporary)
                element.RemoveFromHierarchy();
            _temporary.Clear();
        }
    }
}
