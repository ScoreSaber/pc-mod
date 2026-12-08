using System;
using System.Threading;
using System.Threading.Tasks;

namespace ScoreSaber.Core {
    internal static class TaskExtensions {
        internal static async Task WaitUntil(Func<bool> condition, CancellationToken cancellationToken = default) {
            while (!condition()) {
                await Task.Delay(25, cancellationToken);
            }
        }

        internal static void RunTask(this Task discarded) {
            discarded.ContinueWith(t => { Plugin.Log.Error(t.Exception); }, TaskContinuationOptions.OnlyOnFaulted);
        }
    }
}
