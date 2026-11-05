using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Debug = UnityEngine.Debug;

namespace MiniGameKit.Core
{
    /// <summary>Loading-only diagnostics and bounded waits, driven by Unity's synchronization context.</summary>
    public static class LoadingOperation
    {
        public const double ResourceTimeoutSeconds = 60;

        // No thread-pool timers or blocking waits: Task.Yield returns to Unity's player loop.
        // Only the owner of a native operation may abandon this wait; it must release late results.
        public static async Task WaitAsync(Task task, string stage, CancellationToken token,
            double timeoutSeconds = ResourceTimeoutSeconds)
        {
            var clock = Stopwatch.StartNew();
            double nextWarning = 5;
            try
            {
                while (!task.IsCompleted)
                {
                    token.ThrowIfCancellationRequested();
                    double elapsed = clock.Elapsed.TotalSeconds;
                    if (timeoutSeconds > 0 && elapsed >= timeoutSeconds)
                        throw new TimeoutException("加载超时：" + stage);
                    if (elapsed >= nextWarning)
                    {
                        Debug.LogWarning($"[Rotation.Startup] stage={stage} status=waiting elapsedMs={clock.ElapsedMilliseconds} taskStatus={task.Status}");
                        nextWarning = elapsed + 5;
                    }
                    await Task.Yield();
                }
                token.ThrowIfCancellationRequested();
                await task;
            }
            catch
            {
                // Observe a late failure even when the caller has already left this attempt.
                if (!task.IsCompleted) _ = ObserveAsync(task);
                else if (task.IsFaulted) _ = task.Exception;
                throw;
            }
        }

        public static async Task<T> RunAsync<T>(string stage, Func<Task<T>> action)
        {
            using (var measurement = Measure(stage))
            {
                try
                {
                    // Only native-operation waits need per-frame monitoring. Do not add another
                    // polling loop to every enclosing stage, or warn while waiting for player input.
                    T result = await action();
                    measurement.Complete();
                    return result;
                }
                catch (Exception error) { measurement.Fail(error); throw; }
            }
        }

        public static Task RunAsync(string stage, Func<Task> action)
            => RunAsync(stage, async () => { await action(); return true; });

        public static Measurement Measure(string stage) => new Measurement(stage);

        private static async Task ObserveAsync(Task task)
        {
            try { await task; }
            catch (Exception error) { Debug.LogWarning("[Rotation.Startup] status=late-result-discarded error=" + error.Message); }
        }

        public sealed class Measurement : IDisposable
        {
            private readonly string stage;
            private readonly Stopwatch clock = Stopwatch.StartNew();
            private string status = "failed";
            internal Measurement(string stage)
            { this.stage = stage; Debug.Log($"[Rotation.Startup] stage={stage} status=start"); }
            public void Complete() => status = "completed";
            public void Fail(Exception error)
            {
                status = error is OperationCanceledException ? "cancelled" : "failed";
                Debug.LogWarning($"[Rotation.Startup] stage={stage} error={error.Message}");
            }
            public void Dispose()
                => Debug.Log($"[Rotation.Startup] stage={stage} status={status} elapsedMs={clock.ElapsedMilliseconds}");
        }
    }
}
