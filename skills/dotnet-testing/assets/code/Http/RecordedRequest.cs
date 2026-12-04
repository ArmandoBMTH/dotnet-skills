namespace MyApp.Testing.Http;

/// <summary>An outbound request captured by <see cref="StubHttpMessageHandler"/>, with its body already read.</summary>
/// <param name="Method">HTTP method.</param>
/// <param name="RequestUri">Absolute request URI.</param>
/// <param name="Body">Request body as text, or <see langword="null"/> when there was none.</param>
public sealed record RecordedRequest(HttpMethod Method, Uri RequestUri, string? Body);
