namespace OpenKleins.Patcher.Hijack
{
    /// <summary>
    /// 允许静态补丁入口以一次性、可释放的方式取得服务
    /// </summary>
    internal sealed class PatchSlot<T> where T : class
    {
        private T? value;

        public T? Value
        {
            get { return Volatile.Read(ref value); }
        }

        public IDisposable Bind(T target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (Interlocked.CompareExchange(ref value, target, null) != null)
            {
                throw new InvalidOperationException($"{typeof(T).Name} is already bound.");
            }

            return new Lease(this, target);
        }

        private void Release(T target)
        {
            Interlocked.CompareExchange(ref value, null, target);
        }

        private sealed class Lease : IDisposable
        {
            private PatchSlot<T>? owner;
            private readonly T target;

            public Lease(PatchSlot<T> owner, T target)
            {
                this.owner = owner;
                this.target = target;
            }

            public void Dispose()
            {
                var current = Interlocked.Exchange(ref owner, null);
                current?.Release(target);
            }
        }
    }

    internal static class PatchBinding
    {
        public static IDisposable Combine(params IDisposable[] bindings)
        {
            return new CompositeBinding(bindings);
        }

        private sealed class CompositeBinding : IDisposable
        {
            private IDisposable[]? bindings;

            public CompositeBinding(IDisposable[] bindings)
            {
                this.bindings = bindings;
            }

            public void Dispose()
            {
                var current = Interlocked.Exchange(ref bindings, null);
                if (current == null)
                {
                    return;
                }

                for (var i = current.Length - 1; i >= 0; i--)
                {
                    current[i].Dispose();
                }
            }
        }
    }
}
