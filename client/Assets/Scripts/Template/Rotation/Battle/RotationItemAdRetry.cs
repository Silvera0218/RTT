using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Rotation.Battle
{
    // Session-local entitlements. A completed ad may be retried for the same tool until it is committed.
    internal sealed class RotationItemAdRetry
    {
        private readonly HashSet<string> earned = new HashSet<string>(StringComparer.Ordinal);
        public bool Pending { get; private set; }
        public bool HasCredit(string id) => id != null && earned.Contains(id);
        public void Clear() => earned.Clear();

        public async Task RunAsync(string id, Func<CancellationToken, Task<bool>> watch,
            Func<CancellationToken, Task> waitForForeground, Func<bool> canApply,
            Func<bool> saveEffect, Action presentEffect, Func<CancellationToken, Task<bool>> chooseRetry,
            CancellationToken token)
        {
            if (Pending) return;
            Pending = true;
            try
            {
                token.ThrowIfCancellationRequested();
                if (!HasCredit(id))
                {
                    if (!await watch(token)) return;
                    token.ThrowIfCancellationRequested();
                    earned.Add(id);
                }
                while (HasCredit(id))
                {
                    await waitForForeground(token);
                    token.ThrowIfCancellationRequested();
                    if (!canApply()) return;
                    if (saveEffect())
                    {
                        // Consume before presentation: a visual/audio error must not grant the tool twice.
                        earned.Remove(id);
                        presentEffect();
                        return;
                    }
                    if (!await chooseRetry(token)) return;
                }
            }
            finally { Pending = false; }
        }
    }
}
