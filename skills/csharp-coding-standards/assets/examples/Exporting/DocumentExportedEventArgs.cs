namespace MyApp.Sales.Exporting;

/// <summary>
/// Provides data for the <see cref="DocumentExporter{TRow}.Exported"/> event.
/// </summary>
/// <param name="rowCount">The number of rows written.</param>
public sealed class DocumentExportedEventArgs(int rowCount) : EventArgs
{
    /// <summary>
    /// Gets the number of rows written.
    /// </summary>
    public int RowCount { get; } = rowCount;
}
