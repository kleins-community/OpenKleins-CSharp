namespace OpenKleins.Patcher.Modules
{
    /// <summary>
    /// 日志接口
    /// </summary>
    internal interface IPatcherLog
    {
        void Debug(string message);

        void Info(string message);

        void Warn(string message);

        void Error(string message, Exception? exception = null);
    }

    internal static class LogFields
    {
        public static string Quote(string? value)
        {
            return "\"" + (value ?? "<null>") + "\"";
        }

        public static string Err(Exception exception)
        {
            return exception.Message;
        }
    }
}
