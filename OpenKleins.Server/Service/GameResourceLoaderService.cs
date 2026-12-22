using MessagePack;
using Microsoft.Extensions.Hosting;
using OpenKleins.Model.Serialization;
using OpenKleins.Server.Model.Configuration.Launch;
using OpenKleins.Server.Model.Logging;

namespace OpenKleins.Server.Service
{
    /// <summary>
    /// 客户端导出的数据快照，由服务器加载后提供给游戏使用
    /// </summary>
    internal sealed class GameResourceLoaderService : IHostedService
    {
        private readonly string configPath;
        private readonly Dictionary<string, Dictionary<int, ConfigRow>> tables =
            new Dictionary<string, Dictionary<int, ConfigRow>>(StringComparer.Ordinal);

        private readonly Dictionary<uint, string> roleNames = new Dictionary<uint, string>();
        private ConfigSnapshot snapshot = new ConfigSnapshot();

        public GameResourceLoaderService(ServerLaunchOptions options)
        {
            Channel = options.Channel;
            ForceConfig = options.ForceConfig;
            var directory = Path.Combine(options.DataDirectory, "config");
            Directory.CreateDirectory(directory);
            configPath = Path.Combine(directory, options.Channel + ".msgpack");
        }

        public string Channel { get; }

        public bool ForceConfig { get; }

        public string GameBuild
        {
            get { return snapshot.GameBuild; }
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Load();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public string ConfigPath
        {
            get { return configPath; }
        }

        public bool IsEmpty
        {
            get { return tables.Count == 0; }
        }

        public int TableCount
        {
            get { return tables.Count; }
        }

        public void Load()
        {
            if (!File.Exists(configPath))
            {
                Log.Print("config snapshot missing, waiting for client export.");
                return;
            }

            try
            {
                var bytes = File.ReadAllBytes(configPath);
                var loaded = MessagePackSerializer.Deserialize<ConfigSnapshot>(bytes, MessagePackResolver.Options);
                if (loaded == null)
                {
                    Log.Print("config snapshot is empty, waiting for client export.");
                    return;
                }

                Apply(loaded);
                Log.Print("config snapshot loaded, tables=" + tables.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " build=" + snapshot.GameBuild);
                foreach (var pair in tables)
                {
                    Log.Print("  " + pair.Key + " rows=" + pair.Value.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                LogFields("dataconfig_role_config");
                LogFields("dataconfig_stage_minor");
                LogFields("dataconfig_itembase");
                LogItemTypes();
            }
            catch (Exception ex)
            {
                Log.Print("config snapshot load failed, waiting for client export: " + ex.Message);
            }
        }

        private void LogItemTypes()
        {
            var rows = GetRows("dataconfig_itembase");
            var counts = new Dictionary<int, int>();
            var samples = new Dictionary<int, List<string>>();
            for (var i = 0; i < rows.Length; i++)
            {
                var type = rows[i].GetInt("type", 0);
                counts.TryGetValue(type, out var count);
                counts[type] = count + 1;
                if (!samples.TryGetValue(type, out var list))
                {
                    list = new List<string>();
                    samples[type] = list;
                }

                if (list.Count < 5)
                {
                    list.Add(rows[i].GetLong("id", 0).ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + "/" + rows[i].GetString("name", string.Empty)
                        + "/q" + rows[i].GetInt("quality", 0).ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + "/u" + rows[i].GetInt("use_way", 0).ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + "/s" + rows[i].GetInt("sub_type", 0).ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }

            foreach (var pair in counts)
            {
                Log.Print("itembase type=" + pair.Key.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " count=" + pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " samples=" + string.Join(",", samples[pair.Key]));
            }

            var usage = new Dictionary<string, int>();
            for (var i = 0; i < rows.Length; i++)
            {
                var key = rows[i].GetInt("type", 0).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + "/" + rows[i].GetInt("use_way", 0).ToString(System.Globalization.CultureInfo.InvariantCulture);
                usage.TryGetValue(key, out var count);
                usage[key] = count + 1;
            }

            foreach (var pair in usage)
            {
                Log.Print("itembase usage=" + pair.Key + " count=" + pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        private void LogFields(string tableName)
        {
            var rows = GetRows(tableName);
            if (rows.Length == 0 || rows[0].Fields.Length == 0)
            {
                return;
            }

            Log.Print(tableName + " fields:");
            for (var i = 0; i < rows[0].Fields.Length; i++)
            {
                var field = rows[0].Fields[i];
                Log.Print(" " + field.Name);
                if (field.Name == "id" || field.Name == "type" || field.Name == "chapter" || field.Name == "main_id" || field.Name == "minor_id")
                {
                    Log.Print("[" + field.Value.Kind + ":" + field.Value.Integer + ":" + field.Value.Text + "]");
                }
            }

            Log.Print("\n");
        }

        public void Import(ConfigSnapshot imported)
        {
            if (imported == null)
            {
                throw new ArgumentNullException(nameof(imported));
            }

            imported.Channel = Channel;
            Apply(imported);
            Log.Print("config snapshot imported, tables=" + tables.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " build=" + snapshot.GameBuild);
            var bytes = MessagePackSerializer.Serialize(snapshot, MessagePackResolver.Options);
            var directory = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = configPath + ".tmp";
            File.WriteAllBytes(tempPath, bytes);
            File.Move(tempPath, configPath, true);
        }

        public ConfigRow[] GetRows(string tableName)
        {
            if (!tables.TryGetValue(tableName, out var table))
            {
                return Array.Empty<ConfigRow>();
            }

            var rows = new ConfigRow[table.Count];
            var index = 0;
            foreach (var pair in table)
            {
                rows[index++] = pair.Value;
            }

            Array.Sort(rows, static (a, b) => a.Index.CompareTo(b.Index));
            return rows;
        }

        public bool TryGetRow(string tableName, int rowIndex, out ConfigRow row)
        {
            row = null!;
            if (!tables.TryGetValue(tableName, out var table))
            {
                return false;
            }

            return table.TryGetValue(rowIndex, out row!);
        }

        public bool TryFindRow(string tableName, string fieldName, long fieldValue, out ConfigRow row)
        {
            row = null!;
            if (!tables.TryGetValue(tableName, out var table))
            {
                return false;
            }

            foreach (var pair in table)
            {
                if (pair.Value.GetLong(fieldName, long.MinValue) == fieldValue)
                {
                    row = pair.Value;
                    return true;
                }
            }

            return false;
        }

        public string GetRoleName(uint roleId)
        {
            if (roleNames.TryGetValue(roleId, out var cached))
            {
                return cached;
            }

            if (TryFindRow("dataconfig_role_config", "id", roleId, out var row))
            {
                var name = row.GetString("name", string.Empty);
                if (name.Length > 0)
                {
                    roleNames[roleId] = name;
                    return name;
                }
            }

            var fallback = "Role " + roleId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            roleNames[roleId] = fallback;
            return fallback;
        }

        public uint[] GetAllRoleIds()
        {
            var rows = GetRows("dataconfig_role_config");
            var result = new List<uint>(rows.Length);
            for (var i = 0; i < rows.Length; i++)
            {
                var id = rows[i].GetLong("id", -1);
                if (id > 0 && id <= uint.MaxValue)
                {
                    result.Add((uint)id);
                }
            }

            result.Sort();
            return result.ToArray();
        }

        private void Apply(ConfigSnapshot loaded)
        {
            snapshot = loaded;
            tables.Clear();
            roleNames.Clear();

            if (loaded.Tables == null)
            {
                return;
            }

            for (var i = 0; i < loaded.Tables.Length; i++)
            {
                var table = loaded.Tables[i];
                if (table == null || string.IsNullOrEmpty(table.Name))
                {
                    continue;
                }

                var index = new Dictionary<int, ConfigRow>();
                if (table.Rows != null)
                {
                    for (var r = 0; r < table.Rows.Length; r++)
                    {
                        var row = table.Rows[r];
                        if (row != null)
                        {
                            index[row.Index] = row;
                        }
                    }
                }

                tables[table.Name] = index;
            }
        }
    }
}
















