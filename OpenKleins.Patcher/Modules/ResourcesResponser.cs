using System.IO.Compression;

namespace OpenKleins.Patcher.Modules
{
    /// <summary>
    /// 游戏资源描述清单、资源目录完整性和更新接口响应
    /// </summary>
    internal static class ResourcesResponser
    {
        private static IPatcherLog? log;

        internal static void Initialize(IPatcherLog logger)
        {
            log = logger;
        }

        internal static void EnsureStartup()
        {
            if (Application.platform != RuntimePlatform.Android)
            {
                return;
            }

            EnsureDescription();
            RefreshAssetIntegrityState();
        }

        internal static string GetUpdateDescription()
        {
            // Windows / Linux 直接返回空更新响应
            if (Application.platform != RuntimePlatform.Android)
            {
                return EmptyUpdateResponse();
            }

            // Android 优先读取本地资源描述，缺失时回退到 APK 内置描述
            EnsureDescription();

            var hasFullAssets = HasFullAssetSet();
            var manifest = ReadLocalDescription();
            if (manifest != null && hasFullAssets && !LooksLikeFullDescription(manifest))
            {
                log?.Warn("[Resources] ignoring non-full DescriptionFile.json while full data is present.");
                manifest = null;
            }

            if (manifest != null)
            {
                return WrapUpdateManifest(manifest);
            }

            if (hasFullAssets)
            {
                log?.Error("[Resources] full assets present but full DescriptionFile.json unavailable; not falling back to APK manifest.");
                return EmptyUpdateResponse();
            }

            manifest = ReadApkDescription();
            if (manifest != null)
            {
                log?.Debug("[Resources] using DescriptionFile.json from APK.");
                return WrapUpdateManifest(manifest);
            }

            log?.Error("[Resources] Android DescriptionFile.json unavailable; serving minimal update response.");
            return EmptyUpdateResponse();
        }

        // Android 资源描述读取、补齐、校验和资源完整性刷新方法
        private static void EnsureDescription()
        {
            if (Application.platform != RuntimePlatform.Android)
            {
                return;
            }

            try
            {
                var destination = LocalDescriptionPath();
                if (HasFullAssetSet())
                {
                    var localManifest = ReadDescriptionFile(destination);
                    if (localManifest == null || !LooksLikeFullDescription(localManifest))
                    {
                        log?.Warn("[Resources] full assets present but full DescriptionFile.json is missing. Restore File_res from the player's full data package.");
                        return;
                    }

                    var aligned = AlignDescriptionVersion(localManifest);
                    if (!string.Equals(localManifest, aligned, StringComparison.Ordinal))
                    {
                        WriteDescriptionFile(destination, aligned);
                        log?.Info("[Resources] aligned DescriptionFile.json binVersion to installed game version.");
                    }

                    return;
                }

                if (File.Exists(destination) && new FileInfo(destination).Length > 0)
                {
                    return;
                }

                var manifest = ReadApkDescription();
                if (manifest == null)
                {
                    return;
                }

                WriteDescriptionFile(destination, manifest);
                log?.Info($"[Resources] seeded base DescriptionFile.json from APK: {LogFields.Quote(destination)}.");
            }
            catch (Exception ex)
            {
                log?.Warn($"[Resources] ensure DescriptionFile.json failed: {LogFields.Err(ex)}.");
            }
        }

        private static bool HasFullAssetSet()
        {
            try
            {
                var ab = Path.Combine(Application.persistentDataPath, "Android", "AB");
                return File.Exists(Path.Combine(ab, "37ee85a5_c7ddf6a8ab3c064c.ab"))
                    && File.Exists(Path.Combine(ab, "xd8f85f71_cf4ae31072d79626.ab"));
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string? ReadLocalDescription()
        {
            var localPaths = new[]
            {
                LocalDescriptionPath(),
                Path.Combine(Application.persistentDataPath, "File_res", "DescriptionFile.json")
            };
            foreach (var path in localPaths)
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    var text = File.ReadAllText(path);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        return text;
                    }

                    log?.Warn($"[Resources] DescriptionFile.json is empty: {LogFields.Quote(path)}.");
                }
                catch (Exception ex)
                {
                    log?.Warn($"[Resources] read DescriptionFile.json failed: {LogFields.Quote(path)} {LogFields.Err(ex)}.");
                }
            }

            return null;
        }

        private static string? ReadApkDescription()
        {
            try
            {
                var apk = Application.dataPath;
                if (string.IsNullOrEmpty(apk)
                    || !File.Exists(apk)
                    || !apk.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                {
                    log?.Debug($"[Resources] APK path unavailable: {LogFields.Quote(apk)}.");
                    return null;
                }

                using var stream = File.OpenRead(apk);
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                var entry = archive.GetEntry("assets/DescriptionFile.json");
                if (entry == null)
                {
                    log?.Warn("[Resources] APK DescriptionFile.json entry missing.");
                    return null;
                }

                using var reader = new StreamReader(entry.Open());
                var text = reader.ReadToEnd();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }

                log?.Warn("[Resources] APK DescriptionFile.json is empty.");
                return null;
            }
            catch (Exception ex)
            {
                log?.Warn($"[Resources] read APK DescriptionFile.json failed: {LogFields.Err(ex)}.");
                return null;
            }
        }

        private static bool LooksLikeFullDescription(string manifest)
        {
            return manifest.IndexOf("37ee85a5_c7ddf6a8ab3c064c.ab", StringComparison.Ordinal) >= 0
                && manifest.IndexOf("xd8f85f71_cf4ae31072d79626.ab", StringComparison.Ordinal) >= 0;
        }

        internal static void RefreshAssetIntegrityState()
        {
            if (Application.platform != RuntimePlatform.Android)
            {
                return;
            }

            try
            {
                var root = AssetPath.GetLocalPathNoDir(LuaConst.osDir);
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    log?.Warn($"[Resources] asset root unavailable for integrity refresh: {LogFields.Quote(root)}.");
                    return;
                }

                var hash = UtilTools.GetSHA1HashOfString(UtilTools.AppendDirectoryLastWriteTime(root));
                if (string.IsNullOrEmpty(hash))
                {
                    log?.Warn("[Resources] asset integrity hash is empty.");
                    return;
                }

                var previous = ILocalStorageSaveManager.GetAssetRootLastWriteTimeKey("");
                ILocalStorageSaveManager.SetAssetRootLastWriteTimeKey(hash);
                ILocalStorageSaveManager.SetHotUpdateErrorMask(0);
                DataCenter.SaveUserProfile();
                log?.Info($"[Resources] refreshed asset integrity key (changed={!string.Equals(previous, hash, StringComparison.Ordinal)}, path={LogFields.Quote(root)}).");
            }
            catch (Exception ex)
            {
                log?.Warn($"[Resources] refresh asset integrity key failed: {LogFields.Err(ex)}.");
            }
        }

        private static string LocalDescriptionPath()
        {
            return Path.Combine(Application.persistentDataPath, "Android", "File_res", "DescriptionFile.json");
        }

        private static string? ReadDescriptionFile(string path)
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var text = File.ReadAllText(path);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        private static void WriteDescriptionFile(string path, string text)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, text, new System.Text.UTF8Encoding(false));
        }

        private static string AlignDescriptionVersion(string manifest)
        {
            var version = Application.version;
            if (string.IsNullOrWhiteSpace(version))
            {
                version = "1.5.0";
            }

            const string key = "\"binVersion\"";
            var keyIndex = manifest.IndexOf(key, StringComparison.Ordinal);
            if (keyIndex < 0)
            {
                return manifest;
            }

            var colonIndex = manifest.IndexOf(':', keyIndex + key.Length);
            if (colonIndex < 0)
            {
                return manifest;
            }

            var valueIndex = colonIndex + 1;
            while (valueIndex < manifest.Length && char.IsWhiteSpace(manifest[valueIndex]))
            {
                valueIndex++;
            }

            if (valueIndex >= manifest.Length || manifest[valueIndex] != '"')
            {
                return manifest;
            }

            var valueEnd = valueIndex + 1;
            while (valueEnd < manifest.Length)
            {
                if (manifest[valueEnd] == '\\')
                {
                    valueEnd += 2;
                    continue;
                }

                if (manifest[valueEnd] == '"')
                {
                    break;
                }

                valueEnd++;
            }

            if (valueEnd >= manifest.Length)
            {
                return manifest;
            }

            return manifest.Substring(0, valueIndex + 1)
                + version
                + manifest.Substring(valueEnd);
        }

        private static string EmptyUpdateResponse()
        {
            return "{\"code\":0,\"msg\":\"ok\",\"data\":{"
                + "\"updateType\":\"res\",\"updateList\":[],"
                + "\"resUrl\":\"http://127.0.0.1:10300/res/\",\"bin\":\"\"}}";
        }

        // 将资源描述包装为更新接口响应
        private static string WrapUpdateManifest(string manifest)
        {
            var trimmed = manifest.Trim();
            if (trimmed.StartsWith("{\"code\"", StringComparison.Ordinal))
            {
                return manifest;
            }

            if (!trimmed.StartsWith("{", StringComparison.Ordinal)
                || !trimmed.EndsWith("}", StringComparison.Ordinal))
            {
                return EmptyUpdateResponse();
            }

            return "{\"code\":0,\"msg\":\"ok\",\"data\":{"
                + "\"updateType\":\"res\",\"updateList\":[],"
                + "\"resUrl\":\"http://127.0.0.1:10300/res/\",\"bin\":\"\","
                + trimmed.Substring(1)
                + "}";
        }
    }
}
