namespace OpenKleins.Server
{
    internal static class Program
    {
        public static DateTime StartTime;

        private static Task Main(string[] args)
        {
            return Service.Core.ServerBootstrap.RunAsync(args);
        }
    }
}
