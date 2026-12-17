using Xapi.Client.Internal;

namespace Xapi.Client;

/// <summary>One Statement and the attachment data the LRS returned with it.</summary>
public sealed record StatementWithAttachments
{
    private readonly Statement _statement;
    private readonly XapiList<AttachmentPayload> _attachments;

    /// <summary>Creates the result.</summary>
    /// <param name="statement">The Statement.</param>
    /// <param name="attachments">The attachment data, possibly empty.</param>
    public StatementWithAttachments(Statement statement, XapiList<AttachmentPayload> attachments)
    {
        _statement = Guard.NotNull(statement);
        _attachments = Guard.NotNull(attachments);
    }

    /// <summary>The Statement.</summary>
    public Statement Statement
    {
        get => _statement;
        init => _statement = Guard.NotNull(value);
    }

    /// <summary>
    /// The attachment data, matched to the Statement's Attachment objects by <see cref="AttachmentPayload.Sha2"/>.
    /// Attachments whose data the LRS did not return, such as those with only a <c>fileUrl</c>, have none here.
    /// </summary>
    public XapiList<AttachmentPayload> Attachments
    {
        get => _attachments;
        init => _attachments = Guard.NotNull(value);
    }
}
