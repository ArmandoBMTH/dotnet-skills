namespace EnterprisePlatform.Modules.ModuleTemplate;

/// <summary>
/// The settings of this module (<c>Modules:ModuleTemplate</c>).
/// </summary>
public sealed class ModuleTemplateModuleOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Modules:ModuleTemplate";

    /// <summary>
    /// Gets or sets the connection string this module uses. Modules share one database by default, each in its schema;
    /// pointing a module to its own database needs only this setting.
    /// </summary>
    public string ConnectionStringName { get; set; } = "Database";
}
