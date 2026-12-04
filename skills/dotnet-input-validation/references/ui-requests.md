# Validating UI input

## Contents
- [Rules that apply to every UI](#rules-that-apply-to-every-ui)
- [Sharing rules between client and server](#sharing-rules-between-client-and-server)
- [Blazor](#blazor)
- [MVC and Razor Pages](#mvc-and-razor-pages)
- [MVVM: WPF, WinUI, .NET MAUI and Avalonia](#mvvm-wpf-winui-net-maui-and-avalonia)
- [JavaScript front ends](#javascript-front-ends)
- [Showing server errors next to the fields](#showing-server-errors-next-to-the-fields)

## Rules that apply to every UI

1. **The client validates for the user; the server validates for the system.** Anything checked
   in a browser, a WebAssembly app or a desktop app can be bypassed. The server runs the same
   rules again, plus the state rules only it can evaluate.
2. **Same rules, one source.** Write the shape rules once and run them on both sides (shared
   validators), or generate client rules from the server contract (OpenAPI). Never maintain two
   hand-written copies.
3. **Validate while the user types, but do not block typing.** Validate a field when it loses
   focus or changes, validate the whole form on submit, and show every message at once.
4. **Show server errors in the same place as client errors.** Map the `ValidationProblemDetails`
   of a 400 response to the fields by property path ([below](#showing-server-errors-next-to-the-fields)).
5. **No secrets or authorization decisions in client rules.** "The discount may not exceed 10%
   for this role" is a server rule; the client may only hint.
6. **Avoid double submits** with a disabled button while the request runs and an
   `Idempotency-Key` header for operations that create or charge.
7. **Rich text** from an editor is sanitized on the server with `HtmlSanitizer` (MIT) and encoded
   when rendered; client-side sanitizing is not a control.

## Sharing rules between client and server

| Client | How to share | Constraint |
|---|---|---|
| Blazor (Server, WebAssembly, Auto) | A shared class library with the request DTOs and their validators | The library must not reference server-only packages (EF Core, ASP.NET Core server APIs) |
| .NET MAUI, WPF, WinUI, Avalonia | The same shared library | Same |
| MVC / Razor Pages | Same project; client-side rules are generated from DataAnnotations | Only DataAnnotations produce client-side rules |
| JavaScript / TypeScript SPA | The OpenAPI document (`Microsoft.AspNetCore.OpenApi`) exposes required members, lengths, ranges and patterns | Check the generated schema; complex rules stay server-only |

```text
MyApp.Contracts            ← request DTOs, FluentValidation validators, error codes (no server dependencies)
MyApp.Api                  ← endpoints, handlers, state rules, database constraints
MyApp.Web.Client           ← Blazor WebAssembly or MAUI app; references MyApp.Contracts
```

Validators in the shared library must be **synchronous** and must not query data: Blazor form
validation events are synchronous, and the client cannot reach the database anyway.

## Blazor

### DataAnnotations (built in)

```razor
<EditForm Model="Model" OnValidSubmit="SaveAsync" FormName="customer">
    <DataAnnotationsValidator />
    <ValidationSummary />
    <InputText @bind-Value="Model.Name" />
    <ValidationMessage For="() => Model.Name" />
    <button type="submit" disabled="@_saving">Save</button>
</EditForm>
```

- Without extra setup, `DataAnnotationsValidator` validates only the **top-level** properties of the
  model; nested objects and collection items are skipped.
- .NET 10 validates them when `builder.Services.AddValidation()` is registered **and** the root form
  model is marked `[ValidatableType]`: a form model is not a Minimal API parameter, so the source
  generator does not discover it otherwise (verified on .NET 10). Declare the model types in `.cs`
  files, because the generator cannot see types declared inside `.razor` components.
- `[ValidatableType]` is experimental in .NET 10 (ASP0029): suppress the diagnostic only in the
  project that holds the form models, and expect the API to change. Without accepting that, use
  the FluentValidation component below for nested forms.

### FluentValidation

Use the `FluentValidationValidator` component of `assets/code/Blazor` instead of
`DataAnnotationsValidator`. It resolves `IValidator<TModel>` from the services (or takes it as a
parameter), validates the whole model on submit and one field on change, and resolves nested
paths such as `Addresses[1].Street` to the object that owns the field.

```razor
<EditForm EditContext="_editContext" OnValidSubmit="SaveAsync" FormName="customer">
    <FluentValidationValidator />
    <ValidationSummary />
    ...
</EditForm>

@code {
    private EditContext _editContext = null!;
    private ValidationMessageStore _serverErrors = null!;

    [SupplyParameterFromForm]
    private CustomerForm? Model { get; set; }

    protected override void OnInitialized()
    {
        // The documented pattern: the form binding may assign the property, so create it only when it is null.
        Model ??= new();
        _editContext = new EditContext(Model);
        _serverErrors = new ValidationMessageStore(_editContext);

        // Server errors disappear when the user edits the form again or submits it again; otherwise they would
        // keep the form invalid and block OnValidSubmit.
        _editContext.OnFieldChanged += (_, _) => _serverErrors.Clear();
        _editContext.OnValidationRequested += (_, _) => _serverErrors.Clear();
    }
}
```

`builder.Services.AddValidatorsFromAssemblyContaining<CustomerFormValidator>()` registers the
validators as scoped; in Blazor Server the scope lives as long as the circuit, so validators must
be stateless.

Blazored.FluentValidation (MIT) offers a similar component, but its latest release targets up to
`net8.0`; the asset component has no dependency besides FluentValidation.

### Interactive and static rendering

- With **static server rendering** (forms posted without interactivity) the server validates on
  POST; the `EditForm` and validators above still run on the server.
- With **interactive WebAssembly** the validators run in the browser; the API validates again.
- With **interactive Server** the validators run on the server inside the circuit, but the API
  or handler that saves the data must still validate: the component is not the trust boundary
  when the same handler is reachable from another channel.

## MVC and Razor Pages

- DataAnnotations on the page model or view model produce server validation (`ModelState`) and,
  with `jquery-validation` and `jquery-validation-unobtrusive` (both MIT), client-side rules
  through the `data-val-*` attributes of the tag helpers.
- Always check `ModelState.IsValid` (Razor Pages) or rely on `[ApiController]`; re-display the
  form with the messages on failure.
- Bind only a dedicated input model with `[BindProperty]`, never the entity (over-posting).
- Cookie-authenticated forms need antiforgery tokens (`dotnet-owasp-security`).
- FluentValidation rules do not produce client-side rules here; validate explicitly in the
  handler and copy the errors into `ModelState`:

```csharp
public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
{
    Result<CustomerForm> validated = await _validator.ValidateToResultAsync(Input, cancellationToken: cancellationToken);
    if (validated.IsFailure)
    {
        foreach (Error error in validated.Errors)
        {
            // The key must match the tag helper name of the field: Input.Name, Input.Addresses[0].Street.
            ModelState.AddModelError($"{nameof(Input)}.{error.Property}", error.Description);
        }

        return Page();
    }

    ...
}
```

The adapter returns camel-case paths (`name`); the tag helpers generate `Input.Name`. `ModelState`
keys are case-insensitive, so the camel-case path matches.

## MVVM: WPF, WinUI, .NET MAUI and Avalonia

`ObservableValidator` from CommunityToolkit.Mvvm (MIT) implements `INotifyDataErrorInfo`, which
WPF, WinUI, .NET MAUI and Avalonia controls display:

```csharp
public sealed partial class CustomerViewModel : ObservableValidator
{
    [ObservableProperty]
    [NotifyDataErrorInfo]
    [Required]
    [MaxLength(DbFieldLengths.FullName)]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyDataErrorInfo]
    [CustomValidation(typeof(CustomerViewModel), nameof(ValidateEmail))]
    public partial string Email { get; set; } = string.Empty;

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        ValidateAllProperties();
        if (HasErrors)
        {
            return;
        }

        ...
    }

    public static ValidationResult? ValidateEmail(string email, ValidationContext context) =>
        InputFormats.IsEmail(email) ? ValidationResult.Success : new ValidationResult("Enter a valid email address.");
}
```

- `[NotifyDataErrorInfo]` validates the property every time it changes; `ValidateAllProperties()`
  validates everything before the command runs.
- Partial properties with `[ObservableProperty]` require C# 13 or later (C# 14 on .NET 10).
- To reuse a FluentValidation validator from the shared library, call it in the command and
  surface the failures through a view-model property bound to an error list, or implement
  `INotifyDataErrorInfo` with the failures grouped by property name.
- The app sends the request to the API, which validates again and returns 400 with the same codes.

## JavaScript front ends

- Generate client types and basic constraints from the OpenAPI document; treat them as hints.
- Map the `errors` of a 400 response to the form fields by property path; show the `errorCodes`
  only for diagnostics.
- Use `errorCodes` to translate messages on the client when the UI language differs from the
  server's.

## Showing server errors next to the fields

The server returns paths such as `lines[1].quantity` and `name`. In Blazor,
`EditContextValidation.ApplyServerErrors` places them on the right field, including nested and
collection paths, and sends unknown paths to the form-level summary:

```csharp
private async Task SaveAsync()
{
    HttpResponseMessage response = await Http.PostAsJsonAsync("api/customers", Model);
    if (response.StatusCode == HttpStatusCode.BadRequest)
    {
        ValidationErrors? problem = await response.Content.ReadFromJsonAsync<ValidationErrors>();
        EditContextValidation.ApplyServerErrors(_editContext, _serverErrors, problem?.Errors ?? new Dictionary<string, string[]>());
        return;
    }

    response.EnsureSuccessStatusCode();
}

private sealed record ValidationErrors(Dictionary<string, string[]> Errors);
```

State rules (an email already registered, a product discontinued) only exist on the server; this
is how they reach the user next to the field.
