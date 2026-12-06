using BepInEx.Logging;

namespace OpenKleins.Patcher.Modules
{
    internal sealed class PluginLog : IPatcherLog
    {
        private readonly ManualLogSource source;

        public PluginLog(ManualLogSource source)
        {
            this.source = source;
        }

        public void Debug(string message)
        {
            source.LogDebug(message);
        }

        public void Info(string message)
        {
            source.LogInfo(message);
        }

        public void Warn(string message)
        {
            source.LogWarning(message);
        }

        public void Error(string message, Exception? exception = null)
        {
            source.LogError(exception == null ? message : message + Environment.NewLine + exception);
        }
    }
}
