using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Xapi.Lrs.Tests.Infrastructure;

// Holds the first matching database command after Arm, before or after it has run, until Resume. Lets a test put
// another request between two steps of one.
internal sealed class CommandPause(Func<string, bool> matches, bool afterwards = false) : DbCommandInterceptor
{
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _resumed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _armed;

    public Task Reached => _reached.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

    public void Arm() => Volatile.Write(ref _armed, 1);

    public void Resume() => _resumed.TrySetResult();

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (!afterwards)
        {
            await HoldAsync(command);
        }

        return result;
    }

    public override async ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    {
        if (afterwards)
        {
            await HoldAsync(command);
        }

        return result;
    }

    private async Task HoldAsync(DbCommand command)
    {
        if (matches(command.CommandText) && Interlocked.CompareExchange(ref _armed, 0, 1) == 1)
        {
            _reached.TrySetResult();
            await _resumed.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
    }
}
