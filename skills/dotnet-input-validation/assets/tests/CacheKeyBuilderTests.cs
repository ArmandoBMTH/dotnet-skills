using MyApp.Validation.Caching;

namespace MyApp.Validation.Tests;

public sealed class CacheKeyBuilderTests
{
    [Fact]
    public void Build_IdentifierSegments_ReturnsVersionedKey()
    {
        Guid orderId = Guid.Parse("8f6b8c1e-1d2a-4b4e-9a53-1c5f7f0e2a10");

        string key = new CacheKeyBuilder("orders", version: 2).Append("tenant-a").Append(orderId).Build();

        Assert.Equal("orders:v2:tenant-a:8f6b8c1e1d2a4b4e9a531c5f7f0e2a10", key);
    }

    [Theory]
    [InlineData("tenant:b")]
    [InlineData("tenant b")]
    [InlineData("tenant\nb")]
    [InlineData("")]
    public void Append_SegmentWithSeparatorOrUnsafeCharacters_Throws(string segment)
    {
        CacheKeyBuilder builder = new("orders", version: 1);

        Assert.ThrowsAny<ArgumentException>(() => builder.Append(segment));
    }

    [Fact]
    public void AppendHashed_FreeText_ReturnsFixedLengthKeyWithoutTheText()
    {
        string key = new CacheKeyBuilder("search", version: 1).Append("tenant-a").AppendHashed("red shoes: size 42").Build();

        Assert.DoesNotContain("shoes", key, StringComparison.Ordinal);
        Assert.Equal("search:v1:tenant-a:".Length + 64, key.Length);
    }

    [Fact]
    public void Append_KeyLongerThanMaximum_Throws()
    {
        CacheKeyBuilder builder = new("orders", version: 1, maxLength: 32);

        Assert.Throws<ArgumentException>(() => builder.Append(new string('a', 30)));
    }

    [Fact]
    public void AppendHashed_LoneSurrogate_Throws()
    {
        CacheKeyBuilder builder = new("search", version: 1);

        Assert.ThrowsAny<ArgumentException>(() => builder.AppendHashed("x\uD800"));
    }

    [Fact]
    public void AppendKeyedHash_SameText_DiffersFromThePlainDigest()
    {
        byte[] key = new byte[32];
        key[0] = 1;

        string keyed = new CacheKeyBuilder("users", version: 1).AppendKeyedHash("user@example.com", key).Build();
        string plain = new CacheKeyBuilder("users", version: 1).AppendHashed("user@example.com").Build();

        Assert.NotEqual(plain, keyed);
        Assert.DoesNotContain("example", keyed, StringComparison.Ordinal);
    }

    [Fact]
    public void AppendKeyedHash_ShortKey_Throws()
    {
        CacheKeyBuilder builder = new("users", version: 1);

        Assert.Throws<ArgumentException>(() => builder.AppendKeyedHash("user@example.com", new byte[16]));
    }
}
