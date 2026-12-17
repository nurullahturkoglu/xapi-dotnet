using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xapi.Lrs.Security;

namespace Xapi.Lrs.Hosting;

// Registered once by AddXapiLrs; MapXapiLrs checks for it.
internal sealed class XapiLrsMarker;

// Runs in StartingAsync, which completes before any hosted service (the web server included) starts, so no
// request reaches an unmigrated database or a credential list that has not been seeded yet.
internal sealed class XapiLrsStartup(
    XapiLrsMigrator migrator,
    CredentialStore credentials,
    IOptions<XapiLrsOptions> options) : IHostedLifecycleService
{
    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (settings.MigrateOnStartup)
        {
            await migrator.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await migrator.EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);
        }

        if (settings.AuthenticationScheme is null)
        {
            await credentials.SeedAsync(settings.Credentials, Iri.FromUri(settings.AuthorityHomePage), cancellationToken).ConfigureAwait(false);
        }
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
