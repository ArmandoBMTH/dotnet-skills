using Microsoft.Extensions.Options;

namespace MyApp.Identity.Tests;

public sealed class StartupValidationTests
{
    [Fact]
    public void AddAuth0Api_InvalidClaimsNamespace_FailsAtStartup()
    {
        using InvalidNamespaceApiFactory factory = new();

        // The host reports every failed ValidateOnStart check in one AggregateException.
        AggregateException exception = Assert.Throws<AggregateException>(() => factory.CreateClient());

        Assert.Contains(
            exception.InnerExceptions,
            inner => inner is OptionsValidationException && inner.Message.Contains("ClaimsNamespace", StringComparison.Ordinal));
    }
}
