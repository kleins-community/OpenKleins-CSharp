using MelonLoader;
using OpenKleins.Patcher.Hijack;
using OpenKleins.Patcher.Modules;

[assembly: MelonInfo(typeof(OpenKleins.Patcher.MelonPlugin), "OpenKleins.Patcher", OpenKleins.Patcher.PluginVersion.Value, "OpenKleins")]
[assembly: MelonGame("bingkolo", "环行旅舍")]

namespace OpenKleins.Patcher
{
    public sealed class MelonPlugin : MelonMod
    {
        private PatcherRuntime? runtime;
        private ServerLauncher? server;
        private volatile bool unloading;

        public override void OnInitializeMelon()
        {
            var log = new MelonLog();

            var category = MelonPreferences.CreateCategory("OpenKleins");
            var host = category.CreateEntry("host", "127.0.0.1", "OpenKleins server host");
            var port = category.CreateEntry("port", 10302, "OpenKleins server port");

            var version = typeof(MelonPlugin).Assembly.GetName().Version?.ToString(4) ?? "0.0.0.0";
            log.Info($"[Core] Plugin version: {version}, Server: {host.Value}:{port.Value}");

            // 异步启动服务端
            MainThreadDispatcher.Start(log);

            try
            {
                server = new ServerLauncher();
                server.Start(port.Value, started =>
                {
                    if (!started)
                    {
                        log.Error("[Server] embedded server failed to start. patcher runtime not started.");
                        return;
                    }

                    if (unloading)
                    {
                        return;
                    }

                    if (!MainThreadDispatcher.Post(() =>
                        {
                            if (unloading)
                            {
                                return;
                            }

                            runtime = new PatcherRuntime(log, host.Value, port.Value);
                            runtime.Start((patchLog, bridge, local) => new IDisposable[]
                            {
                                BusinessSendHook.Bind(bridge),
                                WebRequestHook.Bind(local, patchLog)
                            });
                        }))
                    {
                        log.Error("[Server] failed to schedule patcher runtime on the main thread.");
                    }
                });
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[Server] start failed: {ex}");
            }
        }

        public override void OnDeinitializeMelon()
        {
            unloading = true;
            runtime?.Stop();
            server?.Stop();
            MainThreadDispatcher.Stop();
        }
    }
}
