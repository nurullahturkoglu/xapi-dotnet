using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Xapi.Lrs.Storage;

namespace Xapi.Lrs.Hosting;

// Shared by MigrateOnStartup (XapiLrsStartup) and MigrateXapiLrsDatabaseAsync, so both apply the same migrations
// and log the same way.
internal sealed partial class XapiLrsMigrator(
    IDbContextFactory<XapiLrsDbContext> contextFactory,
    ILogger<XapiLrsMigrator> logger)
{
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (context.ConfigureAwait(false))
        {
            LogMigrating(logger);
            await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // Only the migrations this version has and the database does not: a database migrated by a newer version has none
    public async Task EnsureMigratedAsync(CancellationToken cancellationToken)
    {
        var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (context.ConfigureAwait(false))
        {
            var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).Count();
            if (pending > 0)
            {
                throw new InvalidOperationException($"The xAPI LRS database has {pending} migration(s) that are not applied. Apply them first with MigrateXapiLrsDatabaseAsync, or set MigrateOnStartup.");
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying xAPI LRS database migrations")]
    private static partial void LogMigrating(ILogger logger);
}
