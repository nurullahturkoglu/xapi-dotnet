using System.Net;

namespace Xapi.Client;

/// <summary>
/// The client and the LRS did not agree on an xAPI version: the About request that negotiates it failed, or the LRS
/// answered 400 Bad Request because of the <c>X-Experience-API-Version</c> header.
/// </summary>
/// <remarks>
/// <para>
/// The request itself was not judged, so a Statement in it may be valid. <see cref="XapiHttpException.StatusCode"/>
/// is the status of the response that failed, and <see cref="XapiHttpException.IsTransient"/> says whether trying
/// again may help.
/// </para>
/// <para>
/// A negotiated version that the LRS rejects is forgotten, so the next call asks the About resource again. A version
/// set with <see cref="XapiClientOptions.Version"/> stays. An LRS that supports no version the client speaks is
/// reported with <see cref="NotSupportedException"/> instead.
/// </para>
/// </remarks>
public sealed class XapiVersionException : XapiHttpException
{
    /// <summary>Creates an exception with a generic message and no status code.</summary>
    public XapiVersionException()
        : this("The client and the LRS did not agree on an xAPI version.")
    {
    }

    /// <summary>Creates an exception with a message and no status code.</summary>
    /// <param name="message">The message.</param>
    public XapiVersionException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message, an inner exception and no status code.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public XapiVersionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception for an LRS response.</summary>
    /// <param name="message">The message.</param>
    /// <param name="statusCode">The response status code.</param>
    /// <param name="responseBody">The response body as text, if any.</param>
    /// <param name="retryAfter">The delay the LRS asked for in a <c>Retry-After</c> header, if any.</param>
    /// <param name="innerException">The inner exception, if any.</param>
    public XapiVersionException(string message, HttpStatusCode statusCode, string? responseBody = null, TimeSpan? retryAfter = null, Exception? innerException = null)
        : base(message, statusCode, responseBody, retryAfter, innerException)
    {
    }
}
