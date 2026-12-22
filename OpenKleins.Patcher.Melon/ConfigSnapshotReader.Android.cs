using System.Text.Json;

namespace OpenKleins.Patcher.Modules
{
    /// <summary>
    /// Android 端使用 .NET 的 Json 解析客户端导出的配置快照，防止崩溃
    /// </summary>
    internal static class ConfigSnapshotReader
    {
        public static ConfigSnapshot ReadJson(string json)
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = 128
            });

            var root = document.RootElement;
            var snapshot = new ConfigSnapshot
            {
                Channel = GetString(root, "channel", "steam"),
                ClientVersion = GetString(root, "clientVersion", "1.5.0"),
                CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };

            var tables = new List<ConfigTable>();
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("tables", out var tableArray)
                && tableArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var element in tableArray.EnumerateArray())
                {
                    var table = ReadTable(element);
                    if (table.Rows.Length > 0)
                    {
                        tables.Add(table);
                    }
                }
            }

            snapshot.Tables = tables.ToArray();
            return snapshot;
        }

        private static ConfigTable ReadTable(JsonElement element)
        {
            var table = new ConfigTable
            {
                Name = GetString(element, "name", string.Empty)
            };

            var rows = new List<ConfigRow>();
            if (element.ValueKind == JsonValueKind.Object
                && element.TryGetProperty("rows", out var rowData)
                && rowData.ValueKind == JsonValueKind.Object)
            {
                var sequential = 0;
                foreach (var property in rowData.EnumerateObject())
                {
                    sequential++;
                    var row = ReadRow(property.Name, property.Value, sequential);
                    if (row.Fields.Length > 0)
                    {
                        rows.Add(row);
                    }
                }
            }

            table.Rows = rows.ToArray();
            return table;
        }

        private static ConfigRow ReadRow(string key, JsonElement element, int sequential)
        {
            return new ConfigRow
            {
                Index = ParseIndex(key, sequential, element),
                Fields = ReadFields(element)
            };
        }

        private static ConfigField[] ReadFields(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                return Array.Empty<ConfigField>();
            }

            var fields = new List<ConfigField>();
            foreach (var property in element.EnumerateObject())
            {
                fields.Add(new ConfigField
                {
                    Name = property.Name,
                    Value = ReadValue(property.Value)
                });
            }

            return fields.ToArray();
        }

        private static ConfigValue ReadValue(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.True:
                    return new ConfigValue { Kind = (int)ConfigValueKind.Boolean, Boolean = true };
                case JsonValueKind.False:
                    return new ConfigValue { Kind = (int)ConfigValueKind.Boolean };
                case JsonValueKind.String:
                    return new ConfigValue { Kind = (int)ConfigValueKind.Text, Text = element.GetString() ?? string.Empty };
                case JsonValueKind.Number:
                    if (element.TryGetInt64(out var integer))
                    {
                        return new ConfigValue { Kind = (int)ConfigValueKind.Integer, Integer = integer };
                    }

                    if (element.TryGetDouble(out var floating))
                    {
                        return new ConfigValue { Kind = (int)ConfigValueKind.Float, Float = floating };
                    }

                    return new ConfigValue { Kind = (int)ConfigValueKind.None };
                case JsonValueKind.Array:
                    var items = new ConfigValue[element.GetArrayLength()];
                    var index = 0;
                    foreach (var item in element.EnumerateArray())
                    {
                        items[index++] = ReadValue(item);
                    }

                    return new ConfigValue { Kind = (int)ConfigValueKind.Array, Items = items };
                case JsonValueKind.Object:
                    return new ConfigValue
                    {
                        Kind = (int)ConfigValueKind.Table,
                        Fields = ReadFields(element)
                    };
                default:
                    return new ConfigValue { Kind = (int)ConfigValueKind.None };
            }
        }

        private static int ParseIndex(string key, int sequential, JsonElement element)
        {
            if (int.TryParse(key, out var index))
            {
                return index;
            }

            if (element.ValueKind == JsonValueKind.Object)
            {
                if (TryGetProperty(element, "id", out var id))
                {
                    return (int)id;
                }

                if (TryGetProperty(element, "ID", out var upper))
                {
                    return (int)upper;
                }
            }

            return sequential;
        }

        private static bool TryGetProperty(JsonElement element, string name, out long value)
        {
            value = 0;
            return element.TryGetProperty(name, out var property)
                && property.ValueKind == JsonValueKind.Number
                && property.TryGetInt64(out value);
        }

        private static string GetString(JsonElement element, string name, string fallback)
        {
            if (element.ValueKind == JsonValueKind.Object
                && element.TryGetProperty(name, out var value)
                && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString() ?? fallback;
            }

            return fallback;
        }
    }
}
