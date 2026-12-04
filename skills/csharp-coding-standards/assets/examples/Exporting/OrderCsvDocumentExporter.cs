using System.Globalization;
using MyApp.Sales.Application;

namespace MyApp.Sales.Exporting;

/// <summary>
/// Exports orders as comma-separated values (RFC 4180).
/// </summary>
public sealed class OrderCsvDocumentExporter : DocumentExporter<OrderDto>
{
    /// <inheritdoc/>
    public override string ContentType => "text/csv";

    /// <inheritdoc/>
    protected override Task WriteHeaderAsync(TextWriter writer, CancellationToken cancellationToken) =>
        writer.WriteLineAsync("Number,Status,Total".AsMemory(), cancellationToken);

    /// <inheritdoc/>
    protected override Task WriteRowAsync(TextWriter writer, OrderDto row, CancellationToken cancellationToken)
    {
        string line = string.Join(
            ',',
            Escape(row.Number),
            row.Status,
            row.Total.ToString(CultureInfo.InvariantCulture));

        return writer.WriteLineAsync(line.AsMemory(), cancellationToken);
    }

    // RFC 4180: a field that contains a comma, quote or line break is enclosed in quotes,
    // and embedded quotes are doubled.
    private static string Escape(string value) =>
        value.AsSpan().IndexOfAny(",\"\r\n") < 0
            ? value
            : $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
