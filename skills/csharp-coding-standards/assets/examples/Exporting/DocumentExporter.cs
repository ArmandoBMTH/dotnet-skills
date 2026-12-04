namespace MyApp.Sales.Exporting;

/// <summary>
/// Base class for exporters that write a sequence of rows to a stream.
/// </summary>
/// <typeparam name="TRow">The type of the exported rows.</typeparam>
public abstract class DocumentExporter<TRow>
{
    /// <summary>
    /// Occurs after a document has been written completely.
    /// </summary>
    public event EventHandler<DocumentExportedEventArgs>? Exported;

    /// <summary>
    /// Gets the media type of the generated document, for example <c>text/csv</c>.
    /// </summary>
    public abstract string ContentType { get; }

    /// <summary>
    /// Writes the rows to the destination stream.
    /// </summary>
    /// <param name="rows">The rows to export.</param>
    /// <param name="destination">The stream that receives the document; it is not closed.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when the document is written.</returns>
    public async Task ExportAsync(
        IEnumerable<TRow> rows,
        Stream destination,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(destination);

        await using StreamWriter writer = new(destination, leaveOpen: true);
        await WriteHeaderAsync(writer, cancellationToken);

        int rowCount = 0;
        foreach (TRow row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await WriteRowAsync(writer, row, cancellationToken);
            rowCount++;
        }

        await writer.FlushAsync(cancellationToken);
        OnExported(new DocumentExportedEventArgs(rowCount));
    }

    /// <summary>
    /// Writes the content that precedes the rows. The default implementation writes nothing.
    /// </summary>
    /// <param name="writer">The writer of the destination stream.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when the header is written.</returns>
    protected virtual Task WriteHeaderAsync(TextWriter writer, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    /// <summary>
    /// Writes a single row.
    /// </summary>
    /// <param name="writer">The writer of the destination stream.</param>
    /// <param name="row">The row to write.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when the row is written.</returns>
    protected abstract Task WriteRowAsync(TextWriter writer, TRow row, CancellationToken cancellationToken);

    /// <summary>
    /// Raises the <see cref="Exported"/> event.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnExported(DocumentExportedEventArgs e) => Exported?.Invoke(this, e);
}
