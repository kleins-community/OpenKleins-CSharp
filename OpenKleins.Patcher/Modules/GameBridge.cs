using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace OpenKleins.Patcher.Modules
{
    /// <summary>
    /// 游戏业务消息与服务端之间的桥
    /// </summary>
    internal sealed class GameBridge : IDisposable
    {
        private const int ConnectLogInterval = 10;
        private const int ConnectTimeoutMs = 5000;
        private const int ReadyTimeoutMs = 5000;

        private readonly string host;
        private readonly int port;
        private readonly IPatcherLog log;
        private int attempts;
        private readonly ManualResetEventSlim ready = new ManualResetEventSlim(false);
        private readonly ManualResetEventSlim reconnectRequested = new ManualResetEventSlim(false);
        private readonly ConcurrentDictionary<long, CallbackLease> leases = new ConcurrentDictionary<long, CallbackLease>();
        private NetworkClient? link;
        private Thread? worker;
        private long nextLeaseId;
        private readonly object handshakeLock = new();
        private volatile bool running;
        private bool handshakeDone;
        private volatile bool serverConfigReady;
        private string serverConfigBuild = string.Empty;

        public GameBridge(string host, int port, IPatcherLog log)
        {
            this.host = host;
            this.port = port;
            this.log = log;
        }

        public bool IsReady
        {
            get
            {
                var current = link;
                return ready.IsSet && current != null && current.IsConnected;
            }
        }

        public Func<bool>? BeforeLogin { get; set; }

        public Action? LoginHandled { get; set; }

        /// <summary>
        /// 服务端是否已持有当前构建的配置快照
        /// </summary>
        public bool ServerConfigReady
        {
            get { return serverConfigReady; }
        }

        public string ServerConfigBuild
        {
            get { return serverConfigBuild; }
        }

        public void Start()
        {
            running = true;
            worker = new Thread(ConnectLoop)
            {
                IsBackground = true,
                Name = "OpenKleins.GameBridge"
            };
            worker.Start();
        }

        public bool SendConfigSnapshot(ConfigSnapshot snapshot)
        {
            var current = link;
            if (current == null || !current.IsConnected)
            {
                return false;
            }

            try
            {
                current.Send(new ConfigSnapshotPacket { Snapshot = snapshot });
                return true;
            }
            catch (Exception ex)
            {
                log.Warn($"[Bridge] config-snapshot send failed {LogFields.Err(ex)}.");
                return false;
            }
        }

        /// <summary>
        /// 接受业务请求并立即返回 请求在后台线程完成后回到主线程回调
        /// </summary>
        public bool TryHandle(uint cmdId, byte[] body, CMsgDelegate? callback, uint seqId, out uint result)
        {
            result = seqId == 0 ? 1u : seqId;
            if (!running)
            {
                return false;
            }

            if (!MainThreadDispatcher.IsRunning && !MainThreadDispatcher.Start(log))
            {
                log.Warn("[Bridge] main-thread dispatcher unavailable.");
                return false;
            }

            var lease = callback == null
                ? null
                : new CallbackLease(Interlocked.Increment(ref nextLeaseId), callback);
            if (lease != null)
            {
                leases[lease.Id] = lease;
            }

            var sequence = result;
            ThreadPool.QueueUserWorkItem(_ => HandleAsync(cmdId, body, lease, sequence));
            return true;
        }

        private void HandleAsync(uint cmdId, byte[] body, CallbackLease? lease, uint sequence)
        {
            try
            {
                if (!ready.Wait(ReadyTimeoutMs))
                {
                    log.Warn($"[Bridge] not ready (cmdId={cmdId} waitedMs={ReadyTimeoutMs}).");
                    RequestReconnect();
                    PostCallback(lease, cmdId + 1, sequence, Array.Empty<byte>());
                    return;
                }

                var current = link;
                if (current == null || !current.IsConnected)
                {
                    log.Warn($"[Bridge] link down (cmdId={cmdId}).");
                    RequestReconnect();
                    PostCallback(lease, cmdId + 1, sequence, Array.Empty<byte>());
                    return;
                }

                current.GameBuild = GameBuild.Resolve();

                if (cmdId == 1001)
                {
                    EnsureHandshake(current);
                    RunOnMainThread(() =>
                    {
                        try
                        {
                            BeforeLogin?.Invoke();
                        }
                        catch (Exception ex)
                        {
                            log.Warn($"[Bridge] before-login export failed {LogFields.Err(ex)}");
                        }
                    });
                }

                var response = current.HandleGameAsync(
                    (int)cmdId,
                    (int)sequence,
                    body,
                    CancellationToken.None).GetAwaiter().GetResult();

                PostCallback(lease, (uint)response.Command, (uint)response.Sequence, response.Body);
                if (cmdId == 1001)
                {
                    QueueOnMainThread(() =>
                    {
                        try
                        {
                            LoginHandled?.Invoke();
                        }
                        catch (Exception ex)
                        {
                            log.Warn($"[Bridge] login handling failed: {LogFields.Err(ex)}.");
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                log.Error($"[Bridge] request failed(cmdId={cmdId} error={LogFields.Err(ex)}).", ex);
                RequestReconnect();
                PostCallback(lease, cmdId + 1, sequence, Array.Empty<byte>());
            }
        }

        /// <summary>
        /// 在登录导出前完成握手, 以便拿到服务端的配置快照状态
        /// </summary>
        private void EnsureHandshake(NetworkClient current)
        {
            lock (handshakeLock)
            {
                if (handshakeDone)
                {
                    return;
                }

                try
                {
                    current.GameBuild = GameBuild.Resolve();
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    var hello = current.EnsureHelloAsync(timeout.Token).GetAwaiter().GetResult();
                    serverConfigReady = hello.ConfigReady;
                    serverConfigBuild = hello.ConfigBuild;
                    handshakeDone = true;
                    log.Info($"[Bridge] handshake config-ready={hello.ConfigReady} build={LogFields.Quote(hello.ConfigBuild)} took={watch.ElapsedMilliseconds}ms.");
                }
                catch (Exception ex)
                {
                    log.Warn($"[Bridge] handshake failed {LogFields.Err(ex)}.");
                }
            }
        }

        private void RunOnMainThread(Action action)
        {
            var done = new ManualResetEventSlim(false);
            if (!MainThreadDispatcher.Post(() =>
            {
                try
                {
                    action();
                }
                finally
                {
                    done.Set();
                }
            }))
            {
                done.Dispose();
                return;
            }

            done.Wait(30000);
            done.Dispose();
        }

        private void QueueOnMainThread(Action action)
        {
            if (!MainThreadDispatcher.Post(action))
            {
                log.Warn("[Bridge] dispatch skipped (dispatcher=stopped).");
            }
        }

        private void PostCallback(CallbackLease? lease, uint command, uint sequence, byte[] body)
        {
            if (lease == null)
            {
                return;
            }

            if (!MainThreadDispatcher.Post(() => InvokeCallback(lease, command, sequence, body)))
            {
                ReleaseLease(lease);
            }
        }

        private void InvokeCallback(CallbackLease lease, uint command, uint sequence, byte[] body)
        {
            try
            {
                if (!running || lease.IsReleased)
                {
                    return;
                }

                var callback = lease.Target as Network.CMsgDelegate;
                if (callback == null)
                {
                    return;
                }

                callback.Invoke(command, sequence, cs.EnmRetCode.SUCCESS, ToMemoryStream(body));
            }
            catch (Exception ex)
            {
                log.Error($"[Bridge] callback failed (cmdId={command}): {LogFields.Err(ex)}.", ex);
            }
            finally
            {
                ReleaseLease(lease);
            }
        }

        private static Il2CppSystem.IO.MemoryStream ToMemoryStream(byte[] body)
        {
            var stream = new Il2CppSystem.IO.MemoryStream();
            if (body.Length > 0)
            {
                stream.Write(body, 0, body.Length);
            }

            return stream;
        }

        private void RequestReconnect()
        {
            ready.Reset();
            reconnectRequested.Set();
        }

        private void ReleaseLease(CallbackLease lease)
        {
            leases.TryRemove(lease.Id, out _);
            lease.Release();
        }

        public void Dispose()
        {
            running = false;
            ready.Set();
            reconnectRequested.Set();
            try
            {
                link?.Dispose();
            }
            catch (Exception)
            {
            }

            link = null;
            if (worker != null && worker != Thread.CurrentThread)
            {
                try
                {
                    worker.Join(2000);
                }
                catch (Exception)
                {
                }
            }

            foreach (var pair in leases)
            {
                pair.Value.Release();
            }

            leases.Clear();
        }

        private void ConnectLoop()
        {
            while (running)
            {
                NetworkClient? candidate = null;
                var disconnected = new ManualResetEventSlim(false);
                try
                {
                    candidate = new NetworkClient();
                    candidate.Disconnected += () =>
                    {
                        log.Info("[Bridge] disconnected.");
                        ready.Reset();
                        disconnected.Set();
                    };
                    candidate.Connect(host, port, ConnectTimeoutMs);
                    lock (handshakeLock)
                    {
                        link = candidate;
                        handshakeDone = false;
                        serverConfigReady = false;
                        serverConfigBuild = string.Empty;
                    }
                    reconnectRequested.Reset();
                    ready.Set();
                    log.Info($"[Bridge] connected host: {host}:{port} (attempts={attempts + 1}).");
                    attempts = 0;

                    var signal = WaitHandle.WaitAny(new WaitHandle[]
                    {
                        disconnected.WaitHandle,
                        reconnectRequested.WaitHandle
                    });
                    log.Debug(signal == 0 ? "[Bridge] peer-closed." : "[Bridge] reconnect-requested.");
                }
                catch (Exception ex)
                {
                    attempts++;
                    if (attempts == 1 || attempts % ConnectLogInterval == 0)
                    {
                        log.Warn($"[Bridge] connect failed (attempt={attempts} host={host}:{port}): {LogFields.Err(ex)}.");
                    }
                    else
                    {
                        log.Debug($"[Bridge] connect failed (attempt={attempts}): {LogFields.Err(ex)}.");
                    }
                }
                finally
                {
                    ready.Reset();
                    if (ReferenceEquals(link, candidate))
                    {
                        link = null;
                    }

                    try
                    {
                        candidate?.Dispose();
                    }
                    catch (Exception)
                    {
                    }

                    disconnected.Dispose();
                }

                if (running)
                {
                    Thread.Sleep(1000);
                }
            }
        }

        private sealed class CallbackLease
        {
            private readonly GCHandle handle;
            private int released;

            public CallbackLease(long id, Network.CMsgDelegate callback)
            {
                Id = id;
                handle = GCHandle.Alloc(callback, GCHandleType.Normal);
            }

            public long Id { get; }

            public bool IsReleased
            {
                get { return Volatile.Read(ref released) != 0; }
            }

            public object? Target
            {
                get
                {
                    lock (this)
                    {
                        return released != 0 || !handle.IsAllocated ? null : handle.Target;
                    }
                }
            }

            public void Release()
            {
                lock (this)
                {
                    if (Interlocked.Exchange(ref released, 1) == 0 && handle.IsAllocated)
                    {
                        handle.Free();
                    }
                }
            }
        }
    }
}
