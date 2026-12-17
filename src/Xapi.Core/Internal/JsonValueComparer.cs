using System.Runtime.InteropServices;
using System.Text.Json;

namespace Xapi.Internal;

/// <summary>
/// Deep JSON value comparison: objects as unordered property sets, arrays in order, numbers by value.
/// Written by hand because JsonElement.DeepEquals cannot ignore case.
/// </summary>
internal static class JsonValueComparer
{
    public static bool DeepEquals(JsonElement left, JsonElement right, StringComparison stringComparison = StringComparison.Ordinal)
    {
        if (left.ValueKind != right.ValueKind)
        {
            return false;
        }

        switch (left.ValueKind)
        {
            case JsonValueKind.Object:
                return left.GetPropertyCount() == right.GetPropertyCount() &&
                       MembersEqual(Members(left), Members(right), stringComparison);
            case JsonValueKind.Array:
                if (left.GetArrayLength() != right.GetArrayLength())
                {
                    return false;
                }

                using (var l = left.EnumerateArray())
                using (var r = right.EnumerateArray())
                {
                    while (l.MoveNext() && r.MoveNext())
                    {
                        if (!DeepEquals(l.Current, r.Current, stringComparison))
                        {
                            return false;
                        }
                    }
                }

                return true;
            case JsonValueKind.String:
                return string.Equals(left.GetString(), right.GetString(), stringComparison);
            case JsonValueKind.Number:
                return NumberEquals(left, right);
            default:
                return true;
        }
    }

    public static int GetHashCode(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Object => Hash.Combine((int)element.ValueKind, element.EnumerateObject().Count()),
            JsonValueKind.Array => Hash.Combine((int)element.ValueKind, element.GetArrayLength()),
            _ => (int)element.ValueKind,
        };

    /// <summary>
    /// Whether two equally long lists of named values are the same in any order. Each value on the right matches one
    /// on the left, so names that repeat, or that differ only in an ignored case, are told apart by their values.
    /// </summary>
    public static bool MembersEqual(
        IEnumerable<KeyValuePair<string, JsonElement>> left,
        IEnumerable<KeyValuePair<string, JsonElement>> right,
        StringComparison stringComparison)
    {
        // For each name, a linked list through next of the right members not matched yet, in their order
        var candidates = right.ToArray();
        var next = new int[candidates.Length];
        var first = new Dictionary<string, int>(
            candidates.Length,
            stringComparison == StringComparison.Ordinal ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        for (var i = candidates.Length - 1; i >= 0; i--)
        {
            next[i] = first.TryGetValue(candidates[i].Key, out var following) ? following : -1;
            first[candidates[i].Key] = i;
        }

        foreach (var member in left)
        {
            if (!first.TryGetValue(member.Key, out var index))
            {
                return false;
            }

            var previous = -1;
            while (index >= 0 && !DeepEquals(member.Value, candidates[index].Value, stringComparison))
            {
                previous = index;
                index = next[index];
            }

            if (index < 0)
            {
                return false;
            }

            if (previous < 0)
            {
                first[member.Key] = next[index];
            }
            else
            {
                next[previous] = next[index];
            }
        }

        return true;
    }

    private static IEnumerable<KeyValuePair<string, JsonElement>> Members(JsonElement element) =>
        element.EnumerateObject().Select(p => new KeyValuePair<string, JsonElement>(p.Name, p.Value));

    private static bool NumberEquals(JsonElement left, JsonElement right)
    {
        var l = JsonMarshal.GetRawUtf8Value(left);
        var r = JsonMarshal.GetRawUtf8Value(right);
        return l.SequenceEqual(r) || (HasShortExponent(l) && HasShortExponent(r) && JsonElement.DeepEquals(left, right));
    }

    // JsonElement.DeepEquals compares numbers exactly, but throws or wraps around when an exponent does not fit an int
    private static bool HasShortExponent(ReadOnlySpan<byte> number)
    {
        var start = number.IndexOfAny((byte)'e', (byte)'E') + 1;
        if (start == 0)
        {
            return true;
        }

        while (start < number.Length && number[start] is (byte)'+' or (byte)'-' or (byte)'0')
        {
            start++;
        }

        return number.Length - start <= 9;
    }
}
