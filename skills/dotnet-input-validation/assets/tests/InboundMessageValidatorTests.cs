using System.Text;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.Extensions.Time.Testing;
using MyApp.Results;
using MyApp.Validation.Messaging;

namespace MyApp.Validation.Tests;

public sealed class InboundMessageValidatorTests
{
    private static readonly DateTimeOffset s_now = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _timeProvider = new(s_now);
    private readonly MessageContract<OrderPlaced> _contract = new()
    {
        MessageType = "orders.order-placed",
        SupportedVersions = new HashSet<int> { 1 },
        MaxAge = TimeSpan.FromDays(1),
    };

    [Fact]
    public async Task ValidateAsync_ValidMessage_ReturnsPayload()
    {
        MessageEnvelope envelope = CreateEnvelope("""{"orderId":"8f6b8c1e-1d2a-4b4e-9a53-1c5f7f0e2a10","total":120.50}""");

        Result<OrderPlaced> result = await CreateValidator().ValidateAsync(envelope, _contract, new OrderPlacedValidator(), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(120.50m, result.Value.Total);
    }

    [Fact]
    public async Task ValidateAsync_UnknownMember_ReturnsMalformedWithoutContent()
    {
        MessageEnvelope envelope = CreateEnvelope("""{"orderId":"8f6b8c1e-1d2a-4b4e-9a53-1c5f7f0e2a10","total":1,"isAdmin":true}""");

        Result<OrderPlaced> result = await CreateValidator().ValidateAsync(envelope, _contract, null, TestContext.Current.CancellationToken);

        Error error = Assert.Single(result.Errors);
        Assert.Equal("Message.Malformed", error.Code);
        Assert.DoesNotContain("isAdmin", error.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidateAsync_MemberNameWithDifferentCase_ReturnsMalformed()
    {
        MessageEnvelope envelope = CreateEnvelope("""{"OrderId":"8f6b8c1e-1d2a-4b4e-9a53-1c5f7f0e2a10","total":1}""");

        Result<OrderPlaced> result = await CreateValidator().ValidateAsync(envelope, _contract, null, TestContext.Current.CancellationToken);

        Assert.Equal("Message.Malformed", Assert.Single(result.Errors).Code);
    }

    [Fact]
    public async Task ValidateAsync_StructuredJsonMediaType_ReturnsPayload()
    {
        MessageEnvelope envelope = CreateEnvelope("""{"orderId":"8f6b8c1e-1d2a-4b4e-9a53-1c5f7f0e2a10","total":1}""") with
        {
            ContentType = "application/cloudevents+json; charset=utf-8",
        };

        Result<OrderPlaced> result = await CreateValidator().ValidateAsync(envelope, _contract, null, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task ValidateAsync_NonUtf8Charset_ReturnsUnsupportedContentType()
    {
        MessageEnvelope envelope = CreateEnvelope("""{"orderId":"8f6b8c1e-1d2a-4b4e-9a53-1c5f7f0e2a10","total":1}""") with
        {
            ContentType = "application/json; charset=utf-16",
        };

        Result<OrderPlaced> result = await CreateValidator().ValidateAsync(envelope, _contract, null, TestContext.Current.CancellationToken);

        Assert.Equal("Message.UnsupportedContentType", Assert.Single(result.Errors).Code);
    }

    [Fact]
    public async Task ValidateAsync_BodyWithUtf8ByteOrderMark_ReturnsPayload()
    {
        byte[] json = Encoding.UTF8.GetBytes("""{"orderId":"8f6b8c1e-1d2a-4b4e-9a53-1c5f7f0e2a10","total":1}""");
        MessageEnvelope envelope = CreateEnvelope("{}") with { Body = (byte[])[0xEF, 0xBB, 0xBF, .. json] };

        Result<OrderPlaced> result = await CreateValidator().ValidateAsync(envelope, _contract, null, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task ValidateAsync_MaximumAgeAndSkew_DoNotOverflow()
    {
        MessageContract<OrderPlaced> contract = new()
        {
            MessageType = "orders.order-placed",
            SupportedVersions = new HashSet<int> { 1 },
            MaxAge = TimeSpan.MaxValue,
            MaxClockSkew = TimeSpan.MaxValue,
        };
        MessageEnvelope envelope = CreateEnvelope("""{"orderId":"8f6b8c1e-1d2a-4b4e-9a53-1c5f7f0e2a10","total":1}""");

        Result<OrderPlaced> result = await CreateValidator().ValidateAsync(envelope, contract, null, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void MessageContract_ZeroMaxBodyBytes_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MessageContract<OrderPlaced>
        {
            MessageType = "orders.order-placed",
            SupportedVersions = new HashSet<int> { 1 },
            MaxBodyBytes = 0,
        });
    }

    [Fact]
    public async Task ValidateAsync_NumberAsString_ReturnsMalformed()
    {
        MessageEnvelope envelope = CreateEnvelope("""{"orderId":"8f6b8c1e-1d2a-4b4e-9a53-1c5f7f0e2a10","total":"1"}""");

        Result<OrderPlaced> result = await CreateValidator().ValidateAsync(envelope, _contract, null, TestContext.Current.CancellationToken);

        Assert.Equal("Message.Malformed", Assert.Single(result.Errors).Code);
        Assert.Equal("total", result.Errors[0].Property);
    }

    [Fact]
    public async Task ValidateAsync_BadEnvelope_ReturnsEveryEnvelopeError()
    {
        MessageEnvelope envelope = new(
            MessageId: "",
            MessageType: "orders.order-canceled",
            SchemaVersion: 2,
            ContentType: "text/plain",
            SentAt: s_now.AddHours(1),
            Body: ReadOnlyMemory<byte>.Empty);

        Result<OrderPlaced> result = await CreateValidator().ValidateAsync(envelope, _contract, null, TestContext.Current.CancellationToken);

        Assert.Equal(
            ["Message.InvalidId", "Message.UnexpectedType", "Message.UnsupportedVersion", "Message.UnsupportedContentType", "Message.InvalidBodySize", "Message.SentInFuture"],
            result.Errors.Select(error => error.Code));
    }

    [Fact]
    public async Task ValidateAsync_MessageOlderThanMaxAge_ReturnsExpired()
    {
        MessageEnvelope envelope = CreateEnvelope("""{"orderId":"8f6b8c1e-1d2a-4b4e-9a53-1c5f7f0e2a10","total":1}""") with { SentAt = s_now.AddDays(-2) };

        Result<OrderPlaced> result = await CreateValidator().ValidateAsync(envelope, _contract, null, TestContext.Current.CancellationToken);

        Assert.Equal("Message.Expired", Assert.Single(result.Errors).Code);
    }

    [Fact]
    public async Task ValidateAsync_PayloadRuleFails_ReturnsSameCodeAsHttp()
    {
        MessageEnvelope envelope = CreateEnvelope("""{"orderId":"8f6b8c1e-1d2a-4b4e-9a53-1c5f7f0e2a10","total":-5}""");

        Result<OrderPlaced> result = await CreateValidator().ValidateAsync(envelope, _contract, new OrderPlacedValidator(), TestContext.Current.CancellationToken);

        Error error = Assert.Single(result.Errors);
        Assert.Equal("OrderPlaced.Total.GreaterThanOrEqual", error.Code);
        Assert.Equal("total", error.Property);
    }

    [Theory]
    [InlineData("""{"amount":5}""")]
    [InlineData("""{"amount":5,"$type":"card"}""")]
    [InlineData("""{"$type":"unknown","amount":5}""")]
    public async Task ValidateAsync_PolymorphicPayloadWithoutValidDiscriminator_ReturnsMalformed(string json)
    {
        MessageContract<PaymentReceived> contract = new()
        {
            MessageType = "orders.order-placed",
            SupportedVersions = new HashSet<int> { 1 },
        };

        Result<PaymentReceived> result = await CreateValidator().ValidateAsync(CreateEnvelope(json), contract, null, TestContext.Current.CancellationToken);

        Assert.Equal("Message.Malformed", Assert.Single(result.Errors).Code);
    }

    private static MessageEnvelope CreateEnvelope(string json) => new(
        MessageId: "msg-0001",
        MessageType: "orders.order-placed",
        SchemaVersion: 1,
        ContentType: "application/json; charset=utf-8",
        SentAt: s_now.AddSeconds(-30),
        Body: Encoding.UTF8.GetBytes(json));

    private InboundMessageValidator CreateValidator() => new(_timeProvider);

    private sealed record OrderPlaced(Guid OrderId, decimal Total);

    [JsonPolymorphic]
    [JsonDerivedType(typeof(CardPaymentReceived), "card")]
    private abstract record PaymentReceived(decimal Amount);

    private sealed record CardPaymentReceived(decimal Amount) : PaymentReceived(Amount);

    private sealed class OrderPlacedValidator : AbstractValidator<OrderPlaced>
    {
        public OrderPlacedValidator()
        {
            RuleFor(message => message.OrderId).NotEmpty();
            RuleFor(message => message.Total).GreaterThanOrEqualTo(0m);
        }
    }
}
