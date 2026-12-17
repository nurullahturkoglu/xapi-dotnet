namespace Xapi.Core.Tests.Values;

public class IriTests
{
    [Theory]
    [InlineData("http://example.com")]
    [InlineData("https://example.com/path?query=1#fragment")]
    [InlineData("urn:uuid:fd41c918-b88b-4b20-a0a5-a4c32391aaa0")]
    [InlineData("mailto:someone@example.com")]
    [InlineData("http://例え.テスト/パス")]
    [InlineData("http://[::1]:8080/x")]
    [InlineData("tag:example.com,2026:x%20y")]
    [InlineData("http://example.com/\U0001F600")]
    [InlineData("https://user:pa:ss@example.com:8443/x")]
    [InlineData("https://example.com:/x")]
    [InlineData("https://example.com:99999/x")]
    [InlineData("https://999.999.1.1/x")]
    [InlineData("https://ex%41mple.com?q=a@b:c")]
    [InlineData("file:///etc/hosts")]
    [InlineData("http://[::]")]
    [InlineData("http://[1:2:3:4:5:6:7:8]/")]
    [InlineData("http://[1:2:3:4:5:6:7::]/")]
    [InlineData("http://[2001:DB8::ffff:192.0.2.1]:80?q")]
    [InlineData("http://[1:2:3:4:5:6:192.0.2.1]#f")]
    [InlineData("http://user@[v7.a:b]:80/")]
    public void Accepts_absolute_iris(string value)
    {
        Assert.True(Iri.TryParse(value, out var iri));
        Assert.Equal(value, iri.Value);
        Assert.Equal(value, new Iri(value).ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("example.com")]
    [InlineData("/relative/path")]
    [InlineData("1http://example.com")]
    [InlineData("http:")]
    [InlineData("http://example.com/with space")]
    [InlineData("http://example.com/<tag>")]
    [InlineData("http://example.com/%zz")]
    [InlineData("http://example.com/#a#b")]
    [InlineData("http://example.com/[x]")]
    [InlineData("should fail")]
    [InlineData("https://example.org:abc/path")]
    [InlineData("https://example.org:80:81/path")]
    [InlineData("https://a@b@example.org/path")]
    [InlineData("https://[oops/path")]
    [InlineData("https://oops]/path")]
    [InlineData("https://[oops]/path")]
    [InlineData("https://[]/path")]
    [InlineData("https://[::1]x/path")]
    [InlineData("https://[::1]:8x/path")]
    [InlineData("https://x[::1]/path")]
    [InlineData("https://[::1@x]/path")]
    [InlineData("https://[[::1]]/path")]
    [InlineData("https://[:::]/path")]
    [InlineData("https://[1::2::3]/path")]
    [InlineData("https://[1:2:3:4:5:6:7]/path")]
    [InlineData("https://[1:2:3:4:5:6:7:8:9]/path")]
    [InlineData("https://[1:2:3:4::5:6:7:8]/path")]
    [InlineData("https://[12345::]/path")]
    [InlineData("https://[::192.0.2.256]/path")]
    [InlineData("https://[::192.0.2.01]/path")]
    [InlineData("https://[192.0.2.1::]/path")]
    [InlineData("https://[v.a]/path")]
    [InlineData("https://[v7.]/path")]
    public void Rejects_non_iris(string value)
    {
        Assert.False(Iri.TryParse(value, out _));
        Assert.Throws<FormatException>(() => new Iri(value));
    }

    [Fact]
    public void Equality_is_ordinal_and_nothing_is_normalized()
    {
        Assert.Equal(new Iri("http://example.com/a"), new Iri("http://example.com/a"));
        Assert.NotEqual(new Iri("http://Example.com/a"), new Iri("http://example.com/a"));
        Assert.Equal("http://www.example.com", Iri.FromUri(new Uri("http://www.example.com")).Value);
    }

    [Fact]
    public void Default_value_is_empty()
    {
        Assert.True(default(Iri).IsEmpty);
        Assert.Equal(string.Empty, default(Iri).Value);
        Assert.Throws<ArgumentException>(() => new Activity(default));
    }

    [Fact]
    public void FromUri_rejects_relative_uris() =>
        Assert.Throws<FormatException>(() => Iri.FromUri(new Uri("/x", UriKind.Relative)));
}
