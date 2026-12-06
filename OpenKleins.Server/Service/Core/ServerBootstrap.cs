using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenKleins.Server.Model.Configuration.Launch;
using OpenKleins.Server.Model.Logging;

namespace OpenKleins.Server.Service.Core
{
    /// <summary>
    /// 与宿主无关的服务端启动入口
    /// </summary>
    public static class ServerBootstrap
    {
        public static IHost Build(
            ServerLaunchOptions options,
            bool includeConsoleInput = true,
            ServerLogWriter? writer = null)
        {
            Program.StartTime = DateTime.UtcNow;
            Log.Writer = writer ?? new ServerLogWriter(localMode: !includeConsoleInput);

            var lifetime = new ServerApplicationLifetime();
            var services = new ServiceCollection();
            services.AddSingleton(options);
            services.AddSingleton<IHostApplicationLifetime>(lifetime);
            services.AddSingleton<StatusService>(_ => new());
            services.AddSingleton<ServerLoadingProgressService>(_ => new());
            services.AddSingleton<SaveService>(sp => new(
                sp.GetRequiredService<ServerLaunchOptions>()));
            services.AddSingleton<GameResourceLoaderService>(sp => new(
                sp.GetRequiredService<ServerLaunchOptions>()));
            services.AddSingleton<PacketRegistryService>(sp => new(
                sp.GetRequiredService<SaveService>(),
                sp.GetRequiredService<GameResourceLoaderService>(),
                sp.GetRequiredService<StatusService>(),
                () => sp.GetRequiredService<LiteNetLibServerService>()));
            services.AddSingleton<LiteNetLibServerService>(sp => new(
                sp.GetRequiredService<ServerLaunchOptions>(),
                sp.GetRequiredService<PacketRegistryService>(),
                sp.GetRequiredService<StatusService>()));
            services.AddSingleton<CommandService>(sp => new(
                sp.GetRequiredService<StatusService>(),
                sp.GetRequiredService<SaveService>(),
                sp.GetRequiredService<IHostApplicationLifetime>()));
            services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<StatusService>());
            services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<ServerLoadingProgressService>());
            services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<SaveService>());
            services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<GameResourceLoaderService>());
            services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<PacketRegistryService>());
            services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<LiteNetLibServerService>());
            services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<CommandService>());

            if (includeConsoleInput)
            {
                services.AddSingleton<ConsoleInputService>(sp => new(
                    sp.GetRequiredService<CommandService>()));
                services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<ConsoleInputService>());
            }

            services.AddSingleton<ServerManagementService>(sp => new(
                sp.GetRequiredService<IHostApplicationLifetime>(),
                sp.GetRequiredService<StatusService>(),
                sp.GetRequiredService<CommandService>(),
                sp.GetRequiredService<LiteNetLibServerService>(),
                sp.GetRequiredService<ServerLoadingProgressService>()));
            services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<ServerManagementService>());

            var provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateOnBuild = false,
                ValidateScopes = false
            });
            var serverHost = new ServerHost(
                provider,
                lifetime,
                provider.GetServices<IHostedService>());
            return serverHost;
        }

        public static async Task RunAsync(string[] args)
        {
            ServerLaunchOptions options;
            try
            {
                options = ServerLaunchOptions.Parse(args);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                Console.Error.WriteLine(ServerLaunchOptions.Usage);
                Environment.ExitCode = 2;
                return;
            }

            if (options.ShowHelp)
            {
                Console.WriteLine(ServerLaunchOptions.Usage);
                return;
            }

            var host = Build(options, includeConsoleInput: true);
            var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();

            Log.Print($"[BootStartup] Runtime: {Environment.Version} ({(Environment.Is64BitProcess ? "x64" : "x86")}), Host: {Environment.OSVersion}");
            Log.Print($"[BootStartup] Data directory: {options.DataDirectory}");
            Log.Print($"[BootStartup] Game Channel: {options.Channel}");

            Console.CancelKeyPress += (_, cancelArgs) =>
            {
                cancelArgs.Cancel = true;
                lifetime.StopApplication();
            };

            try
            {
                await host.StartAsync(CancellationToken.None).ConfigureAwait(false);
                await Task.Delay(Timeout.InfiniteTimeSpan, lifetime.ApplicationStopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Log.PrintErr(ex.ToString());
            }

            await host.StopAsync(CancellationToken.None).ConfigureAwait(false);
            host.Dispose();
        }
    }
}
