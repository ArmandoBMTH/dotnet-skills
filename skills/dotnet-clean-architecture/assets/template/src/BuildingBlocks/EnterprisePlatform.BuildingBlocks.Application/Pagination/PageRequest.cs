namespace EnterprisePlatform.BuildingBlocks.Application.Pagination;

/// <summary>
/// A page of a listing. The size is capped on the server (1 to <see cref="MaxPageSize"/>), as the
/// <c>dotnet-input-validation</c> skill requires.
/// </summary>
/// <param name="Page">The 1-based page number.</param>
/// <param name="PageSize">The number of items per page.</param>
public sealed record PageRequest(int Page = 1, int PageSize = PageRequest.DefaultPageSize)
{
    /// <summary>
    /// The page size when the client sends none.
    /// </summary>
    public const int DefaultPageSize = 20;

    /// <summary>
    /// The largest page size accepted.
    /// </summary>
    public const int MaxPageSize = 100;

    /// <summary>
    /// Gets the number of items to skip.
    /// </summary>
    public int Skip => (Page - 1) * PageSize;

    /// <summary>
    /// Validates the page and its size.
    /// </summary>
    /// <returns>Success, or the validation errors.</returns>
    public Result Validate() => ResultExtensions.Combine(
        Result.SuccessIf(Page >= 1, Error.Validation("Paging.Page", "The page must be 1 or greater.", "page")),
        Result.SuccessIf(
            PageSize is >= 1 and <= MaxPageSize,
            Error.Validation("Paging.PageSize", $"The page size must be between 1 and {MaxPageSize}.", "pageSize")));
}
