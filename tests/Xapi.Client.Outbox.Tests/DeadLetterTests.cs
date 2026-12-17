using System.Net;
using Xapi.Client.Outbox.Tests.Fakes;
using static Xapi.Client.Outbox.Tests.Fakes.Samples;
using static Xapi.Client.Outbox.Tests.Stores.StoreContractTests;

namespace Xapi.Client.Outbox.Tests;

public class DeadLetterTests
{
    [Fact]
    public async Task Requeued_dead_letter_goes_to_the_end_of_the_queue_and_is_delivered()
    {
        var reject = true;
        var lrs = new FakeLrs { Reject = s => reject && Number(s) == 1 ? HttpStatusCode.BadRequest : null };
        await using var h = Harness.Create(lrs: lrs);
        var ids = await h.EnqueueAsync(1);
        await h.Outbox.FlushAsync(Ct);
        ids.AddRange(await h.EnqueueAsync(1, first: 2));

        reject = false;
        Assert.True(await h.Outbox.RequeueDeadLetterAsync(ids[0], Ct));
        var pending = await h.Store.GetPendingAsync(10, Ct);
        var result = await h.Outbox.FlushAsync(Ct);

        Assert.Equal([ids[1], ids[0]], pending.Select(e => e.StatementId));
        Assert.Equal(0, pending[1].Attempts);
        Assert.Equal(2, result.Delivered);
        Assert.Empty(await h.Outbox.GetDeadLettersAsync(Ct));
        Assert.False(await h.Outbox.RequeueDeadLetterAsync(ids[0], Ct));
    }

    [Fact]
    public async Task All_dead_letters_can_be_requeued_at_once()
    {
        var lrs = new FakeLrs { Reject = _ => HttpStatusCode.BadRequest };
        await using var h = Harness.Create(lrs: lrs);
        var ids = await h.EnqueueAsync(3);
        await h.Outbox.FlushAsync(Ct);

        var count = await h.Outbox.RequeueAllDeadLettersAsync(Ct);

        Assert.Equal(3, count);
        Assert.Equal(ids, (await h.Store.GetPendingAsync(10, Ct)).Select(e => e.StatementId));
    }

    [Fact]
    public async Task Requeue_into_a_full_queue_throws_and_keeps_the_dead_letter()
    {
        await using var h = Harness.Create(o => o.MaxQueueSize = 1);
        await h.Store.MoveToDeadLettersAsync(DeadLetter(1), Ct);
        await h.EnqueueAsync(1, first: 2);

        await Assert.ThrowsAsync<OutboxFullException>(() => h.Outbox.RequeueDeadLetterAsync(Id(1), Ct).AsTask());

        Assert.Equal((1, 1), (await h.Store.GetPendingCountAsync(Ct), await h.Store.GetDeadLetterCountAsync(Ct)));
        Assert.False(await h.Outbox.RequeueDeadLetterAsync(Id(9), Ct));
    }

    [Fact]
    public async Task Requeue_of_all_fills_the_queue_and_leaves_the_rest_as_dead_letters()
    {
        await using var h = Harness.Create(o => o.MaxQueueSize = 3);
        for (var i = 1; i <= 4; i++)
        {
            await h.Store.MoveToDeadLettersAsync(DeadLetter(i), Ct);
        }

        await h.EnqueueAsync(1, first: 5);

        Assert.Equal(2, await h.Outbox.RequeueAllDeadLettersAsync(Ct));
        Assert.Equal(3, await h.Store.GetPendingCountAsync(Ct));
        Assert.Equal([Id(3), Id(4)], (await h.Outbox.GetDeadLettersAsync(Ct)).Select(d => d.StatementId));
        Assert.Equal(0, await h.Outbox.RequeueAllDeadLettersAsync(Ct));
    }

    [Fact]
    public async Task Requeue_of_an_id_that_is_already_pending_needs_no_room()
    {
        await using var h = Harness.Create(o => o.MaxQueueSize = 2);
        for (var i = 1; i <= 2; i++)
        {
            await h.Store.MoveToDeadLettersAsync(DeadLetter(i), Ct);
            await h.Outbox.EnqueueAsync(Statement(i, Id(i)), Ct);
        }

        Assert.True(await h.Outbox.RequeueDeadLetterAsync(Id(1), Ct));
        Assert.Equal(1, await h.Outbox.RequeueAllDeadLettersAsync(Ct));

        Assert.Equal((2, 0), (await h.Store.GetPendingCountAsync(Ct), await h.Store.GetDeadLetterCountAsync(Ct)));
    }

    [Fact]
    public async Task Dead_letter_can_be_removed()
    {
        var lrs = new FakeLrs { Reject = _ => HttpStatusCode.BadRequest };
        await using var h = Harness.Create(lrs: lrs);
        var ids = await h.EnqueueAsync(1);
        await h.Outbox.FlushAsync(Ct);

        Assert.True(await h.Outbox.RemoveDeadLetterAsync(ids[0], Ct));
        Assert.False(await h.Outbox.RemoveDeadLetterAsync(ids[0], Ct));
        Assert.Equal(0, (await h.Outbox.GetStatusAsync(Ct)).DeadLetterCount);
    }
}
