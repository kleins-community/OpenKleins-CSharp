using OpenKleins.Patcher.Hijack;
using OpenKleins.Patcher.Modules;
using System.Runtime.InteropServices;

namespace OpenKleins.Patcher
{
    [BepInPlugin("openkleins.patcher", "OpenKleins.Patcher", PluginVersion.Value)]
    public sealed class PatcherPlugin : BasePlugin
    {
        private ConfigEntry<string> host = null!;
        private ConfigEntry<int> port = null!;
        private ConfigEntry<bool> consoleUtf8 = null!;
        private PatcherRuntime? runtime;

        public override void Load()
        {
            var log = new PluginLog(Log);

            host = Config.Bind("server", "host", "127.0.0.1", "OpenKleins server host");
            port = Config.Bind("server", "port", 10302, "OpenKleins server port");
            consoleUtf8 = Config.Bind("console", "utf8", true, "Use UTF-8 for the BepInEx console output");
            ConfigureConsole(log);

            var version = typeof(PatcherPlugin).Assembly.GetName().Version?.ToString(4) ?? "0.0.0.0";
            log.Info($"[Core] Plugin version: {version}, Server: {host.Value}:{port.Value}, ConsoleUtf8: {consoleUtf8.Value}");

            runtime = new PatcherRuntime(log, host.Value, port.Value);
            runtime.Start((patchLog, bridge, local) => new IDisposable[]
            {
                BusinessSendHook.Bind(bridge),
                WebRequestHook.Bind(local, patchLog),
            });
        }

        public override bool Unload()
        {
            runtime?.Stop();
            return true;
        }

        /// <summary>
        /// 将控制台输出代码页切换为 UTF-8，仅在 Windows 控制台生效
        /// </summary>
        private void ConfigureConsole(IPatcherLog log)
        {
            if (!consoleUtf8.Value)
            {
                return;
            }

            try
            {
                if (SetConsoleOutputCP(65001))
                {
                    log.Debug("[Core] console-code-page=65001.");
                }
            }
            catch (Exception ex)
            {
                log.Debug($"[Core] console-code-page unchanged {LogFields.Err(ex)}.");
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleOutputCP(uint codePage);
    }
}
