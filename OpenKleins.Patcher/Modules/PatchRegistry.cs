using OpenKleins.Patcher.Patches.Metadata;
using System.Reflection;

namespace OpenKleins.Patcher.Modules
{
    /// <summary>
    /// 扫描程序集中标记了 <see cref="GamePatchAttribute"/> 的补丁类，并完成安装和卸载
    /// </summary>
    internal static class PatchRegistry
    {
        /// <summary>
        /// 安装所有发现的补丁
        /// </summary>
        /// <param name="harmony">用于执行补丁的 Harmony 实例</param>
        /// <returns>每个补丁类的安装结果集合</returns>
        public static IReadOnlyList<PatchResult> Install(HarmonyLib.Harmony harmony, IPatcherLog log)
        {
            var results = new List<PatchResult>();
            foreach (var type in Discover())
            {
                var attr = type.GetCustomAttribute<GamePatchAttribute>()!;
                try
                {
                    var targets = harmony.CreateClassProcessor(type).Patch();
                    log.Debug($"[Hooks] {attr.Name} targets={targets.Count}.");
                    results.Add(new PatchResult { Type = type, Name = attr.Name, Targets = targets.Count, Critical = attr.Critical });
                }
                catch (Exception ex)
                {
                    log.Error($"[Hooks] {attr.Name} failed.", ex);
                    results.Add(new PatchResult { Type = type, Name = attr.Name, Error = ex, Critical = attr.Critical });
                }
            }

            var ok = results.Count(r => r.Ok);
            var methods = results.Where(r => r.Ok).Sum(r => r.Targets);
            log.Info($"[Hooks] installed {ok}/{results.Count} patches (methods={methods}).");
            return results;
        }

        /// <summary>
        /// 卸载全部已安装的补丁
        /// </summary>
        /// <param name="harmony">用于卸载补丁的 Harmony 实例</param>
        public static void Uninstall(HarmonyLib.Harmony harmony, IPatcherLog log)
        {
            harmony.UnpatchSelf();
            log.Info("[Hooks] uninstalled.");
        }

        private static IEnumerable<Type> Discover()
        {
            Type[] types;
            try { types = typeof(PatchRegistry).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray()!; }

            return types
                .Where(t => t is { IsClass: true, IsAbstract: true, IsSealed: true })
                .Where(t => t.GetCustomAttribute<GamePatchAttribute>() != null)
                .OrderBy(t => t.GetCustomAttribute<GamePatchAttribute>()!.Order)
                .ThenBy(t => t.Name);
        }
    }

    internal readonly struct PatchResult
    {
        public readonly Type Type { get; init; }
        public readonly string Name { get; init; }
        public readonly int Targets { get; init; }
        public readonly Exception? Error { get; init; }
        public readonly bool Critical { get; init; }
        public readonly bool Ok => Error is null && Targets > 0;
    }
}
