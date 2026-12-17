using System.Net;
using System.Text.RegularExpressions;
using Xapi.Lrs.Statements;
using Xapi.Lrs.Tests.Infrastructure;
using static Xapi.Lrs.Tests.Infrastructure.QueryApi;
using static Xapi.Lrs.Tests.Infrastructure.StatementApi;

namespace Xapi.Lrs.Tests;

// X-Experience-API-Consistent-Through (IEEE 9274.1.1, 4.1.6.1): a client that continues with since set to the
// header must not miss a statement that was not visible yet. Stored times have whole milliseconds and since is
// exclusive, so the header has to lie before the millisecond of any such statement.
public partial class ConsistentThroughTests(LrsHosts hosts)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [MemberData(nameof(TestDatabases.All), MemberType = typeof(TestDatabases))]
    public async Task A_statement_being_written_is_found_by_since_the_header(TestDatabase database)
    {
        var pause = new CommandPause(sql => InsertStatement().IsMatch(sql));
        var app = await hosts.CreateAsync(database, services => Interception.Add(services, pause));
        var client = app.Client();
        await client.PutAllAsync(Statement());
        var id = Guid.NewGuid();

        pause.Arm();
        var put = client.PutStatementAsync(id, Statement(id));
        await pause.Reached;
        string through;
        using (var during = await client.GetStatementAsync(id))
        {
            Assert.Equal(HttpStatusCode.NotFound, during.StatusCode);
            through = Header(during, "X-Experience-API-Consistent-Through")!;
        }

        pause.Resume();
        using (var response = await put)
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal([id], Ids(await client.QueryAsync(Query(("since", through)))));
    }

    [Fact]
    public void The_header_lies_before_the_millisecond_a_write_started_in()
    {
        var time = new ManualTime(Now.AddTicks(7_777));
        var tracker = new StatementWriteTracker(time);

        using (tracker.Begin())
        {
            time.Now = Now.AddSeconds(5);
            Assert.True(tracker.ConsistentThrough() < Now);
        }

        Assert.InRange(tracker.ConsistentThrough(), Now.AddSeconds(4), Now.AddSeconds(5).AddTicks(-1));
    }

    [Fact]
    public void The_header_lies_before_the_millisecond_a_write_can_still_start_in()
    {
        var tracker = new StatementWriteTracker(new ManualTime(Now.AddTicks(7_777)));

        Assert.True(tracker.ConsistentThrough() < Now);
    }

    [Fact]
    public async Task A_write_that_has_read_the_clock_already_holds_the_header_back()
    {
        var time = new ManualTime(Now);
        var tracker = new StatementWriteTracker(time);
        Task<DateTimeOffset>? header = null;
        time.FirstRead = () =>
        {
            time.Now = Now.AddSeconds(5);
            header = Task.Run(tracker.ConsistentThrough);
            header.Wait(TimeSpan.FromMilliseconds(200));
        };

        using (tracker.Begin())
        {
            Assert.True(await header! < Now);
        }
    }

    [GeneratedRegex("INSERT INTO \"?xapi_statement\"? ")]
    private static partial Regex InsertStatement();

    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public Action? FirstRead { get; set; }

        public override DateTimeOffset GetUtcNow()
        {
            var value = Now;
            var first = FirstRead;
            FirstRead = null;
            first?.Invoke();
            return value;
        }
    }
}
