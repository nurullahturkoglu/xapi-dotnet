using System.Net;
using System.Net.Http.Headers;
using Xapi.Client.Outbox.Tests.Fakes;
using Xapi.Client.Outbox.Tests.Stores;
using static Xapi.Client.Outbox.Tests.Fakes.Samples;

namespace Xapi.Client.Outbox.Tests;

public class BackgroundTests
{
    [Fact]
    public async Task Loop_delivers_what_was_queued_before_it_started_and_what_is_enqueued_later()
    {
        await using var h = Harness.Create();
        var ids = await h.EnqueueAsync(2);
        using var stop = new CancellationTokenSource();

        var loop = h.Outbox.RunAsync(stop.Token);
        await Eventually(() => h.Lrs.StoredIds.Count == 2, "the queued Statements are delivered");
        ids.AddRange(await h.EnqueueAsync(1, first: 3));
        await Eventually(() => h.Lrs.StoredIds.Count == 3, "the new Statement is delivered");

        stop.Cancel();
        await loop;
        Assert.Equal(ids, h.Lrs.StoredIds);
    }

    [Fact]
    public async Task Loop_waits_for_the_retry_time_on_the_clock()
    {
        await using var h = Harness.Create();
        h.Outbox.Random = new FixedRandom(0.5);
        await h.EnqueueAsync(1);
        h.Lrs.Next(HttpStatusCode.ServiceUnavailable);

        var loop = h.Outbox.RunAsync(Ct);
        await Eventually(async () => (await h.Outbox.GetStatusAsync(Ct)).State == OutboxState.WaitingToRetry, "the first send fails");
        Assert.Equal(Harness.Start.AddSeconds(1.5), (await h.Outbox.GetStatusAsync(Ct)).RetryAt);

        h.Time.Advance(TimeSpan.FromSeconds(1.4));
        await Task.Delay(100, Ct);
        Assert.Single(h.Lrs.Requests);

        h.Time.Advance(TimeSpan.FromSeconds(0.1));
        await Eventually(() => h.Lrs.StoredIds.Count == 1, "the retry delivers");
        Assert.Equal(2, h.Lrs.Requests.Count);

        await h.Outbox.DisposeAsync();
        await loop;
    }

    [Fact]
    public async Task Paused_loop_does_not_retry_until_resumed()
    {
        await using var h = Harness.Create();
        await h.EnqueueAsync(1);
        h.Lrs.Next(HttpStatusCode.Forbidden);

        var loop = h.Outbox.RunAsync(Ct);
        await Eventually(async () => (await h.Outbox.GetStatusAsync(Ct)).State == OutboxState.Paused, "the outbox pauses");
        h.Time.Advance(TimeSpan.FromHours(1));
        await h.EnqueueAsync(1, first: 2);
        await Task.Delay(100, Ct);
        Assert.Single(h.Lrs.Requests);

        h.Outbox.Resume();
        await Eventually(() => h.Lrs.StoredIds.Count == 2, "the outbox delivers after Resume");

        await h.Outbox.DisposeAsync();
        await loop;
    }

    [Fact]
    public async Task Loop_survives_store_failures()
    {
        var store = new FailingStore();
        await using var h = Harness.Create(store: store);
        await h.EnqueueAsync(1);
        store.FailReads = true;

        var loop = h.Outbox.RunAsync(Ct);
        await Eventually(async () => (await h.Outbox.GetStatusAsync(Ct)).State == OutboxState.WaitingToRetry, "the store failure is reported");
        Assert.Contains("disk on fire", (await h.Outbox.GetStatusAsync(Ct)).LastError, StringComparison.Ordinal);

        store.FailReads = false;
        h.Time.Advance(TimeSpan.FromSeconds(2));
        await Eventually(() => h.Lrs.StoredIds.Count == 1, "the loop recovers");

        await h.Outbox.DisposeAsync();
        await loop;
    }

    [Fact]
    public async Task Second_loop_is_refused_and_cancellation_ends_the_loop_quietly()
    {
        await using var h = Harness.Create();
        using var stop = new CancellationTokenSource();

        var loop = h.Outbox.RunAsync(stop.Token);

        Assert.Throws<InvalidOperationException>(() => { _ = h.Outbox.RunAsync(Ct); });
        stop.Cancel();
        await loop;
        var again = h.Outbox.RunAsync(Ct);
        await h.Outbox.DisposeAsync();
        await again;
    }

    [Fact]
    public async Task Loop_waits_out_a_retry_after_longer_than_a_timer_can_run()
    {
        await using var h = Harness.Create();
        await h.EnqueueAsync(1);
        h.Lrs.Next((HttpStatusCode)429, configure: r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromDays(60)));

        var loop = h.Outbox.RunAsync(Ct);
        await Eventually(async () => (await h.Outbox.GetStatusAsync(Ct)).State == OutboxState.WaitingToRetry, "the first send fails");
        h.Time.Advance(TimeSpan.FromDays(59));
        await Task.Delay(100, Ct);

        Assert.False(loop.IsCompleted);
        Assert.Single(h.Lrs.Requests);

        h.Time.Advance(TimeSpan.FromDays(1));
        await Eventually(() => h.Lrs.StoredIds.Count == 1, "the retry delivers");
        await h.Outbox.DisposeAsync();
        await loop;
    }

    [Fact]
    public async Task Loop_goes_idle_when_the_last_statement_ran_out_of_attempts()
    {
        await using var h = Harness.Create(o => o.MaxAttempts = 1);
        await h.EnqueueAsync(1);
        h.Lrs.Next(HttpStatusCode.ServiceUnavailable);

        var loop = h.Outbox.RunAsync(Ct);
        await Eventually(async () => (await h.Outbox.GetStatusAsync(Ct)) is { State: OutboxState.WaitingToRetry, DeadLetterCount: 1 }, "the Statement is dead-lettered");

        // On another thread: the clock runs the loop inside Advance, which would never return if the loop spun
        var advance = Task.Run(() => h.Time.Advance(TimeSpan.FromMinutes(1)), Ct);
        await Eventually(async () => (await h.Outbox.GetStatusAsync(Ct)) is { State: OutboxState.Idle, RetryAt: null }, "the retry time has passed with nothing to send");
        await advance;
        await h.EnqueueAsync(1, first: 2);
        await Eventually(() => h.Lrs.StoredIds.Count == 1, "a new Statement is delivered");
        await h.Outbox.DisposeAsync();
        await loop;
    }

    [Fact]
    public async Task Loop_honours_a_retry_after_that_a_manual_flush_received_while_the_loop_waited_for_it()
    {
        await using var h = Harness.Create();
        await h.EnqueueAsync(1);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Lrs.BeforeHandle = _ => release.Task;
        h.Lrs.Next((HttpStatusCode)429, configure: r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromHours(1)));

        var flush = h.Outbox.FlushAsync(Ct);
        await Eventually(() => h.Lrs.Snapshot(() => h.Lrs.Requests.Count) == 1, "the manual flush is sending");
        var loop = h.Outbox.RunAsync(Ct);
        release.SetResult(true);
        await flush;
        await Task.Delay(200, Ct);

        Assert.Single(h.Lrs.Requests);
        await h.Outbox.DisposeAsync();
        await loop;
    }

    [Fact]
    public async Task Every_asynchronous_disposal_waits_for_the_loop()
    {
        await using var h = Harness.Create();
        await h.EnqueueAsync(1);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Lrs.BeforeHandle = _ => release.Task;
        var loop = h.Outbox.RunAsync(Ct);
        await Eventually(() => h.Lrs.Snapshot(() => h.Lrs.Requests.Count) == 1, "the loop is sending");

        h.Outbox.Dispose();
        var first = h.Outbox.DisposeAsync().AsTask();
        var second = h.Outbox.DisposeAsync().AsTask();

        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        release.SetResult(true);
        await Task.WhenAll(first, second, loop);
    }

    [Fact]
    public async Task Interrupted_requeue_of_all_dead_letters_still_wakes_the_loop()
    {
        using var cancellation = new CancellationTokenSource();
        var store = new FailingStore { AfterRequeue = cancellation.Cancel };
        await using var h = Harness.Create(store: store);
        await store.MoveToDeadLettersAsync(StoreContractTests.DeadLetter(1), Ct);
        await store.MoveToDeadLettersAsync(StoreContractTests.DeadLetter(2), Ct);
        var loop = h.Outbox.RunAsync(Ct);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.Outbox.RequeueAllDeadLettersAsync(cancellation.Token).AsTask());

        await Eventually(() => h.Lrs.StoredIds.Count == 1, "the Statement that was requeued is delivered");
        await h.Outbox.DisposeAsync();
        await loop;
    }

    private sealed class FailingStore : OutboxStore
    {
        private readonly InMemoryOutboxStore _inner = new();

        public volatile bool FailReads;

        public Action? AfterRequeue { get; init; }

        public override ValueTask<bool> AddAsync(OutboxEntry entry, CancellationToken cancellationToken) => _inner.AddAsync(entry, cancellationToken);

        public override ValueTask<IReadOnlyList<OutboxEntry>> GetPendingAsync(int maxCount, CancellationToken cancellationToken) =>
            FailReads ? throw new IOException("disk on fire") : _inner.GetPendingAsync(maxCount, cancellationToken);

        public override ValueTask<int> GetPendingCountAsync(CancellationToken cancellationToken) => _inner.GetPendingCountAsync(cancellationToken);

        public override ValueTask RemoveAsync(IReadOnlyCollection<Guid> statementIds, CancellationToken cancellationToken) => _inner.RemoveAsync(statementIds, cancellationToken);

        public override ValueTask RecordFailedAttemptAsync(IReadOnlyCollection<Guid> statementIds, string error, CancellationToken cancellationToken) =>
            _inner.RecordFailedAttemptAsync(statementIds, error, cancellationToken);

        public override ValueTask MoveToDeadLettersAsync(OutboxDeadLetter deadLetter, CancellationToken cancellationToken) => _inner.MoveToDeadLettersAsync(deadLetter, cancellationToken);

        public override ValueTask<IReadOnlyList<OutboxDeadLetter>> GetDeadLettersAsync(CancellationToken cancellationToken) => _inner.GetDeadLettersAsync(cancellationToken);

        public override ValueTask<int> GetDeadLetterCountAsync(CancellationToken cancellationToken) => _inner.GetDeadLetterCountAsync(cancellationToken);

        public override async ValueTask<bool> RequeueAsync(Guid statementId, CancellationToken cancellationToken)
        {
            var requeued = await _inner.RequeueAsync(statementId, cancellationToken);
            AfterRequeue?.Invoke();
            return requeued;
        }

        public override ValueTask<bool> RemoveDeadLetterAsync(Guid statementId, CancellationToken cancellationToken) => _inner.RemoveDeadLetterAsync(statementId, cancellationToken);
    }
}
