using System.IO.Compression;

namespace OpenKleins.Patcher.Modules
{
    /// <summary>
    /// 游戏本体的平台 HTTP 和业务 TCP 本地替身
    /// 平台请求返回最小配置, 业务端口只负责让游戏建立连接
    /// </summary>
    internal sealed class LocalNetworkServer : IDisposable
    {
        private readonly IPatcherLog log;
        private TcpListener? http;
        private TcpListener? business;
        private volatile bool running;

        public LocalNetworkServer(IPatcherLog log)
        {
            this.log = log;
            Log = log;
        }

        internal static IPatcherLog? Log { get; private set; }

        public void Start()
        {
            running = true;
            StartHttp();
            StartBusiness();
        }

        public void Dispose()
        {
            running = false;
            try
            {
                http?.Stop();
            }
            catch (Exception)
            {
            }

            try
            {
                business?.Stop();
            }
            catch (Exception)
            {
            }
        }

        private void StartHttp()
        {
            try
            {
                http = new TcpListener(IPAddress.Loopback, 10300);
                http.Start();
                var thread = new Thread(HttpLoop)
                {
                    IsBackground = true,
                    Name = "OpenKleins.LocalHttp"
                };
                thread.Start();
                log.Info("[LocalServer] platform-http listen 127.0.0.1:10300.");
            }
            catch (Exception ex)
            {
                log.Warn($"[LocalServer] platform-http failed: {LogFields.Err(ex)}.");
            }
        }

        private void StartBusiness()
        {
            try
            {
                business = new TcpListener(IPAddress.Loopback, 10301);
                business.Start();
                var thread = new Thread(BusinessLoop)
                {
                    IsBackground = true,
                    Name = "OpenKleins.LocalBusiness"
                };
                thread.Start();
                log.Info("[LocalServer] business-tcp listen 127.0.0.1:10301.");
            }
            catch (Exception ex)
            {
                log.Warn($"[LocalServer] business-tcp failed: {LogFields.Err(ex)}.");
            }
        }

        private void HttpLoop()
        {
            while (running)
            {
                TcpClient? client = null;
                try
                {
                    client = http!.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(_ => HandleHttp(client!));
                }
                catch (Exception)
                {
                    if (!running)
                    {
                        return;
                    }

                    client?.Close();
                }
            }
        }

        private void BusinessLoop()
        {
            while (running)
            {
                TcpClient? client = null;
                try
                {
                    client = business!.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(_ => HoldBusiness(client!));
                }
                catch (Exception)
                {
                    if (!running)
                    {
                        return;
                    }

                    client?.Close();
                }
            }
        }

        private static void HoldBusiness(TcpClient client)
        {
            try
            {
                using (client)
                using (var stream = client.GetStream())
                {
                    var buffer = new byte[4096];
                    while (stream.Read(buffer, 0, buffer.Length) > 0)
                    {
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        private void HandleHttp(TcpClient client)
        {
            try
            {
                using (client)
                using (var stream = client.GetStream())
                {
                    var request = ReadRequest(stream);
                    var path = GetPath(request);
                    log.Debug($"[LocalServer] request path: {LogFields.Quote(path)}.");
                    var body = BuildResponse(path);
                    var bytes = Encoding.UTF8.GetBytes(body);
                    log.Debug($"[LocalServer] response path: {LogFields.Quote(path)} (status=200 bytes={bytes.Length}).");
                    var header = "HTTP/1.1 200 OK\r\n"
                        + "Date: " + DateTime.UtcNow.ToString("R", CultureInfo.InvariantCulture) + "\r\n"
                        + "Content-Type: application/json\r\n"
                        + "Content-Length: " + bytes.Length + "\r\n"
                        + "Connection: close\r\n\r\n";
                    var headerBytes = Encoding.ASCII.GetBytes(header);
                    stream.Write(headerBytes, 0, headerBytes.Length);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                }
            }
            catch (Exception)
            {
            }
        }

        private static string ReadRequest(NetworkStream stream)
        {
            var buffer = new byte[65536];
            var total = 0;
            var headerEnd = -1;
            while (total < buffer.Length)
            {
                var read = stream.Read(buffer, total, buffer.Length - total);
                if (read <= 0)
                {
                    break;
                }

                total += read;
                var text = Encoding.ASCII.GetString(buffer, 0, total);
                headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (headerEnd >= 0)
                {
                    break;
                }
            }

            if (headerEnd < 0)
            {
                return Encoding.ASCII.GetString(buffer, 0, total);
            }

            var headers = Encoding.ASCII.GetString(buffer, 0, headerEnd);
            var contentLength = 0;
            foreach (var line in headers.Split(new[] { "\r\n" }, StringSplitOptions.None))
            {
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                {
                    int.TryParse(line.Substring("Content-Length:".Length).Trim(), out contentLength);
                }
            }

            var expected = headerEnd + 4 + contentLength;
            while (total < expected && total < buffer.Length)
            {
                var read = stream.Read(buffer, total, expected - total);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return Encoding.ASCII.GetString(buffer, 0, total);
        }

        private static string GetPath(string request)
        {
            var firstLine = request.Split(new[] { "\r\n" }, StringSplitOptions.None)[0];
            var parts = firstLine.Split(' ');
            if (parts.Length < 2)
            {
                return "/";
            }

            var path = parts[1];
            var query = path.IndexOf('?');
            return query >= 0 ? path.Substring(0, query) : path;
        }

        internal static string BuildResponse(string path)
        {
            if (path.IndexOf("baseapi/v1/config", StringComparison.Ordinal) >= 0)
            {
                return "{\"code\":0,\"msg\":\"ok\",\"data\":" + BuildPlatformConfig() + "}";
            }

            if (path.IndexOf("baseapi/v1/update", StringComparison.Ordinal) >= 0
                || path.IndexOf("baseapi/v1/getResVer", StringComparison.Ordinal) >= 0)
            {
                return GetUpdateDescription();
            }

            if (path.IndexOf("acc/api/acc/v1/thirdLogin", StringComparison.Ordinal) >= 0
                || path.IndexOf("acc/api/acc/v1/login", StringComparison.Ordinal) >= 0
                || path.IndexOf("acc/api/acc/v1/devicelogin", StringComparison.Ordinal) >= 0)
            {
                return "{\"code\":0,\"msg\":\"ok\",\"data\":{"
                    + "\"userId\":20210204,\"token\":\"openkleins\","
                    + "\"logOffTime\":0,\"isVirtual\":0,\"index\":0}}";
            }

            if (path.IndexOf("idcard/v1/query", StringComparison.Ordinal) >= 0)
            {
                return "{\"code\":0,\"msg\":\"ok\",\"data\":{"
                    + "\"status\":0,\"age\":18,\"birthDay\":\"2000-01-01\","
                    + "\"pi\":0,\"idNum\":\"110101200001010000\"}}";
            }

            if (path.IndexOf("notice/api/notice/v1/getMaintainNotice", StringComparison.Ordinal) >= 0)
            {
                return "{\"code\":0,\"msg\":\"ok\",\"data\":{\"id\":0}}";
            }

            if (path.IndexOf("notice/api/notice/v1/getGeneralNotice", StringComparison.Ordinal) >= 0)
            {
                return "{\"code\":0,\"msg\":\"ok\",\"data\":[]}";
            }

            return "{\"code\":0,\"msg\":\"ok\",\"data\":{}}";
        }

        /// <summary>
        /// 返回游戏自带的资源描述文件
        /// </summary>
        private static string? updateDescription;

        internal static string GetUpdateDescription()
        {
            if (updateDescription != null)
            {
                return updateDescription;
            }

            // Windows / Linux
            if (Application.platform != RuntimePlatform.Android)
            {
                updateDescription = "{\"code\":0,\"msg\":\"ok\",\"data\":{"
                    + "\"updateType\":\"res\",\"updateList\":[],"
                    + "\"resUrl\":\"http://127.0.0.1:10300/res/\",\"bin\":\"\"}}";
                return updateDescription;
            }

            // Android
            var path = Path.Combine(Application.persistentDataPath, "File_res", "DescriptionFile.json");
            if (File.Exists(path))
            {
                try
                {
                    var text = File.ReadAllText(path);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        updateDescription = WrapUpdateManifest(text);
                        return updateDescription;
                    }

                    Log?.Warn($"[LocalServer] DescriptionFile.json is empty: {LogFields.Quote(path)}.");
                }
                catch (Exception ex)
                {
                    Log?.Warn($"[LocalServer] read DescriptionFile.json failed: {LogFields.Quote(path)} {LogFields.Err(ex)}.");
                }
            }
            else
            {
                Log?.Warn($"[LocalServer] DescriptionFile.json missing: {LogFields.Quote(path)}.");
            }

            try
            {
                var apk = Application.dataPath;
                if (File.Exists(apk))
                {
                    using var stream = File.OpenRead(apk);
                    using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                    var entry = archive.GetEntry("assets/DescriptionFile.json");
                    if (entry != null)
                    {
                        using var reader = new StreamReader(entry.Open());
                        var text = reader.ReadToEnd();
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            updateDescription = WrapUpdateManifest(text);
                            return updateDescription;
                        }

                        Log?.Warn("[LocalServer] APK DescriptionFile.json is empty.");
                    }
                    else
                    {
                        Log?.Warn("[LocalServer] APK DescriptionFile.json entry missing.");
                    }
                }
                else
                {
                    Log?.Warn($"[LocalServer] APK path missing: {LogFields.Quote(apk)}.");
                }
            }
            catch (Exception ex)
            {
                Log?.Warn($"[LocalServer] read APK DescriptionFile.json failed: {LogFields.Err(ex)}.");
            }

            Log?.Error("[LocalServer] Android DescriptionFile.json unavailable; cannot serve update description.");
            return "{\"code\":500,\"msg\":\"DescriptionFile.json not found\",\"data\":null}";
        }

        /// <summary>
        /// 将 Android 的原始 DescriptionFile.json 包装成平台接口统一的 code/msg/data 响应
        /// </summary>
        private static string WrapUpdateManifest(string manifest)
        {
            var trimmed = manifest.TrimStart();
            if (trimmed.StartsWith("{\"code\"", StringComparison.Ordinal))
            {
                return manifest;
            }

            return "{\"code\":0,\"msg\":\"ok\",\"data\":" + manifest + "}";
        }

        internal static string BuildPlatformConfig()
        {
            return "{"
                + "\"env\":2,\"envName\":\"release\","
                + "\"accUri\":\"http://127.0.0.1:10300/acc\","
                + "\"idcardUri\":\"http://127.0.0.1:10300/idcard\","
                + "\"noticeUri\":\"http://127.0.0.1:10300/notice\","
                + "\"noticeWebUri\":\"http://127.0.0.1:10300/noticeweb\","
                + "\"serviceUri\":\"http://127.0.0.1:10300/service\","
                + "\"exchangeUri\":\"http://127.0.0.1:10300/exchange\","
                + "\"logUri\":\"http://127.0.0.1:10300/log\","
                + "\"orderUri\":\"http://127.0.0.1:10300/order\","
                + "\"partUri\":\"http://127.0.0.1:10300/part\","
                + "\"gameServerUri\":[{\"serverId\":1,\"serverName\":\"OpenKleins\",\"ip\":\"127.0.0.1\",\"port\":10301}]"
                + "}";
        }
    }
}








