using MelonLoader;

namespace OpenKleins.Patcher.Modules
{
    internal sealed class MelonLog : IPatcherLog
    {
        public void Debug(string message)
        {
            MelonLogger.Msg(message);
        }

        public void Info(string message)
        {
            MelonLogger.Msg(message);
        }

        public void Warn(string message)
        {
            MelonLogger.Warning(message);
        }

        public void Error(string message, Exception? exception = null)
        {
            MelonLogger.Error(exception == null ? message : message + Environment.NewLine + exception);
        }
    }
}
