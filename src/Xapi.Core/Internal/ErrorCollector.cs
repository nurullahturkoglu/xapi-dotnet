namespace Xapi.Internal;

/// <summary>
/// Collects errors until their paths and messages reach a limit, so that small input with long names and many
/// problems cannot fill the memory with error text.
/// </summary>
internal sealed class ErrorCollector
{
    private const int MaxTextLength = 1024 * 1024;

    private readonly List<XapiError> _errors = [];
    private int _textLength;

    /// <summary>The number of errors added, including the ones left out.</summary>
    public int Count { get; private set; }

    /// <summary>The errors; the last one is <see cref="XapiErrorCodes.ErrorsTruncated"/> when others were left out.</summary>
    public IReadOnlyList<XapiError> Items => _errors;

    public void Add(string code, JsonPathRef path, string message)
    {
        Count++;
        if (_textLength < MaxTextLength)
        {
            var error = new XapiError(code, path.ToString(), message);
            _textLength += error.Path.Length + error.Message.Length;
            _errors.Add(error);
        }
        else if (_textLength != int.MaxValue)
        {
            _textLength = int.MaxValue;
            _errors.Add(new XapiError(XapiErrorCodes.ErrorsTruncated, JsonPath.Root, "There are more problems than can be listed; the rest are left out."));
        }
    }

    /// <summary>Adds the errors of another collector, which limited them already.</summary>
    public void AddRange(IReadOnlyList<XapiError> errors)
    {
        Count += errors.Count;
        _errors.AddRange(errors);
    }
}
