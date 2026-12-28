using Core.Supports.Exceptions;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Core.Supports.Idempotency
{
    /// <summary>The outcome of <see cref="IdempotencyStore{T}.Run"/>: the shared result, and whether it was started by an earlier request.</summary>
    public class IdempotentCall<T>
    {
        public Task<T> Result { get; }
        public bool Replayed { get; }

        public IdempotentCall(Task<T> result, bool replayed)
        {
            Result = result;
            Replayed = replayed;
        }
    }

    /// <summary>
    /// Runs an operation once per (user id, Idempotency-Key). Requests that repeat the key while it runs wait for the
    /// same result, and a successful result is replayed for the TTL after it completes. A failure is shared with the
    /// requests already waiting on it, then forgotten, so the next request with the key runs again.
    /// It is in memory and per process: entries are lost on restart and are not shared between instances.
    /// At most <c>maxEntries</c> entries are kept, in-flight ones included; the oldest is dropped first.
    /// </summary>
    public class IdempotencyStore<T>
    {
        private class Entry
        {
            public (string UserId, string Key) Id { get; set; }
            public string BodyHash { get; set; }
            public TaskCompletionSource<T> Completion { get; set; }
            public DateTime? CompletedAt { get; set; }
            public LinkedListNode<Entry> Node { get; set; }
        }

        private readonly object _gate = new object();
        private readonly Dictionary<(string UserId, string Key), Entry> _entries = new Dictionary<(string UserId, string Key), Entry>();

        // Insertion order, oldest first, for eviction.
        private readonly LinkedList<Entry> _order = new LinkedList<Entry>();

        private readonly TimeSpan _ttl;
        private readonly int _maxEntries;
        private readonly Func<DateTime> _utcNow;

        public IdempotencyStore(TimeSpan ttl, int maxEntries, Func<DateTime> utcNow = null)
        {
            if (ttl <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(ttl), "The TTL must be positive.");
            }
            if (maxEntries <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxEntries), "The entry limit must be positive.");
            }

            _ttl = ttl;
            _maxEntries = maxEntries;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        internal int Count
        {
            get
            {
                lock (_gate)
                {
                    return _entries.Count;
                }
            }
        }

        /// <summary>
        /// Starts <paramref name="operation"/> for a new (user, key), or returns the result of the earlier request with it
        /// (<see cref="IdempotentCall{T}.Replayed"/> is then true). Throws <see cref="IdempotencyKeyReusedException"/> when the
        /// key is already stored with a different body hash. The operation does not depend on the caller: a caller that
        /// stops waiting does not stop it.
        /// </summary>
        public IdempotentCall<T> Run(string userId, string key, string bodyHash, Func<Task<T>> operation)
        {
            var id = (userId, key);
            Entry entry;

            lock (_gate)
            {
                RemoveExpired(_utcNow());

                if (_entries.TryGetValue(id, out var existing))
                {
                    if (existing.BodyHash != bodyHash)
                    {
                        throw new IdempotencyKeyReusedException();
                    }

                    return new IdempotentCall<T>(existing.Completion.Task, true);
                }

                while (_entries.Count >= _maxEntries)
                {
                    Remove(_order.First.Value);
                }

                entry = new Entry
                {
                    Id = id,
                    BodyHash = bodyHash,
                    Completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously)
                };
                entry.Node = _order.AddLast(entry);
                _entries.Add(id, entry);
            }

            _ = Complete(entry, operation);

            return new IdempotentCall<T>(entry.Completion.Task, false);
        }

        /// <summary>Returns the lowercase hex SHA-256 of the UTF-8 bytes of <paramref name="body"/>.</summary>
        public static string HashBody(string body)
        {
            using var sha256 = SHA256.Create();
            return Convert.ToHexString(sha256.ComputeHash(Encoding.UTF8.GetBytes(body ?? string.Empty))).ToLowerInvariant();
        }

        private async Task Complete(Entry entry, Func<Task<T>> operation)
        {
            T result;
            try
            {
                result = await operation();
            }
            catch (Exception ex)
            {
                // Forget the failure before releasing the waiters, so a request that arrives afterwards runs again.
                lock (_gate)
                {
                    if (IsCurrent(entry))
                    {
                        Remove(entry);
                    }
                }
                entry.Completion.SetException(ex);
                return;
            }

            lock (_gate)
            {
                if (IsCurrent(entry))
                {
                    entry.CompletedAt = _utcNow();
                }
            }
            entry.Completion.SetResult(result);
        }

        // In-flight entries have no completion time, so they never expire.
        private void RemoveExpired(DateTime now)
        {
            var node = _order.First;
            while (node != null)
            {
                var next = node.Next;
                if (node.Value.CompletedAt.HasValue && node.Value.CompletedAt.Value + _ttl <= now)
                {
                    Remove(node.Value);
                }
                node = next;
            }
        }

        private bool IsCurrent(Entry entry) => _entries.TryGetValue(entry.Id, out var current) && ReferenceEquals(current, entry);

        private void Remove(Entry entry)
        {
            _entries.Remove(entry.Id);
            _order.Remove(entry.Node);
        }
    }
}
