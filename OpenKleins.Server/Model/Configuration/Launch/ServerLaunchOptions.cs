using System.Globalization;

namespace OpenKleins.Server.Model.Configuration.Launch
{
    public sealed class ServerLaunchOptions
    {

        public bool ShowHelp { get; init; }
        public int Port { get; init; }
        public string DataDirectory { get; init; } = string.Empty;
        public string Channel { get; init; } = string.Empty;
        public bool ForceConfig { get; init; }

        public static string Usage =>
                    """
            Startup parameters:
              --port <port>         Listening port (default 10302).
              --data-dir <path>     Data directory (default data).
              --channel             Client channel (default steam).
              --force-config        Ignore stored snapshot and ask client to export again.
              --help                Show this help.
            """;

        /// <summary>
        /// 解析启动参数
        /// </summary>
        public static ServerLaunchOptions Parse(string[] args)
        {
            bool showHelp = false;
            bool forceConfig = false;
            int port = 10302;

            string dataDirectory = Path.Combine(AppContext.BaseDirectory, "data");
            string channel = "steam";

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--help":
                    case "-h":
                        showHelp = true;
                        break;
                    case "--port":
                        port = ParseInt(TakeValue(args, ref i, arg));
                        break;
                    case "--data-dir":
                        dataDirectory = TakeValue(args, ref i, arg);
                        break;
                    case "--channel":
                        channel = TakeValue(args, ref i, arg);
                        break;
                    case "--force-config":
                        forceConfig = true;
                        break;
                    default:
                        throw new ArgumentException($"Unknown startup parameter: {arg}.");
                }
            }

            if (!IsSafeChannel(channel))
            {
                throw new ArgumentException("Channel contains invalid characters.");
            }

            return new ServerLaunchOptions
            {
                ShowHelp = showHelp,
                Port = port,
                DataDirectory = dataDirectory,
                Channel = channel,
                ForceConfig = forceConfig
            };
        }

        private static bool IsSafeChannel(string value) => value == "steam" || value == "bingkolo";

        private static string TakeValue(string[] args, ref int index, string name)
        {
            if (index + 1 >= args.Length)
                throw new ArgumentException($"Parameter {name} is missing a value.");
            return args[++index];
        }

        private static int ParseInt(string value)
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
                throw new ArgumentException($"Parameter value is not a valid integer: {value}.");
            return result;
        }
    }
}
