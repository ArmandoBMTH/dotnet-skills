# Documenting problem responses in OpenAPI

.NET 10 generates OpenAPI 3.1 documents with `Microsoft.AspNetCore.OpenApi`
(`builder.Services.AddOpenApi()`, `app.MapOpenApi()`).

## What is documented automatically

| Endpoint return type or metadata | Documented response |
|---|---|
| `Results<Ok<T>, ValidationProblem, ...>` | 200 with `T`; 400 `application/problem+json` with `HttpValidationProblemDetails` |
| `ProblemHttpResult` in the union | Nothing: it has no fixed status |
| `.ProducesProblem(404)` | 404 `application/problem+json` with `ProblemDetails` |
| `.ProducesValidationProblem()` | 400 with `HttpValidationProblemDetails` (added by `WithValidation<T>()` of `dotnet-input-validation`) |
| MVC `[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]` | 404 with `ProblemDetails` |

## Declare every failure an endpoint can return

```csharp
orders.MapPost("/", CreateOrderAsync)
    .WithValidation<CreateOrderRequest>()
    .ProducesProblem(StatusCodes.Status409Conflict)
    .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
```

- Declare the statuses the endpoint itself produces (409, 422, 404). Cross-cutting ones (401,
  403, 429, 500) can be declared once for a route group, or described in the document's
  introduction.
- The generated `ProblemDetails` schema does not list your extension members or type URIs.
  Describe them in the operation description or with a document transformer
  (`AddOpenApi(options => options.AddDocumentTransformer(...))`) that links to the problem type
  pages.
- Keep the documentation and the catalog in sync by generating the problem type list from
  `ProblemTypeCatalog.Entries`.
