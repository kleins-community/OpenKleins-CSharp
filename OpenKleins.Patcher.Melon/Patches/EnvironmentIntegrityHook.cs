using System.Reflection;
using HarmonyLib;
using OpenKleins.Patcher.Modules;
using OpenKleins.Patcher.Patches.Metadata;

namespace OpenKleins.Patcher.Hijack
{
    /// <summary>
    /// 在 CheckEnvironmentTask 执行前刷新资源目录时间键并清除错误位
    /// </summary>
    [GamePatch(nameof(EnvironmentIntegrityHook), order: 5)]
    [HarmonyPatch]
    internal static class EnvironmentIntegrityHook
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            // Android interop 命名空间为 Il2CppHotUpdate
            var type = AccessTools.TypeByName("Il2CppHotUpdate.CheckEnvironmentTask");
            if (type == null)
            {
                yield break;
            }

            var execute = AccessTools.Method(type, "Execute");
            if (execute != null)
            {
                yield return execute;
            }
        }

        [HarmonyPrefix]
        private static void Prefix()
        {
            ResourcesResponser.RefreshAssetIntegrityState();
        }
    }
}
