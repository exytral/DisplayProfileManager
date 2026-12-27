using System;

namespace DisplayProfileManager.UI.Windows
{
    internal sealed class QuickSwitchReveal
    {
        private bool _started;
        private bool _activationPending;

        public bool Parked { get; set; }
        public bool ShowReturned { get; set; }
        public bool Failed { get; private set; }
        public bool Released { get; private set; }
        public QuickSwitchWindowBounds? Expected { get; private set; }
        public bool Placed { get; private set; }
        public bool ReadBack { get; private set; }
        public bool Exact { get; private set; }

        public bool TryStart()
        {
            if (_started)
            {
                return false;
            }

            _started = true;
            return true;
        }

        public bool NeedsCatchUp(bool isLoaded) => isLoaded && !Released && !Failed;

        public string Complete(QuickSwitchWindowBounds? target, Func<QuickSwitchWindowBounds, bool> place, Func<QuickSwitchWindowBounds?> read)
        {
            if (Failed || !Parked || !target.HasValue)
            {
                return "final-placement-prerequisite";
            }

            Expected = target;
            Placed = place(target.Value);
            if (!Placed)
            {
                return "final-placement";
            }

            var actual = read();
            ReadBack = actual.HasValue;
            if (!ReadBack)
            {
                return "final-rect-read";
            }

            Exact = actual == target;
            if (!Exact)
            {
                return "final-rect-mismatch";
            }

            Released = true;
            return null;
        }

        public bool TryFail()
        {
            if (Failed)
            {
                return false;
            }

            Failed = true;
            Released = false;
            return true;
        }

        public void RequestActivation() => _activationPending = true;

        public bool TryTakeActivation(bool isDismissed)
        {
            if (isDismissed || !_activationPending || !ShowReturned || !Released || Failed)
            {
                return false;
            }

            _activationPending = false;
            return true;
        }
    }
}
