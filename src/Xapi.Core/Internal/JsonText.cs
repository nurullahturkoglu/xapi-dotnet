using System.Buffers.Text;
#if NET
using System.Text.Unicode;
#else
using System.Text;
#endif

namespace Xapi.Internal;

/// <summary>
/// Checks for text that System.Text.Json accepts as JSON but throws on when it is read as a string.
/// </summary>
internal static class JsonText
{
#if NET
    public static bool IsUtf8(ReadOnlySpan<byte> json) => Utf8.IsValid(json);
#else
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static bool IsUtf8(ReadOnlySpan<byte> json)
    {
        var ascii = true;
        foreach (var b in json)
        {
            ascii &= b < 0x80;
        }

        if (ascii)
        {
            return true;
        }

        try
        {
            StrictUtf8.GetCharCount(json.ToArray());
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
#endif

    /// <summary>Whether well-formed JSON text has a <c>\u</c> escape for one half of a surrogate pair without the other.</summary>
    public static bool HasUnpairedSurrogate(ReadOnlySpan<byte> json)
    {
        while (true)
        {
            var escape = json.IndexOf((byte)'\\');
            if (escape < 0)
            {
                return false;
            }

            json = json.Slice(escape);
            var unit = EscapedUnit(json);
            if (unit is < 0xD800 or > 0xDFFF)
            {
                json = json.Slice(2);
                continue;
            }

            if (unit >= 0xDC00 || EscapedUnit(json.Slice(6)) is < 0xDC00 or > 0xDFFF)
            {
                return true;
            }

            json = json.Slice(12);
        }
    }

    private static int EscapedUnit(ReadOnlySpan<byte> json) =>
        json.Length >= 6 && json[0] == '\\' && json[1] == 'u' && Utf8Parser.TryParse(json.Slice(2, 4), out int unit, out _, 'x')
            ? unit
            : -1;
}
