using System.Text;
using System.Text.Json;
using Xapi.Json;
using static Xapi.Core.Tests.TestData.Json;

namespace Xapi.Core.Tests.Json;

public class ContextTests
{
    // The shape of a cmi5 contextTemplate: the publisher's activity and the session id, without a registration
    private const string Template = """
        {"contextActivities":{"grouping":[{"id":"http://example.com/courses/1"}]},
         "extensions":{"https://w3id.org/xapi/cmi5/context/extensions/sessionid":"458240298378231",
                       "http://example.com/lms":{"attempt":1.50,"tags":["a",null]}}}
        """;

    private const string FullV2 = """
        {"registration":"ec531277-b57b-4c15-8d91-d292c5b2b8f7",
         "instructor":{"objectType":"Agent","mbox":"mailto:teacher@example.com"},
         "contextAgents":[{"objectType":"contextAgent","agent":{"objectType":"Agent","mbox":"mailto:b@example.com"}}],
         "revision":"r1","platform":"Example LMS","language":"en-US"}
        """;

    public static TheoryData<string, XapiReadMode> VersionsAndModes => new()
    {
        { "1.0.3", XapiReadMode.Strict },
        { "1.0.3", XapiReadMode.Lenient },
        { "2.0.0", XapiReadMode.Strict },
        { "2.0.0", XapiReadMode.Lenient },
    };

    private static XapiVersion Version(string header) => XapiVersion.TryParseHeader(header, out var version) ? version : throw new ArgumentException(header);

    [Theory]
    [MemberData(nameof(VersionsAndModes))]
    public void A_cmi5_context_template_round_trips(string header, XapiReadMode mode)
    {
        var version = Version(header);
        var context = XapiJson.ParseContext(Template, version, mode).GetValueOrThrow();
        Assert.Null(context.Registration);
        var written = XapiJson.SerializeContext(context, version);
        Assert.Equal(Compact(Template), written);
        Assert.Equal(context, XapiJson.ParseContext(written, version, mode).GetValueOrThrow());
    }

    [Theory]
    [MemberData(nameof(VersionsAndModes))]
    public void No_property_of_a_context_is_required(string header, XapiReadMode mode)
    {
        Assert.Equal(new Context(), XapiJson.ParseContext("{}", Version(header), mode).GetValueOrThrow());
        Assert.Equal("{}", XapiJson.SerializeContext(new Context(), Version(header)));
    }

    [Fact]
    public void Revision_and_platform_are_accepted_without_knowing_the_object()
    {
        var context = XapiJson.ParseContext(FullV2, XapiVersion.V2_0_0).GetValueOrThrow();
        Assert.Equal("r1", context.Revision);
        Assert.Equal(Compact(FullV2), XapiJson.SerializeContext(context, XapiVersion.V2_0_0));
    }

    [Fact]
    public void All_overloads_read_the_same_context()
    {
        using var launchData = JsonDocument.Parse("{\"contextTemplate\":" + Template + ",\"launchMode\":\"Normal\"}");
        var fromElement = XapiJson.ParseContext(launchData.RootElement.GetProperty("contextTemplate"), XapiVersion.V1_0_3).GetValueOrThrow();
        Assert.Equal(XapiJson.ParseContext(Template, XapiVersion.V1_0_3).GetValueOrThrow(), fromElement);
        Assert.Equal(XapiJson.ParseContext(Encoding.UTF8.GetBytes(Template), XapiVersion.V1_0_3).GetValueOrThrow(), fromElement);
    }

    [Fact]
    public void Context_agents_need_xapi_2_0()
    {
        AssertSingleError(XapiJson.ParseContext(FullV2, XapiVersion.V1_0_3), XapiErrorCodes.PropertyVersion, "$.contextAgents");
        var context = XapiJson.ParseContext(FullV2, XapiVersion.V1_0_3, XapiReadMode.Lenient).GetValueOrThrow();
        Assert.Throws<InvalidOperationException>(() => XapiJson.SerializeContext(context, XapiVersion.V1_0_3));
    }

    [Fact]
    public void Only_strict_mode_rejects_unknown_properties_and_invalid_values()
    {
        const string Unknown = """{"sessionId":"1"}""";
        AssertSingleError(XapiJson.ParseContext(Unknown, XapiVersion.V2_0_0), XapiErrorCodes.PropertyUnknown, "$.sessionId");
        Assert.True(XapiJson.ParseContext(Unknown, XapiVersion.V2_0_0, XapiReadMode.Lenient).IsSuccess);

        const string BadInstructor = """{"instructor":{"mbox":"teacher@example.com"}}""";
        AssertSingleError(XapiJson.ParseContext(BadInstructor, XapiVersion.V2_0_0), XapiErrorCodes.Mbox, "$.instructor.mbox");
        Assert.True(XapiJson.ParseContext(BadInstructor, XapiVersion.V2_0_0, XapiReadMode.Lenient).IsSuccess);
    }

    [Fact]
    public void A_context_must_be_an_object() =>
        AssertSingleError(XapiJson.ParseContext("[]", XapiVersion.V2_0_0), XapiErrorCodes.JsonType, "$");
}
