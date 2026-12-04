using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyApp.Problems.Client;

namespace MyApp.Problems.Tests;

public sealed class ProblemResponseReaderTests
{
    [Fact]
    public async Task ReadProblemAsync_ValidProblem_ReturnsMembersAndCodes()
    {
        using HttpResponseMessage response = CreateResponse(
            HttpStatusCode.Conflict,
            """{"type":"https://partner.example/problems/duplicate","title":"Duplicate","status":409,"detail":"Number 42 exists.","instance":"/orders","errorCodes":["Order.DuplicateNumber"],"retryable":false}""");

        ProblemResponse? problem = await response.ReadProblemAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal(409, problem.Status);
        Assert.Equal("https://partner.example/problems/duplicate", problem.Type);
        Assert.Equal(["Order.DuplicateNumber"], problem.ErrorCodes);
        Assert.True(problem.Extensions.ContainsKey("retryable"));
    }

    [Fact]
    public async Task ReadProblemAsync_MembersWithWrongTypes_IgnoresThem()
    {
        using HttpResponseMessage response = CreateResponse(HttpStatusCode.BadRequest, """{"type":42,"title":["x"],"status":"500","errorCodes":"Order.X"}""");

        ProblemResponse? problem = await response.ReadProblemAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(problem);
        Assert.Equal("about:blank", problem.Type);
        Assert.Null(problem.Title);
        Assert.Equal(400, problem.Status);
        Assert.Empty(problem.ErrorCodes);
    }

    [Fact]
    public async Task ReadProblemAsync_RelativeType_ResolvesAgainstTheRequestUri()
    {
        using HttpResponseMessage response = CreateResponse(HttpStatusCode.NotFound, """{"type":"/problems/missing"}""");

        ProblemResponse? problem = await response.ReadProblemAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("https://partner.example/problems/missing", problem?.Type);
    }

    [Fact]
    public async Task ReadProblemAsync_BodyWithByteOrderMark_ReturnsProblem()
    {
        using HttpResponseMessage response = CreateResponse(HttpStatusCode.Conflict, "{}");
        response.Content = new ByteArrayContent([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("""{"title":"Duplicate"}""")]);
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/problem+json");

        ProblemResponse? problem = await response.ReadProblemAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("Duplicate", problem?.Title);
    }

    [Fact]
    public async Task ReadProblemAsync_DuplicateMembers_ReturnsNull()
    {
        using HttpResponseMessage response = CreateResponse(HttpStatusCode.Conflict, """{"type":"https://a.example/x","type":"https://b.example/y"}""");

        Assert.Null(await response.ReadProblemAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadProblemAsync_RelativeTypeWithoutRequestUri_KeepsTheReference()
    {
        using HttpResponseMessage response = CreateResponse(HttpStatusCode.NotFound, """{"type":"/problems/missing"}""");
        response.RequestMessage = null;

        ProblemResponse? problem = await response.ReadProblemAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("/problems/missing", problem?.Type);
    }

    [Fact]
    public async Task ReadProblemAsync_PlainJson_ReturnsNull()
    {
        using HttpResponseMessage response = CreateResponse(HttpStatusCode.BadRequest, """{"error":"bad"}""", "application/json");

        Assert.Null(await response.ReadProblemAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadProblemAsync_BodyLargerThanLimit_ReturnsNull()
    {
        string json = "{\"detail\":\"" + new string('a', 2_000) + "\"}";
        using HttpResponseMessage response = CreateResponse(HttpStatusCode.BadRequest, json);

        Assert.Null(await response.ReadProblemAsync(maxBytes: 1_024, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("[1,2,3]")]
    public async Task ReadProblemAsync_MalformedBody_ReturnsNull(string body)
    {
        using HttpResponseMessage response = CreateResponse(HttpStatusCode.BadRequest, body);

        Assert.Null(await response.ReadProblemAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    private static HttpResponseMessage CreateResponse(HttpStatusCode status, string json, string mediaType = "application/problem+json")
    {
        HttpResponseMessage response = new(status)
        {
            Content = new StringContent(json, Encoding.UTF8),
            RequestMessage = new HttpRequestMessage(HttpMethod.Post, "https://partner.example/api/orders"),
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return response;
    }
}
