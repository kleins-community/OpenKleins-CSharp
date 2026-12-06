using HarmonyLib;
using Il2CppInterop.Runtime;
using OpenKleins.Patcher.Hijack;
using OpenKleins.Patcher.Modules;
using UnityEngine;

namespace OpenKleins.Patcher
{
    /// <summary>
    /// 与加载器无关的运行时
    /// </summary>
    internal sealed class PatcherRuntime
    {
        private const int FirstChanceSampleLimit = 3;
        private const string LocalBaseUrl = "http://127.0.0.1:10300/kleins/origin/v1/";

        private readonly IPatcherLog log;
        private readonly string host;
        private readonly int port;

        private LocalNetworkServer? local;
        private GameBridge? bridge;
        private ConfigExporter? configExporter;
        private LuaPatchLoader? luaPatches;
        private HarmonyLib.Harmony? harmony;
        private Application.LogCallback? unityLog;
        private Thread? refresher;
        private volatile bool running;
        private bool platformUrlLogged;
        private bool platformUrlForced;
        private int firstChanceCount;

        [ThreadStatic] private static bool loggingFirstChance;

        public PatcherRuntime(IPatcherLog log, string host, int port)
        {
            this.log = log;
            this.host = host;
            this.port = port;
        }

        public void Start()
        {
            local = new LocalNetworkServer(log);
            local.Start();
            ForcePlatformUrl();

            bridge = new GameBridge(host, port, log);
            bridge.Start();
            luaPatches = new LuaPatchLoader(log);
            configExporter = new ConfigExporter(bridge, luaPatches, log);
            bridge.BeforeLogin = () =>
            {
                luaPatches?.ApplyRuntimePatches();
                return configExporter?.ExportBeforeLogin() ?? false;
            };
            bridge.LoginHandled = () =>
            {
                luaPatches?.ApplyRuntimePatches();
                configExporter?.Start();
            };
            BusinessSendHook.Bridge = bridge;
            WebRequestHook.Log = log;

            AppDomain.CurrentDomain.FirstChanceException += OnFirstChance;
            unityLog = DelegateSupport.ConvertDelegate<Application.LogCallback>(new Action<string, string, LogType>(OnUnityLog));
            Application.add_logMessageReceived(unityLog);
            running = true;
            InstallHooks();
            refresher = new Thread(RefreshLoop)
            {
                IsBackground = true,
                Name = "OpenKleins.Patcher"
            };
            refresher.Start();

            log.Info("[Core] ready.");
        }

        public void Stop()
        {
            running = false;
            try
            {
                refresher?.Join(2000);
            }
            catch (Exception)
            {
            }

            AppDomain.CurrentDomain.FirstChanceException -= OnFirstChance;
            if (unityLog != null)
            {
                Application.remove_logMessageReceived(unityLog);
            }
            if (harmony != null) PatchRegistry.Uninstall(harmony, log);
            BusinessSendHook.Bridge = null;
            bridge?.Dispose();
            local?.Dispose();
            MainThreadDispatcher.Stop();

            var suppressed = Volatile.Read(ref firstChanceCount) - FirstChanceSampleLimit;
            if (suppressed > 0)
            {
                log.Info($"[Unity] nre suppressed (total={suppressed}).");
            }

            log.Info("[Core] unloaded.");
        }

        private void RefreshLoop()
        {
            while (running)
            {
                Thread.Sleep(500);
                if (!running)
                {
                    return;
                }

                ForcePlatformUrl();
                configExporter?.Tick();
            }
        }

        private void ForcePlatformUrl()
        {
            if (platformUrlForced)
            {
                return;
            }

            try
            {
                var data = DataCenter.Instance;
                if (data != null && data.GameConfig != null)
                {
                    data.GameConfig.PlatfromUrl = LocalBaseUrl;
                    platformUrlForced = true;
                    if (!platformUrlLogged)
                    {
                        platformUrlLogged = true;
                        log.Info($"[Core] platform-url forced url: {LogFields.Quote(LocalBaseUrl)}.");
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        private void InstallHooks()
        {
            try
            {
                harmony ??= new HarmonyLib.Harmony("openkleins.patcher.hijack");
                harmony.UnpatchSelf();

                var results = PatchRegistry.Install(harmony, log);
                if (results.Any(r => r.Critical && !r.Ok))
                {
                    log.Error("[Hooks] critical patch failed, plugin disabled.");
                    running = false;
                    bridge?.Dispose();
                    local?.Dispose();
                }
            }
            catch (Exception ex)
            {
                log.Error("[Hooks] install failed: ", ex);
            }
        }

        private void OnUnityLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Exception)
            {
                return;
            }

            log.Error("[Unity] exception" + Environment.NewLine + condition + Environment.NewLine + stackTrace);
        }

        private void OnFirstChance(object? sender, FirstChanceExceptionEventArgs args)
        {
            if (args.Exception is not NullReferenceException || loggingFirstChance)
            {
                return;
            }

            var count = Interlocked.Increment(ref firstChanceCount);
            if (count > FirstChanceSampleLimit)
            {
                return;
            }

            loggingFirstChance = true;
            try
            {
                if (count == 1)
                {
                    log.Warn($"[Unity] first-chance NullReferenceException: sampling first {FirstChanceSampleLimit}, later occurrences suppressed.");
                }

                log.Warn("[Unity] nre sample #" + count + Environment.NewLine + args.Exception);
            }
            finally
            {
                loggingFirstChance = false;
            }
        }
    }
}
