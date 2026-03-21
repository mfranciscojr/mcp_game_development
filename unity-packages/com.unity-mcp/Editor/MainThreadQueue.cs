// MainThreadQueue.cs
using System;
using System.Collections.Concurrent;
using System.Threading;
using UnityEditor;

namespace UnityMCP
{
    [InitializeOnLoad]
    public static class MainThreadQueue
    {
        private static readonly ConcurrentQueue<Action> _queue = new ConcurrentQueue<Action>();

        static MainThreadQueue()
        {
            EditorApplication.update += Drain;
            AssemblyReloadEvents.beforeAssemblyReload += () => EditorApplication.update -= Drain;
        }

        private static void Drain()
        {
            while (_queue.TryDequeue(out var action))
                action();
        }

        /// <summary>
        /// Runs <paramref name="work"/> on the Unity main thread.
        /// Blocks the calling thread for up to 5 seconds.
        /// Safe to call from any thread. Must NOT be called from the main thread.
        /// </summary>
        public static string Dispatch(Func<string> work)
        {
            string result = null;
            using var signal = new ManualResetEventSlim(false);

            _queue.Enqueue(() =>
            {
                try   { result = work(); }
                catch (Exception ex) { result = McpResponse.Error(ex.Message); }
                finally { signal.Set(); }
            });

            bool completed = signal.Wait(5000);
            return completed
                ? result
                : McpResponse.Error("Unity main thread did not respond within 5 seconds");
        }
    }
}
