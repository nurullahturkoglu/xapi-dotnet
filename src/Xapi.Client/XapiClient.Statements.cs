using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Xapi.Client.Internal;
using Xapi.Json;
using Xapi.Validation;

namespace Xapi.Client;

public partial class XapiClient
{
    private const string StatementsResource = "statements";

    /// <summary>Stores one Statement: PUT with <c>statementId</c> when <see cref="Statement.Id"/> is set, POST otherwise.</summary>
    /// <param name="statement">The Statement.</param>
    /// <param name="attachments">
    /// Data for the Statement's Attachments that have no <c>fileUrl</c>. When there is any, the request is sent as
    /// <c>multipart/mixed</c>.
    /// </param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The Statement id: <see cref="Statement.Id"/>, or the id the LRS assigned.</returns>
    /// <exception cref="XapiValidationException">The Statement is invalid and <see cref="XapiClientOptions.ValidateBeforeSend"/> is on.</exception>
    /// <exception cref="XapiConflictException">The LRS has a different Statement with the same id.</exception>
    public virtual Task<Guid> SaveStatementAsync(Statement statement, IReadOnlyList<AttachmentPayload>? attachments = null, CancellationToken cancellationToken = default) =>
        SaveStatementCoreAsync(statement, attachments, cancellationToken);

    /// <summary>Stores a batch of Statements with one POST. The LRS stores all or none of them.</summary>
    /// <remarks>An empty batch returns an empty list without a request.</remarks>
    /// <param name="statements">The Statements.</param>
    /// <param name="attachments">Data for Attachments that have no <c>fileUrl</c>, in any of the Statements.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The Statement ids, in the order of <paramref name="statements"/>.</returns>
    /// <exception cref="XapiValidationException">A Statement is invalid, or two share an id, and <see cref="XapiClientOptions.ValidateBeforeSend"/> is on.</exception>
    /// <exception cref="XapiConflictException">The LRS has a different Statement with the id of one in the batch.</exception>
    public virtual async Task<IReadOnlyList<Guid>> SaveStatementsAsync(IReadOnlyList<Statement> statements, IReadOnlyList<AttachmentPayload>? attachments = null, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(statements);
        for (var i = 0; i < statements.Count; i++)
        {
            if (statements[i] is null)
            {
                throw new ArgumentException($"The Statement at index {i} is null.", nameof(statements));
            }
        }

        if (statements.Count == 0)
        {
            return [];
        }

        var version = await VersionAsync(cancellationToken).ConfigureAwait(false);
        if (_validateBeforeSend)
        {
            ThrowIfInvalid(statements, attachments, version, batch: true);
        }

        var content = CreateStatementsContent(Serialize(statements, version, batch: true), attachments);
        using var response = await SendAsync(HttpMethod.Post, StatementsResource, null, content, null, version, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        var ids = await ReadBatchIdsAsync(response, statements, cancellationToken).ConfigureAwait(false);
        _metrics.StatementsSent(statements.Count, version);
        return ids;
    }

    /// <summary>Fetches one Statement by id (<c>statementId</c>). Voided Statements are not returned.</summary>
    /// <param name="id">The Statement id.</param>
    /// <param name="format">How much of Agents, Activities and Verbs to return.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The Statement, or <see langword="null"/> when the LRS answers 404.</returns>
    public virtual Task<Statement?> GetStatementAsync(Guid id, StatementFormat format = StatementFormat.Exact, CancellationToken cancellationToken = default) =>
        GetSingleStatementAsync("statementId", id, format, cancellationToken);

    /// <summary>Fetches one Statement by id with its attachment data (<c>attachments=true</c>). Voided Statements are not returned.</summary>
    /// <param name="id">The Statement id.</param>
    /// <param name="format">How much of Agents, Activities and Verbs to return.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The Statement and its attachment data, or <see langword="null"/> when the LRS answers 404.</returns>
    public virtual Task<StatementWithAttachments?> GetStatementWithAttachmentsAsync(Guid id, StatementFormat format = StatementFormat.Exact, CancellationToken cancellationToken = default) =>
        GetSingleWithAttachmentsAsync("statementId", id, format, attachments: true, cancellationToken);

    /// <summary>Fetches one voided Statement by id (<c>voidedStatementId</c>).</summary>
    /// <param name="id">The id of the voided Statement (not of the voiding one).</param>
    /// <param name="format">How much of Agents, Activities and Verbs to return.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The Statement, or <see langword="null"/> when the LRS answers 404.</returns>
    public virtual Task<Statement?> GetVoidedStatementAsync(Guid id, StatementFormat format = StatementFormat.Exact, CancellationToken cancellationToken = default) =>
        GetSingleStatementAsync("voidedStatementId", id, format, cancellationToken);

    /// <summary>Fetches one voided Statement by id with its attachment data (<c>attachments=true</c>).</summary>
    /// <param name="id">The id of the voided Statement (not of the voiding one).</param>
    /// <param name="format">How much of Agents, Activities and Verbs to return.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The Statement and its attachment data, or <see langword="null"/> when the LRS answers 404.</returns>
    public virtual Task<StatementWithAttachments?> GetVoidedStatementWithAttachmentsAsync(Guid id, StatementFormat format = StatementFormat.Exact, CancellationToken cancellationToken = default) =>
        GetSingleWithAttachmentsAsync("voidedStatementId", id, format, attachments: true, cancellationToken);

    /// <summary>Fetches the first page of a Statement query.</summary>
    /// <param name="query">Filters and options.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The page; follow <see cref="StatementResult.More"/> with <see cref="GetMoreStatementsAsync"/>.</returns>
    public virtual Task<StatementResult> QueryStatementsAsync(StatementQuery query, CancellationToken cancellationToken = default) =>
        QueryStatementsCoreAsync(query, cancellationToken);

    /// <summary>Fetches the next page of a Statement query.</summary>
    /// <remarks>
    /// Only the path and query of <paramref name="more"/> are used; they are sent to the scheme, host and port of
    /// <see cref="XapiClientOptions.Endpoint"/>, so credentials never go to another host. A path without a leading
    /// slash is resolved against the endpoint.
    /// </remarks>
    /// <param name="more">The <see cref="StatementResult.More"/> of the previous page.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The page.</returns>
    public virtual Task<StatementResult> GetMoreStatementsAsync(Uri more, CancellationToken cancellationToken = default) =>
        GetMoreStatementsCoreAsync(more, cancellationToken);

    /// <summary>Runs a Statement query and follows <c>more</c> until the last page, one page request at a time.</summary>
    /// <remarks>Attachment data is not returned; use <see cref="QueryStatementsAsync"/> for that.</remarks>
    /// <param name="query">Filters and options.</param>
    /// <param name="cancellationToken">Cancels the enumeration.</param>
    /// <returns>Every matching Statement.</returns>
    public virtual IAsyncEnumerable<Statement> QueryAllStatementsAsync(StatementQuery query, CancellationToken cancellationToken = default) =>
        // The data would be dropped, so do not ask for it
        QueryAllCoreAsync(Guard.NotNull(query) with { Attachments = false }, cancellationToken);

    /// <summary>Voids a Statement by storing a Statement with the <c>voided</c> Verb and a StatementRef to it.</summary>
    /// <remarks>IEEE 9274.1.1, 4.2.5. The voided Statement is then only returned by <see cref="GetVoidedStatementAsync"/>.</remarks>
    /// <param name="statementId">The id of the Statement to void.</param>
    /// <param name="actor">Who voids it.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The id of the voiding Statement.</returns>
    public virtual Task<Guid> VoidStatementAsync(Guid statementId, Actor actor, CancellationToken cancellationToken = default) =>
        SaveStatementCoreAsync(new Statement(Guard.NotNull(actor), Verbs.Voided, new StatementRef(statementId)), null, cancellationToken);

    private async Task<Guid> SaveStatementCoreAsync(Statement statement, IReadOnlyList<AttachmentPayload>? attachments, CancellationToken cancellationToken)
    {
        Guard.NotNull(statement);
        var version = await VersionAsync(cancellationToken).ConfigureAwait(false);
        if (_validateBeforeSend)
        {
            ThrowIfInvalid([statement], attachments, version, batch: false);
        }

        var content = CreateStatementsContent(Serialize([statement], version, batch: false), attachments);
        if (statement.Id is { } id)
        {
            var query = new QueryBuilder().Add("statementId", id);
            using var putResponse = await SendAsync(HttpMethod.Put, StatementsResource, query, content, null, version, cancellationToken).ConfigureAwait(false);
            await EnsureSuccessAsync(putResponse, cancellationToken).ConfigureAwait(false);
            await EnsureAcknowledgedAsync(putResponse, cancellationToken).ConfigureAwait(false);
            _metrics.StatementsSent(1, version);
            return id;
        }

        using var response = await SendAsync(HttpMethod.Post, StatementsResource, null, content, null, version, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        var ids = await ReadIdsAsync(response, cancellationToken).ConfigureAwait(false);
        if (ids.Count != 1)
        {
            throw Unusable(response, null, $"returned {ids.Count} Statement ids for one Statement");
        }

        _metrics.StatementsSent(1, version);
        return ids[0];
    }

    private async Task<StatementResult> QueryStatementsCoreAsync(StatementQuery query, CancellationToken cancellationToken)
    {
        Guard.NotNull(query);
        if (query.Limit < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query), query.Limit, "StatementQuery.Limit must not be negative.");
        }

        var version = await VersionAsync(cancellationToken).ConfigureAwait(false);
        var parameters = new QueryBuilder()
            .Add("agent", query.Agent, version)
            .Add("verb", query.Verb)
            .Add("activity", query.Activity)
            .Add("registration", query.Registration)
            .AddFlag("related_activities", query.RelatedActivities)
            .AddFlag("related_agents", query.RelatedAgents)
            .Add("since", query.Since)
            .Add("until", query.Until)
            .Add("limit", query.Limit)
            .Add("format", query.Format)
            .AddFlag("attachments", query.Attachments)
            .AddFlag("ascending", query.Ascending);
        using var response = await SendAsync(HttpMethod.Get, StatementsResource, parameters, null, null, version, cancellationToken).ConfigureAwait(false);
        return await ReadStatementResultAsync(response, version, cancellationToken).ConfigureAwait(false);
    }

    private async Task<StatementResult> GetMoreStatementsCoreAsync(Uri more, CancellationToken cancellationToken)
    {
        var uri = ResolveMore(Guard.NotNull(more));
        var version = await VersionAsync(cancellationToken).ConfigureAwait(false);
        using var response = await SendAsync(HttpMethod.Get, uri, null, null, version, cancellationToken).ConfigureAwait(false);
        return await ReadStatementResultAsync(response, version, cancellationToken).ConfigureAwait(false);
    }

    // Separate from the public method so a null query throws at the call, not at the first MoveNextAsync
    private async IAsyncEnumerable<Statement> QueryAllCoreAsync(StatementQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var page = await QueryStatementsCoreAsync(query, cancellationToken).ConfigureAwait(false);
        while (true)
        {
            foreach (var statement in page.Statements)
            {
                yield return statement;
            }

            if (page.More is null)
            {
                yield break;
            }

            page = await GetMoreStatementsCoreAsync(page.More, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<Statement?> GetSingleStatementAsync(string parameter, Guid id, StatementFormat format, CancellationToken cancellationToken) =>
        (await GetSingleWithAttachmentsAsync(parameter, id, format, attachments: false, cancellationToken).ConfigureAwait(false))?.Statement;

    private async Task<StatementWithAttachments?> GetSingleWithAttachmentsAsync(string parameter, Guid id, StatementFormat format, bool attachments, CancellationToken cancellationToken)
    {
        var version = await VersionAsync(cancellationToken).ConfigureAwait(false);
        var query = new QueryBuilder().Add(parameter, id).Add("format", format).AddFlag("attachments", attachments);
        using var response = await SendAsync(HttpMethod.Get, StatementsResource, query, null, null, version, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        var (json, payloads) = await ReadStatementBodyAsync(response, cancellationToken).ConfigureAwait(false);
        var statement = ParsedOrThrow(XapiJson.ParseStatement(json, version, XapiReadMode.Lenient), response, json, "a Statement");
        if (statement.Id is not null && statement.Id != id)
        {
            throw Unusable(response, json, $"returned the Statement {statement.Id} for the id {id}");
        }

        EnsureReferenced(response, json, [statement], payloads);
        return new StatementWithAttachments(statement, payloads);
    }

    private Uri ResolveMore(Uri more)
    {
        // IEEE 9274.1.1: "more" is a relative IRL with the full path. Keeping the endpoint's origin means a
        // malicious or misconfigured LRS cannot send our credentials elsewhere, and works behind proxies that
        // return internal host names.
        var pathAndQuery = more.IsAbsoluteUri ? more.PathAndQuery : more.OriginalString;
        if (pathAndQuery.Length == 0)
        {
            throw new ArgumentException("The more IRL is empty.", nameof(more));
        }

        var origin = new Uri(_endpoint.GetLeftPart(UriPartial.Authority) + "/");
        var resolved = pathAndQuery[0] == '/' ? new Uri(origin, pathAndQuery) : new Uri(_endpoint, pathAndQuery);
        if (Uri.Compare(resolved, _endpoint, UriComponents.SchemeAndServer, UriFormat.UriEscaped, StringComparison.OrdinalIgnoreCase) != 0)
        {
            throw new ArgumentException($"The more IRL \"{more}\" does not stay on the LRS endpoint's host.", nameof(more));
        }

        return resolved;
    }

    private static ByteArrayContent CreateStatementsContent(byte[] json, IReadOnlyList<AttachmentPayload>? attachments)
    {
        if (attachments is null || attachments.Count == 0)
        {
            return CreateContent(json, JsonMediaType);
        }

        var boundary = MultipartMixed.NewBoundary();
        while (!MultipartMixed.IsSafeBoundary(boundary, json, attachments))
        {
            boundary = MultipartMixed.NewBoundary();
        }

        var content = new ByteArrayContent(MultipartMixed.Write(boundary, json, attachments));
        content.Headers.ContentType = new MediaTypeHeaderValue("multipart/mixed")
        {
            Parameters = { new NameValueHeaderValue("boundary", boundary) },
        };
        return content;
    }

    private static byte[] Serialize(IReadOnlyList<Statement> statements, XapiVersion version, bool batch)
    {
        try
        {
            return JsonBytes.From(batch ? XapiJson.SerializeStatements(statements, version) : XapiJson.SerializeStatement(statements[0], version));
        }
        catch (InvalidOperationException) when (VersionErrors() is { Count: > 0 } errors)
        {
            // Reached with ValidateBeforeSend off: the version has no JSON for the Statement, so it cannot be sent
            throw new XapiValidationException(errors);
        }

        List<XapiError> VersionErrors() => [.. Validate(statements, version, batch).Where(e => e.Code == XapiErrorCodes.ContextVersion)];
    }

    private static IReadOnlyList<XapiError> Validate(IReadOnlyList<Statement> statements, XapiVersion version, bool batch) =>
        batch ? StatementValidator.ValidateBatch(statements, version) : StatementValidator.Validate(statements[0], version);

    private static void ThrowIfInvalid(IReadOnlyList<Statement> statements, IReadOnlyList<AttachmentPayload>? attachments, XapiVersion version, bool batch)
    {
        var errors = new List<XapiError>(Validate(statements, version, batch));

        // IEEE 9274.1.1, 4.1.3: the LRS rejects Attachments that have neither a fileUrl nor a matching part
        var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < (attachments?.Count ?? 0); i++)
        {
            available.Add(attachments![i]?.Sha2 ?? throw new ArgumentException($"The attachment at index {i} is null.", nameof(attachments)));
        }

        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < statements.Count; i++)
        {
            var path = batch ? $"$[{i}]" : "$";
            CheckAttachments(statements[i].Attachments, path + ".attachments");
            if (statements[i].Object is SubStatement subStatement)
            {
                CheckAttachments(subStatement.Attachments, path + ".object.attachments");
            }
        }

        for (var i = 0; i < (attachments?.Count ?? 0); i++)
        {
            if (!referenced.Contains(attachments![i].Sha2))
            {
                errors.Add(new XapiError(
                    XapiErrorCodes.AttachmentPayloadUnreferenced,
                    $"attachments[{i}]",
                    $"No Attachment object has the SHA-2 {attachments[i].Sha2} of this attachment data."));
            }
        }

        if (errors.Count > 0)
        {
            throw new XapiValidationException(errors);
        }

        void CheckAttachments(XapiList<Attachment> list, string listPath)
        {
            for (var j = 0; j < list.Count; j++)
            {
                referenced.Add(list[j].Sha2);
                if (list[j].FileUrl is null && !available.Contains(list[j].Sha2))
                {
                    errors.Add(new XapiError(
                        XapiErrorCodes.AttachmentPayloadMissing,
                        $"{listPath}[{j}]",
                        $"The Attachment has no fileUrl and no attachment data with the SHA-2 {list[j].Sha2} was given."));
                }
            }
        }
    }

    /// <summary>Throws when a successful PUT response shows that something other than the LRS answered.</summary>
    /// <remarks>
    /// IEEE 9274.1.1, 4.1.6.1: the LRS answers 204. Some answer 200, so anything that cannot be a login page or a
    /// gateway's reply is accepted.
    /// </remarks>
    private static async Task EnsureAcknowledgedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await ReadBytesAsync(response, cancellationToken).ConfigureAwait(false);
        var problem = WasRedirectedToGet(response) ? "this is where a redirect of the PUT led, not its result"
            : response.StatusCode == HttpStatusCode.Accepted ? "202 does not say that the Statement was stored"
            : IsHtml(response, body) ? "the body is an HTML page"
            : null;
        if (problem is not null)
        {
            throw Unusable(response, body, problem);
        }
    }

    // After a 302 or 303, HttpClientHandler changes the method of the request message it was given
    private static bool WasRedirectedToGet(HttpResponseMessage response) => response.RequestMessage?.Method == HttpMethod.Get;

    // An empty body is not a page, whatever its Content-Type: some servers add text/html to every response
    private static bool IsHtml(HttpResponseMessage response, byte[] body) =>
        body.Length > 0
        && (ContentTypeOf(response)?.MediaType?.ToUpperInvariant() is "TEXT/HTML" or "APPLICATION/XHTML+XML"
            || Encoding.UTF8.GetString(body).TrimStart('\uFEFF', ' ', '\t', '\r', '\n').FirstOrDefault() == '<');

    private static async Task<IReadOnlyList<Guid>> ReadBatchIdsAsync(HttpResponseMessage response, IReadOnlyList<Statement> statements, CancellationToken cancellationToken)
    {
        var given = statements.Select(s => s.Id).ToList();
        var sent = given.TrueForAll(id => id is not null) ? given.ConvertAll(id => id!.Value) : null;
        if (sent is not null && response.StatusCode == HttpStatusCode.NoContent && !WasRedirectedToGet(response))
        {
            return sent;
        }

        var ids = await ReadIdsAsync(response, cancellationToken).ConfigureAwait(false);
        if (ids.Count == given.Count && !given.Where((id, i) => id is not null && id != ids[i]).Any())
        {
            return ids;
        }

        // Some LRSs (lrsql among them) leave out the ids of Statements they already had, for example when a
        // batch is sent again after a lost response. When every Statement carries its id, those ids are the answer.
        var returned = new HashSet<Guid>(ids);
        return sent is not null && returned.Count == ids.Count && returned.IsSubsetOf(sent)
            ? sent
            : throw Unusable(response, null, $"returned {ids.Count} Statement ids for {statements.Count} Statements, and they do not match");
    }

    private static async Task<IReadOnlyList<Guid>> ReadIdsAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var values = await ReadStringArrayAsync(response, cancellationToken).ConfigureAwait(false);
        var ids = new Guid[values.Count];
        for (var i = 0; i < values.Count; i++)
        {
            if (!Guid.TryParseExact(values[i], "D", out ids[i]))
            {
                throw Unusable(response, null, $"\"{values[i]}\" is not a Statement id");
            }
        }

        return ids;
    }

    private static async Task<StatementResult> ReadStatementResultAsync(HttpResponseMessage response, XapiVersion version, CancellationToken cancellationToken)
    {
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        var (json, attachments) = await ReadStatementBodyAsync(response, cancellationToken).ConfigureAwait(false);

        XapiList<Statement> statements;
        Uri? more = null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("statements", out var statementsElement)
                || statementsElement.ValueKind != JsonValueKind.Array)
            {
                throw Unusable(response, json, "the body is not a StatementResult object");
            }

            statements = ParsedOrThrow(XapiJson.ParseStatements(statementsElement, version, XapiReadMode.Lenient), response, json, "a StatementResult object");
            if (root.TryGetProperty("more", out var moreElement) && moreElement.ValueKind == JsonValueKind.String
                && moreElement.GetString() is { Length: > 0 } moreText)
            {
                more = Uri.TryCreate(moreText, UriKind.RelativeOrAbsolute, out var parsed)
                    ? parsed
                    : throw Unusable(response, json, $"its \"more\" value \"{moreText}\" is not an IRL");
            }
        }
        catch (JsonException exception)
        {
            throw Unusable(response, json, "the body is not JSON", exception);
        }

        EnsureReferenced(response, json, statements, attachments);
        return new StatementResult(statements, more)
        {
            ConsistentThrough = ReadConsistentThrough(response),
            Attachments = attachments,
        };
    }

    private static void EnsureReferenced(HttpResponseMessage response, byte[] json, IEnumerable<Statement> statements, XapiList<AttachmentPayload> payloads)
    {
        if (payloads.IsEmpty)
        {
            return;
        }

        var referenced = new HashSet<string>(
            statements.SelectMany(s => s.Object is SubStatement subStatement ? s.Attachments.Concat(subStatement.Attachments) : s.Attachments).Select(a => a.Sha2),
            StringComparer.OrdinalIgnoreCase);
        if (payloads.FirstOrDefault(p => !referenced.Contains(p.Sha2)) is { } stray)
        {
            throw Unusable(response, json, $"no Attachment of the returned Statements has the SHA-2 {stray.Sha2} of the attachment data in it");
        }
    }

    /// <summary>Returns the Statement JSON and, for a <c>multipart/mixed</c> response, the attachment parts.</summary>
    private static async Task<(byte[] Json, XapiList<AttachmentPayload> Attachments)> ReadStatementBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await ReadBytesAsync(response, cancellationToken).ConfigureAwait(false);
        var contentType = ContentTypeOf(response);
        if (!string.Equals(contentType?.MediaType, "multipart/mixed", StringComparison.OrdinalIgnoreCase))
        {
            return (body, XapiList<AttachmentPayload>.Empty);
        }

        var boundary = contentType!.Parameters
            .FirstOrDefault(p => string.Equals(p.Name, "boundary", StringComparison.OrdinalIgnoreCase))?.Value?.Trim('"');
        if (string.IsNullOrEmpty(boundary))
        {
            throw Unusable(response, body, "its multipart/mixed Content-Type has no boundary");
        }

        List<MultipartPart> parts;
        try
        {
            parts = MultipartMixed.Read(body, boundary!);
        }
        catch (FormatException exception)
        {
            throw Unusable(response, body, "its multipart/mixed body is malformed", exception);
        }

        if (parts.Count == 0)
        {
            throw Unusable(response, body, "its multipart/mixed body has no parts");
        }

        var payloads = new List<AttachmentPayload>(parts.Count - 1);
        foreach (var part in parts.Skip(1))
        {
            var computed = Sha256Hex.Compute(part.Body.Span);
            var declared = part.Header(MultipartMixed.HashHeader);
            if (declared is not null && !string.Equals(declared, computed, StringComparison.OrdinalIgnoreCase))
            {
                throw Unusable(response, body, $"the data of attachment {declared} has the SHA-2 {computed}");
            }

            payloads.Add(new AttachmentPayload(declared ?? computed, part.Header("Content-Type") ?? "application/octet-stream", part.Body));
        }

        return (parts[0].Body.ToArray(), XapiList.CreateRange(payloads));
    }
}
