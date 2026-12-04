using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Components.Forms;

// Avoids ambiguity with System.ComponentModel.DataAnnotations.ValidationResult when both namespaces are imported.
using ValidationResult = FluentValidation.Results.ValidationResult;

namespace MyApp.Validation.Blazor;

/// <summary>
/// Copies validation messages into an <see cref="EditContext"/>, from a FluentValidation validator or from the
/// 400 response of the server.
/// </summary>
public static class EditContextValidation
{
    /// <summary>
    /// Validates the whole model and replaces every message of the store.
    /// </summary>
    /// <remarks>
    /// Blazor validation events are synchronous: validators used in forms must not contain asynchronous rules.
    /// </remarks>
    /// <param name="editContext">The context of the form.</param>
    /// <param name="store">The message store owned by the validator component.</param>
    /// <param name="validator">The validator of the model type.</param>
    public static void ValidateModel(EditContext editContext, ValidationMessageStore store, IValidator validator)
    {
        ArgumentNullException.ThrowIfNull(editContext);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(validator);
        ValidationResult result = validator.Validate(new ValidationContext<object>(editContext.Model));
        store.Clear();
        foreach (ValidationFailure failure in result.Errors)
        {
            store.Add(FieldPathResolver.Resolve(editContext.Model, failure.PropertyName), failure.ErrorMessage);
        }

        editContext.NotifyValidationStateChanged();
    }

    /// <summary>
    /// Validates the model and replaces only the messages of the field that changed.
    /// </summary>
    /// <param name="editContext">The context of the form.</param>
    /// <param name="store">The message store owned by the validator component.</param>
    /// <param name="validator">The validator of the model type.</param>
    /// <param name="field">The field that changed.</param>
    public static void ValidateField(EditContext editContext, ValidationMessageStore store, IValidator validator, FieldIdentifier field)
    {
        ArgumentNullException.ThrowIfNull(editContext);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(validator);
        ValidationResult result = validator.Validate(new ValidationContext<object>(editContext.Model));
        store.Clear(field);
        foreach (ValidationFailure failure in result.Errors)
        {
            if (FieldPathResolver.Resolve(editContext.Model, failure.PropertyName).Equals(field))
            {
                store.Add(field, failure.ErrorMessage);
            }
        }

        editContext.NotifyValidationStateChanged();
    }

    /// <summary>
    /// Shows the errors of a server <c>ValidationProblemDetails</c> response next to the matching fields.
    /// </summary>
    /// <remarks>
    /// The server stays the authority: rules that need data (uniqueness, existence, permissions) only run there,
    /// and this method shows their outcome in the same place as the client-side messages.
    /// </remarks>
    /// <param name="editContext">The context of the form.</param>
    /// <param name="store">A message store for server errors; clear it when the user edits the form again.</param>
    /// <param name="errors">The <c>errors</c> member of the response: messages by property path.</param>
    public static void ApplyServerErrors(
        EditContext editContext,
        ValidationMessageStore store,
        IReadOnlyDictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(editContext);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(errors);
        store.Clear();
        foreach (KeyValuePair<string, string[]> entry in errors)
        {
            store.Add(FieldPathResolver.Resolve(editContext.Model, entry.Key), entry.Value);
        }

        editContext.NotifyValidationStateChanged();
    }
}
