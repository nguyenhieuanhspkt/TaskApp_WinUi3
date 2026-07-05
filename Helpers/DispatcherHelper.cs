using Microsoft.UI.Dispatching;
using System;

namespace TaskApp_WinUI3.Helpers
{
    public static class DispatcherHelper
    {
        private static DispatcherQueue? _dispatcherQueue;

        public static void Initialize(DispatcherQueue dispatcherQueue)
        {
            _dispatcherQueue = dispatcherQueue;
        }

        public static void RunOnUIThread(Action action)
        {
            if (_dispatcherQueue == null)
            {
                action();
                return;
            }

            if (_dispatcherQueue.HasThreadAccess)
            {
                action();
            }
            else
            {
                _dispatcherQueue.TryEnqueue(() => action());
            }
        }
    }
}
