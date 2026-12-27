namespace DisplayProfileManager.UI.Windows
{
    internal sealed class DeferredCloseGate
    {
        private bool _isSaving;
        private bool _closeRequested;

        public bool TryBegin()
        {
            if (_isSaving)
            {
                return false;
            }

            _isSaving = true;
            return true;
        }

        public bool TryDeferClose()
        {
            if (!_isSaving)
            {
                return false;
            }

            _closeRequested = true;
            return true;
        }

        public bool FinishAndTakeClose()
        {
            bool close = _closeRequested;
            _isSaving = false;
            _closeRequested = false;
            return close;
        }
    }
}
