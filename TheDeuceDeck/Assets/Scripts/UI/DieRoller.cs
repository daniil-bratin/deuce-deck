using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheDeucesDeck.UI
{
    /// <summary>Tumbles a die that comes to rest on a roll the rules have already made.</summary>
    internal sealed class DieRoller
    {
        private const int FaceChanges = 14;
        private const float Turns = 720;
        private const float BounceHeight = 70;
        private const float LongestStep = 0.05f;

        private readonly DieView _die;
        private readonly IVisualElementScheduledItem _ticker;
        private int _result;
        private int _faceNumber;
        private float _elapsed;
        private Action _onStopped;

        /// <summary>How long a roll takes. Zero shows the result at once.</summary>
        public float RollSeconds { get; set; }

        public bool IsRolling { get; private set; }

        public DieRoller(DieView die)
        {
            _die = die;
            _ticker = die.schedule.Execute(Tick).Every(0);
            _ticker.Pause();
        }

        public void Roll(int result, Action onStopped)
        {
            _result = result;
            _onStopped = onStopped;
            _elapsed = 0;
            _faceNumber = 0;
            if (RollSeconds <= 0 || _die.panel == null)
            {
                Stop();
                return;
            }

            IsRolling = true;
            _die.Value = OtherFace(result);
            _ticker.Resume();
        }

        /// <summary>Ends a roll that is no longer shown.</summary>
        public void Cancel()
        {
            _onStopped = null;
            Stop();
        }

        private void Tick(TimerState time)
        {
            // A slow frame must not make the die skip its roll.
            _elapsed += Mathf.Min(time.deltaTime / 1000f, LongestStep);
            float progress = _elapsed / RollSeconds;
            if (progress >= 1)
            {
                Stop();
                return;
            }

            float remaining = Mathf.Pow(1 - progress, 3); // Fast at first, then settling.
            int faceNumber = Mathf.FloorToInt((1 - remaining) * FaceChanges);
            if (faceNumber != _faceNumber)
            {
                _faceNumber = faceNumber;
                _die.Value = faceNumber == FaceChanges - 1 ? _result : OtherFace(_die.Value);
            }
            _die.style.rotate = new Rotate(-Turns * remaining);
            float height = Mathf.Abs(Mathf.Sin(progress * Mathf.PI * 3)) * (1 - progress) * BounceHeight;
            _die.style.translate = new Translate(0, -height);
        }

        private void Stop()
        {
            _ticker.Pause();
            IsRolling = false;
            _die.style.rotate = StyleKeyword.Null;
            _die.style.translate = StyleKeyword.Null;
            if (_result > 0)
                _die.Value = _result;
            Action onStopped = _onStopped;
            _onStopped = null;
            onStopped?.Invoke();
        }

        private static int OtherFace(int face) =>
            (face - 1 + UnityEngine.Random.Range(1, 6)) % 6 + 1;
    }
}
