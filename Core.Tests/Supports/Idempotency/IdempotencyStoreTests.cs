using Core.Supports.Exceptions;
using Core.Supports.Idempotency;
using System;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Core.Tests.Supports.Idempotency
{
    public class IdempotencyStoreTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(120);
        private const string HashX = "hash-x";
        private const string HashY = "hash-y";

        private DateTime _now = T0;
        private int _runs;

        private IdempotencyStore<string> Create(int maxEntries = 10) => new IdempotencyStore<string>(Ttl, maxEntries, () => _now);

        // Counts each run and returns its number, e.g. "result-1".
        private Func<Task<string>> Counting() => () => Task.FromResult($"result-{Interlocked.Increment(ref _runs)}");

        private Func<Task<string>> Gated(Task<string> gate) => () =>
        {
            Interlocked.Increment(ref _runs);
            return gate;
        };

        [Fact]
        public async Task Run_FirstCall_RunsAndIsNotReplayed()
        {
            var store = Create();

            var call = store.Run("1", "k", HashX, Counting());

            Assert.False(call.Replayed);
            Assert.Equal("result-1", await call.Result);
            Assert.Equal(1, store.Count);
        }

        [Fact]
        public async Task Run_SameKeyAfterSuccess_ReplaysWithoutRunning()
        {
            var store = Create();
            var first = await store.Run("1", "k", HashX, Counting()).Result;

            var second = store.Run("1", "k", HashX, Counting());

            Assert.True(second.Replayed);
            Assert.Same(first, await second.Result);
            Assert.Equal(1, _runs);
        }

        [Fact]
        public async Task Run_ConcurrentDuplicates_ShareOneOperation()
        {
            var store = Create();
            var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            var first = store.Run("1", "k", HashX, Gated(gate.Task));
            var duplicates = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => store.Run("1", "k", HashX, Gated(gate.Task)))));

            Assert.False(first.Result.IsCompleted);
            Assert.All(duplicates, call => Assert.False(call.Result.IsCompleted));
            gate.SetResult("shared");

            Assert.False(first.Replayed);
            Assert.All(duplicates, call => Assert.True(call.Replayed));
            Assert.Equal("shared", await first.Result);
            Assert.All(await Task.WhenAll(duplicates.Select(call => call.Result)), result => Assert.Equal("shared", result));
            Assert.Equal(1, _runs);
        }

        [Fact]
        public async Task Run_SameKeyOtherUser_RunsSeparately()
        {
            var store = Create();
            await store.Run("1", "k", HashX, Counting()).Result;

            var other = store.Run("2", "k", HashX, Counting());

            Assert.False(other.Replayed);
            Assert.Equal("result-2", await other.Result);
            Assert.Equal(2, store.Count);
        }

        [Fact]
        public async Task Run_DifferentBodyWhileInFlight_ThrowsAndKeepsTheEntry()
        {
            var store = Create();
            var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var first = store.Run("1", "k", HashX, Gated(gate.Task));

            var ex = Assert.Throws<IdempotencyKeyReusedException>(() => store.Run("1", "k", HashY, Counting()));

            Assert.Equal(IdempotencyKeyReusedException.ReusedKeyMessage, ex.Message);
            gate.SetResult("x");
            Assert.Equal("x", await first.Result);
            Assert.Equal("x", await store.Run("1", "k", HashX, Counting()).Result);
            Assert.Equal(1, _runs);
        }

        [Fact]
        public async Task Run_DifferentBodyAfterSuccess_ThrowsAndKeepsResult()
        {
            var store = Create();
            await store.Run("1", "k", HashX, Counting()).Result;

            Assert.Throws<IdempotencyKeyReusedException>(() => store.Run("1", "k", HashY, Counting()));

            var again = store.Run("1", "k", HashX, Counting());
            Assert.True(again.Replayed);
            Assert.Equal("result-1", await again.Result);
            Assert.Equal(1, _runs);
        }

        [Fact]
        public async Task Run_Failure_IsSharedWithWaitersAndNotStored()
        {
            var store = Create();
            var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var first = store.Run("1", "k", HashX, Gated(gate.Task));
            var waiter = store.Run("1", "k", HashX, Gated(gate.Task));
            var failure = new RecognitionFailedException(HttpStatusCode.GatewayTimeout, RecognitionFailedException.ServiceTimeoutMessage, "timeout");

            gate.SetException(failure);

            Assert.Same(failure, await Assert.ThrowsAsync<RecognitionFailedException>(() => first.Result));
            Assert.True(waiter.Replayed);
            Assert.Same(failure, await Assert.ThrowsAsync<RecognitionFailedException>(() => waiter.Result));
            Assert.Equal(1, _runs);
            Assert.Equal(0, store.Count);

            var next = store.Run("1", "k", HashX, Counting());
            Assert.False(next.Replayed);
            Assert.Equal("result-2", await next.Result);
        }

        [Fact]
        public async Task Run_SynchronousThrow_IsNotStored()
        {
            var store = Create();

            var call = store.Run("1", "k", HashX, () => throw new InvalidOperationException("boom"));

            Assert.False(call.Replayed);
            Assert.Equal("boom", (await Assert.ThrowsAsync<InvalidOperationException>(() => call.Result)).Message);
            Assert.Equal(0, store.Count);
            Assert.False(store.Run("1", "k", HashX, Counting()).Replayed);
        }

        [Fact]
        public async Task Run_WithinTtl_Replays()
        {
            var store = Create();
            await store.Run("1", "k", HashX, Counting()).Result;

            _now = T0 + Ttl - TimeSpan.FromSeconds(1);

            Assert.True(store.Run("1", "k", HashX, Counting()).Replayed);
            Assert.Equal(1, _runs);
        }

        [Fact]
        public async Task Run_AfterTtl_RunsAgain()
        {
            var store = Create();
            await store.Run("1", "k", HashX, Counting()).Result;

            _now = T0 + Ttl;
            var again = store.Run("1", "k", HashX, Counting());

            Assert.False(again.Replayed);
            Assert.Equal("result-2", await again.Result);
        }

        [Fact]
        public async Task Run_AfterTtl_AcceptsADifferentBody()
        {
            var store = Create();
            await store.Run("1", "k", HashX, Counting()).Result;

            _now = T0 + Ttl;

            Assert.False(store.Run("1", "k", HashY, Counting()).Replayed);
        }

        [Fact]
        public async Task Run_InFlightEntry_DoesNotExpire()
        {
            var store = Create();
            var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var first = store.Run("1", "k", HashX, Gated(gate.Task));

            _now = T0 + Ttl + Ttl;
            var waiter = store.Run("1", "k", HashX, Gated(gate.Task));
            gate.SetResult("late");

            Assert.True(waiter.Replayed);
            Assert.Equal("late", await waiter.Result);
            Assert.Equal("late", await first.Result);
            Assert.Equal(1, _runs);
        }

        [Fact]
        public async Task Run_OverCapacity_EvictsOldest()
        {
            var store = Create(maxEntries: 2);
            await store.Run("1", "k1", HashX, Counting()).Result;
            await store.Run("1", "k2", HashX, Counting()).Result;
            await store.Run("1", "k3", HashX, Counting()).Result;

            Assert.Equal(2, store.Count);
            Assert.True(store.Run("1", "k3", HashX, Counting()).Replayed);
            Assert.True(store.Run("1", "k2", HashX, Counting()).Replayed);
            Assert.False(store.Run("1", "k1", HashX, Counting()).Replayed);
            Assert.Equal(2, store.Count);
        }

        [Fact]
        public async Task Run_OverCapacity_DropsExpiredFirst()
        {
            var store = Create(maxEntries: 2);
            await store.Run("1", "k1", HashX, Counting()).Result;
            _now = T0 + TimeSpan.FromSeconds(60);
            await store.Run("1", "k2", HashX, Counting()).Result;

            // k1 has expired, k2 has not: adding k3 drops only k1.
            _now = T0 + Ttl;
            await store.Run("1", "k3", HashX, Counting()).Result;

            Assert.Equal(2, store.Count);
            Assert.True(store.Run("1", "k2", HashX, Counting()).Replayed);
            Assert.True(store.Run("1", "k3", HashX, Counting()).Replayed);
        }

        [Fact]
        public async Task Run_InFlightEntries_CountTowardTheLimit()
        {
            var store = Create(maxEntries: 1);
            var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var first = store.Run("1", "k1", HashX, Gated(gate.Task));

            var second = store.Run("1", "k2", HashX, Counting());
            Assert.Equal("result-2", await second.Result);

            // The evicted in-flight run still completes for the caller that started it, and is not stored again.
            gate.SetResult("first");
            Assert.Equal("first", await first.Result);
            Assert.Equal(1, store.Count);
            Assert.False(store.Run("1", "k1", HashX, Counting()).Replayed);
        }

        [Fact]
        public async Task Run_CallerStopsWaiting_DoesNotAffectOthers()
        {
            var store = Create();
            var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            // The first caller gives up after starting; nothing cancels the operation.
            using (var abandoned = new CancellationTokenSource())
            {
                var firstCall = store.Run("1", "k", HashX, Gated(gate.Task));
                var giveUp = Task.Delay(Timeout.Infinite, abandoned.Token);
                var abandonedWait = Task.WhenAny(firstCall.Result, giveUp);
                abandoned.Cancel();
                Assert.Same(giveUp, await abandonedWait);
                Assert.False(firstCall.Result.IsCompleted);
            }

            var waiter = store.Run("1", "k", HashX, Gated(gate.Task));
            gate.SetResult("done");

            Assert.Equal("done", await waiter.Result);
            Assert.Equal("done", await store.Run("1", "k", HashX, Counting()).Result);
            Assert.Equal(1, _runs);
        }

        [Fact]
        public void Constructor_RejectsNonPositiveLimits()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new IdempotencyStore<string>(TimeSpan.Zero, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new IdempotencyStore<string>(TimeSpan.FromSeconds(-1), 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new IdempotencyStore<string>(Ttl, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new IdempotencyStore<string>(Ttl, -1));
        }

        [Fact]
        public void HashBody_IsTheHexSha256OfTheUtf8String()
        {
            // SHA-256 of "abc".
            Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", IdempotencyStore<string>.HashBody("abc"));
            Assert.NotEqual(IdempotencyStore<string>.HashBody("SUQzAwAAAAAAAHFhLXNhbXBsZQ=="), IdempotencyStore<string>.HashBody("SUQzAwAAAAAAAHFhLXNhbXBsZTI="));
        }
    }
}
