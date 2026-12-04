namespace MyApp.Testing.Web;

/// <summary>The identity a test request runs as, authenticated by <see cref="TestAuthHandler"/>.</summary>
/// <param name="Id">User identifier, emitted as the <c>sub</c> claim (also the identity's name).</param>
/// <param name="Roles">Roles, emitted as <c>roles</c> claims.</param>
public sealed record TestUser(string Id, IReadOnlyList<string> Roles)
{
    /// <summary>Creates a user with the given roles.</summary>
    /// <param name="id">User identifier.</param>
    /// <param name="roles">Roles of the user.</param>
    /// <returns>The user.</returns>
    public static TestUser Create(string id, params string[] roles) => new(id, roles);
}
