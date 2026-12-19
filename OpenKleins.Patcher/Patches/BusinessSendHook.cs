using OpenKleins.Patcher.Modules;
using OpenKleins.Patcher.Patches.Metadata;

namespace OpenKleins.Patcher.Hijack
{
    /// <summary>
    /// 拦截业务层发送, 把游戏命令转给我们自己的服务端
    /// </summary>
    
    [GamePatch(nameof(BusinessSendHook), order: 0, Critical = true)]
    [HarmonyPatch(typeof(Net), "SendMsg", new Type[]
    {
        typeof(int),
        typeof(uint),
        typeof(Il2CppStructArray<byte>),
        typeof(CMsgDelegate),
        typeof(uint),
        typeof(uint)
    })]
    internal static class BusinessSendHook
    {
        private static readonly PatchSlot<GameBridge> commands = new();

        internal static IDisposable Bind(GameBridge value)
        {
            return commands.Bind(value);
        }

        private static bool Prefix(
            int chnlID,
            uint cmdId,
            Il2CppStructArray<byte> send,
            CMsgDelegate? callBack,
            uint notifyMsgSeqID,
            uint seqIdIndex,
            ref uint __result)
        {
            var bridge = commands.Value;
            if (bridge == null)
            {
                __result = seqIdIndex == 0 ? 1u : seqIdIndex;
                callBack?.Invoke(cmdId + 1, __result, cs.EnmRetCode.SUCCESS, new Il2CppSystem.IO.MemoryStream());
                return false;
            }

            var body = new byte[send.Length];
            for (var i = 0; i < body.Length; i++)
            {
                body[i] = send[i];
            }

            return !bridge.TryHandle(cmdId, body, callBack, seqIdIndex, out __result);
        }
    }
}
