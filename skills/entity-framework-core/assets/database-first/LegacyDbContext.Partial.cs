using Microsoft.EntityFrameworkCore;

namespace MyApp.Legacy.Data;

/// <summary>
/// Represents a session with the legacy database.
/// </summary>
/// <remarks>
/// Holds the customizations of the scaffolded context. Scaffolding overwrites <c>LegacyDbContext.cs</c>
/// but never this hand-written partial file.
/// </remarks>
public partial class LegacyDbContext
{
    // Runs after the generated configuration: rules are added or overridden here, such as named query
    // filters or column lengths that the database does not declare (see references/database-first.md).
    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
    }
}
