using Microsoft.EntityFrameworkCore;

namespace Xapi.Lrs.Storage;

// Runs a write again when it failed only because of a concurrent one. The write reads its rows again each time, so
// it must use a new context per call.
internal static class WriteRetry
{
    private const int MaxAttempts = 8;

    public static async Task<T> RunAsync<T>(XapiLrsDatabaseProvider provider, Func<Task<T>> write, Action<int, Exception> retrying, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await write().ConfigureAwait(false);
            }
            catch (Exception exception) when (attempt < MaxAttempts && (exception is DbUpdateConcurrencyException || provider.IsTransientWriteFailure(exception)))
            {
                retrying(attempt, exception);
                var delay = TimeSpan.FromMilliseconds((5 << attempt) + Random.Shared.Next(0, 10 << attempt));
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
