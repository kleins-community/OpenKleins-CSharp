using MelonLoader;
using OpenKleins.Patcher.Modules;

[assembly: MelonInfo(typeof(OpenKleins.Patcher.MelonPlugin), "OpenKleins.Patcher", "0.2.0", "OpenKleins")]
[assembly: MelonGame("bingkolo", "环行旅舍")]

namespace OpenKleins.Patcher
{
    public sealed class MelonPlugin : MelonMod
    {
        private PatcherRuntime? runtime;
        private ServerLauncher? server;

        public override void OnInitializeMelon()
        {
            var log = new MelonLog();

            var category = MelonPreferences.CreateCategory("OpenKleins");
            var host = category.CreateEntry("host", "127.0.0.1", "OpenKleins server host");
            var port = category.CreateEntry("port", 10302, "OpenKleins server port");

            var version = typeof(MelonPlugin).Assembly.GetName().Version?.ToString(4) ?? "0.0.0.0";
            log.Info($"[Core] Plugin version: {version}, Server: {host.Value}:{port.Value}");

            // 先启动服务端
            try
            {
                server = new ServerLauncher();
                server.Start(port.Value);
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[Server] start failed: {ex}");
            }

            runtime = new PatcherRuntime(log, host.Value, port.Value);
            runtime.Start();
        }

        public override void OnDeinitializeMelon()
        {
            runtime?.Stop();
            server?.Stop();
        }
    }
}
