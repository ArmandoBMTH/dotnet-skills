namespace EnterprisePlatform.BuildingBlocks.Application.Pagination;

/// <summary>
/// One page of a listing and the total, for clients that show page numbers.
/// </summary>
/// <typeparam name="T">The item type, a read model (never a domain entity).</typeparam>
/// <param name="Items">The items of the page.</param>
/// <param name="Page">The 1-based page number.</param>
/// <param name="PageSize">The requested page size.</param>
/// <param name="TotalCount">The number of items across every page.</param>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, long TotalCount);
