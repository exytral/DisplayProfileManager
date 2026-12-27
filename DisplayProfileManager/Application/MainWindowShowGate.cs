using System;

namespace DisplayProfileManager.Application
{
    internal sealed class MainWindowShowGate
    {
        private bool _ready;
        private bool _pending;

        internal bool IsReady => _ready;

        internal void RequestShow(Action show)
        {
            if (show == null) throw new ArgumentNullException(nameof(show));

            if (_ready)
                show();
            else
                _pending = true;
        }

        internal bool MarkReady(bool showOnStartup)
        {
            _ready = true;
            bool show = showOnStartup || _pending;
            _pending = false;
            return show;
        }
    }
}
