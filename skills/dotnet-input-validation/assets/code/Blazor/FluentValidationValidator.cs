using FluentValidation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace MyApp.Validation.Blazor;

/// <summary>
/// Validates the model of the enclosing <see cref="EditForm"/> with its FluentValidation validator, the same one the
/// server runs.
/// </summary>
/// <remarks>
/// Place it inside an <see cref="EditForm"/> instead of, not next to, <see cref="DataAnnotationsValidator"/>. The validator is
/// taken from the <see cref="Validator"/> parameter or resolved from the services as <c>IValidator&lt;TModel&gt;</c>.
/// Register form validators as scoped or transient: a Blazor Server circuit keeps a scope alive while it is connected.
/// </remarks>
public sealed class FluentValidationValidator : ComponentBase, IDisposable
{
    private EditContext? _editContext;
    private ValidationMessageStore? _store;
    private IValidator? _validator;

    /// <summary>
    /// Gets or sets the context of the enclosing form.
    /// </summary>
    [CascadingParameter]
    public EditContext? CurrentEditContext { get; set; }

    /// <summary>
    /// Gets or sets an explicit validator; when it is <see langword="null"/>, the validator of the model type is
    /// resolved from the services.
    /// </summary>
    [Parameter]
    public IValidator? Validator { get; set; }

    [Inject]
    private IServiceProvider Services { get; set; } = null!;

    /// <inheritdoc/>
    public void Dispose() => Detach();

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (CurrentEditContext is null)
        {
            throw new InvalidOperationException($"{nameof(FluentValidationValidator)} must be placed inside an EditForm.");
        }

        if (ReferenceEquals(CurrentEditContext, _editContext))
        {
            return;
        }

        Detach();
        _editContext = CurrentEditContext;
        _store = new ValidationMessageStore(_editContext);
        Type validatorType = typeof(IValidator<>).MakeGenericType(_editContext.Model.GetType());
        _validator = Validator
            ?? Services.GetService(validatorType) as IValidator
            ?? throw new InvalidOperationException($"No IValidator<{_editContext.Model.GetType().Name}> is registered for the form model.");
        _editContext.OnValidationRequested += HandleValidationRequested;
        _editContext.OnFieldChanged += HandleFieldChanged;
    }

    private void HandleValidationRequested(object? sender, ValidationRequestedEventArgs e)
    {
        if (_editContext is not null && _store is not null && _validator is not null)
        {
            EditContextValidation.ValidateModel(_editContext, _store, _validator);
        }
    }

    private void HandleFieldChanged(object? sender, FieldChangedEventArgs e)
    {
        if (_editContext is not null && _store is not null && _validator is not null)
        {
            EditContextValidation.ValidateField(_editContext, _store, _validator, e.FieldIdentifier);
        }
    }

    private void Detach()
    {
        if (_editContext is not null)
        {
            _editContext.OnValidationRequested -= HandleValidationRequested;
            _editContext.OnFieldChanged -= HandleFieldChanged;
            _store?.Clear();
        }

        _editContext = null;
        _store = null;
        _validator = null;
    }
}
