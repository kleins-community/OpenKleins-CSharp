using MelonLoader;
using System.Collections.Concurrent;

namespace OpenKleins.Patcher.Modules
{
    /// <summary>
    /// MelonLoader 版本的主线程调度器
    /// </summary>
    internal static class MainThreadDispatcher
    {
        private static readonly ConcurrentQueue<Action> Queue = new ConcurrentQueue<Action>();
        private static IPatcherLog? log;
        private static volatile bool running;

        public static bool IsRunning
        {
            get { return running; }
        }

        public static bool Start(IPatcherLog logger)
        {
            log = logger;
            if (running)
            {
                return true;
            }

            running = true;
            MelonEvents.OnUpdate.Subscribe(Pump);
            return true;
        }

        public static void Stop()
        {
            var wasRunning = running;
            running = false;
            if (wasRunning)
            {
                MelonEvents.OnUpdate.Unsubscribe(Pump);
            }

            while (Queue.TryDequeue(out _)) ;
        }

        public static bool Post(Action action)
        {
            if (!running || action == null)
            {
                return false;
            }

            Queue.Enqueue(action);
            return true;
        }

        private static void Pump()
        {
            while (Queue.TryDequeue(out var action))
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    log?.Error($"[MainThread] action failed: {LogFields.Err(ex)}", ex);
                }
            }
        }
    }
}
