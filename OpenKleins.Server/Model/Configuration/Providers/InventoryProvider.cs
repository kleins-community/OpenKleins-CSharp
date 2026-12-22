using OpenKleins.Model.DataStructures;
using OpenKleins.Server.Model.Logging;

namespace OpenKleins.Server.Model.Configuration.Providers
{
    /// <summary>
    /// 背包物品和道具数据
    /// </summary>
    internal sealed class InventoryProvider
    {
        private readonly ProviderContext context;

        public InventoryProvider(ProviderContext context)
        {
            this.context = context;
        }

        public GetStoreResponsePacket BuildStore()
        {
            if (Environment.GetEnvironmentVariable("OPENKLEINS_SAFE_MODE") == "1")
            {
                return new GetStoreResponsePacket();
            }

            var allowed = new HashSet<uint>();
            // 75 是抽卡券，卡池界面需要从商店数据里读取它的数量
            allowed.Add(75);
            var nonStackable = new HashSet<uint>();
            var rows = context.Resources.GetRows("dataconfig_itembase");
            for (var i = 0; i < rows.Length; i++)
            {
                var id = rows[i].GetLong("id", 0);
                if (id > 0 && id <= uint.MaxValue && rows[i].GetInt("is_stack", 1) != 1)
                {
                    nonStackable.Add((uint)id);
                }

                var type = rows[i].GetInt("type", 0);
                var useWay = rows[i].GetInt("use_way", 0);
                var isUpgradeMaterial = (type == 2 && useWay == 1) || (type == 3 && useWay == 3);
                if (!isUpgradeMaterial)
                {
                    continue;
                }

                if (id > 0 && id <= uint.MaxValue)
                {
                    allowed.Add((uint)id);
                }
            }

            var items = new List<StoreItemSummary>(context.Save.Items.Length);
            for (var i = 0; i < context.Save.Items.Length; i++)
            {
                if (allowed.Count > 0 && !allowed.Contains(context.Save.Items[i].Id))
                {
                    continue;
                }

                var count = (uint)Math.Max(0, context.Save.Items[i].Count);
                if (nonStackable.Contains(context.Save.Items[i].Id) && count > 1)
                {
                    count = 1;
                }

                items.Add(new StoreItemSummary
                {
                    Id = context.Save.Items[i].Id,
                    Count = count
                });
            }

            Log.Print("store response materials=" + items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return new GetStoreResponsePacket { Items = items.ToArray() };
        }

        public bool UnlockAllItems()
        {
            var rows = context.Resources.GetRows("dataconfig_itembase");
            Log.Print("unlock items from config: " + rows.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (rows.Length == 0)
            {
                return false;
            }

            var items = new List<InventoryItem>(context.Save.Items);
            for (var i = 0; i < rows.Length; i++)
            {
                var id = rows[i].GetLong("id", -1);
                if (id <= 0 || id > uint.MaxValue)
                {
                    continue;
                }

                var itemId = (uint)id;
                var count = rows[i].GetInt("is_stack", 1) == 1 ? 999999 : 1;
                var found = false;
                for (var n = 0; n < items.Count; n++)
                {
                    if (items[n].Id == itemId)
                    {
                        items[n].Count = count;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    items.Add(new InventoryItem { Id = itemId, Count = count });
                }
            }

            context.Save.Items = items.ToArray();
            context.SaveGame();
            return true;
        }

        public bool GrantItem(uint itemId, int count)
        {
            if (count <= 0)
            {
                return false;
            }

            var items = new List<InventoryItem>(context.Save.Items);
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Id == itemId)
                {
                    items[i].Count += count;
                    context.Save.Items = items.ToArray();
                    context.SaveGame();
                    return true;
                }
            }

            items.Add(new InventoryItem { Id = itemId, Count = count });
            context.Save.Items = items.ToArray();
            context.SaveGame();
            return true;
        }
    }
}

