using MelonLoader;
using MelonLoader.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenKleins.Server.Model.Configuration.Launch;
using OpenKleins.Server.Model.Logging;
using OpenKleins.Server.Service.Core;

namespace OpenKleins.Patcher
{
    /// <summary>
    /// OpenKleins 服务端启动器
    /// </summary>
    internal sealed class ServerLauncher
    {
        private IHost? host;
        private Task? monitor;

        public void Start(int port)
        {
            var dataDirectory = Path.Combine(MelonEnvironment.UserDataDirectory, "OpenKleins", "server");
            Directory.CreateDirectory(dataDirectory);

            var options = new ServerLaunchOptions
            {
                Port = port,
                DataDirectory = dataDirectory,
                Channel = "bingkolo"
            };

            var writer = new ServerLogWriter(
                localMode: true,
                logDirectory: Path.Combine(dataDirectory, "logs", "server.log"));

            host = ServerBootstrap.Build(options, includeConsoleInput: false, writer);

            host.StartAsync(CancellationToken.None).GetAwaiter().GetResult();

            var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
            monitor = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, lifetime.ApplicationStopping).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            });

            MelonLogger.Msg($"[Server] listening on 127.0.0.1:{port}, data={dataDirectory}");
        }

        public void Stop()
        {
            try
            {
                host?.StopAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[Server] stop failed: {ex.Message}");
            }
            finally
            {
                host?.Dispose();
                host = null;
                monitor = null;
            }
        }
    }
}
