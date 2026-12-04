namespace MyApp.Testing.Web;

/// <summary>Attaches a <see cref="TestUser"/> to an <see cref="HttpClient"/>.</summary>
public static class TestUserHttpClientExtensions
{
    extension(HttpClient client)
    {
        /// <summary>Sends every request of this client as the given user.</summary>
        /// <param name="user">The user.</param>
        /// <returns>The same client.</returns>
        public HttpClient AsUser(TestUser user)
        {
            ArgumentNullException.ThrowIfNull(user);
            client.DefaultRequestHeaders.Remove(TestAuthHandler.UserHeader);
            client.DefaultRequestHeaders.Remove(TestAuthHandler.RolesHeader);
            client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, user.Id);
            if (user.Roles.Count > 0)
            {
                client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, string.Join(',', user.Roles));
            }

            return client;
        }
    }
}
