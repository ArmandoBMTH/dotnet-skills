using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using MyApp.Results;

// Avoids ambiguity with System.ComponentModel.DataAnnotations.ValidationResult when both namespaces are imported.
using ValidationResult = FluentValidation.Results.ValidationResult;

namespace MyApp.Validation;

/// <summary>
/// Converts FluentValidation output into the <see cref="Result"/> contract used by every boundary.
/// </summary>
/// <remarks>
/// Each failure becomes <see cref="Error.Validation(string, string, string?)"/> with:
/// <list type="bullet">
/// <item><description>the explicit code of the rule (<c>WithErrorCode</c>), or <c>&lt;prefix&gt;.&lt;path&gt;.&lt;rule&gt;</c>
/// when the rule kept its default code (for example <c>CreateOrderRequest.Lines.Quantity.GreaterThan</c>);</description></item>
/// <item><description>the message of the rule as the description;</description></item>
/// <item><description>the camel-case JSON path of the field as the property (for example <c>lines[0].quantity</c>).</description></item>
/// </list>
/// The attempted value is never copied into the error. FluentValidation's default codes are validator names, so a code
/// that ends in <c>Validator</c> is treated as a default one and replaced: explicit codes must not end in <c>Validator</c>.
/// </remarks>
public static class FluentValidationResultExtensions
{
    private const string DefaultCodeSuffix = "Validator";

    /// <summary>
    /// Converts a validation result into a <see cref="Result"/> that accumulates every failure.
    /// </summary>
    /// <param name="validationResult">The result produced by a FluentValidation validator.</param>
    /// <param name="codePrefix">The prefix of the generated codes, usually the name of the input type.</param>
    /// <returns>A success when there are no failures; otherwise a failure with one error per failure.</returns>
    public static Result ToResult(this ValidationResult validationResult, string codePrefix) => validationResult.ToResult(codePrefix, JsonNamingPolicy.CamelCase);

    /// <summary>
    /// Converts a validation result into a <see cref="Result"/>, writing property paths with the naming policy of the
    /// JSON contract.
    /// </summary>
    /// <param name="validationResult">The result produced by a FluentValidation validator.</param>
    /// <param name="codePrefix">The prefix of the generated codes, usually the name of the input type.</param>
    /// <param name="namingPolicy">The naming policy of the JSON contract; <see langword="null"/> keeps the CLR names.</param>
    /// <returns>A success when there are no failures; otherwise a failure with one error per failure.</returns>
    public static Result ToResult(this ValidationResult validationResult, string codePrefix, JsonNamingPolicy? namingPolicy)
    {
        ArgumentNullException.ThrowIfNull(validationResult);
        ArgumentException.ThrowIfNullOrWhiteSpace(codePrefix);
        if (validationResult.IsValid)
        {
            return Result.Success();
        }

        List<Error> errors = new(validationResult.Errors.Count);
        foreach (ValidationFailure failure in validationResult.Errors)
        {
            errors.Add(ToError(failure, codePrefix, namingPolicy));
        }

        return Result.Failure(errors);
    }

    /// <summary>
    /// Validates an instance asynchronously and converts the outcome into a <see cref="Result{T}"/>.
    /// </summary>
    /// <typeparam name="T">The type of the validated input.</typeparam>
    /// <param name="validator">The validator of the input.</param>
    /// <param name="instance">The input to validate.</param>
    /// <param name="codePrefix">The prefix of the generated codes; the name of <typeparamref name="T"/> when it is <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the validation.</param>
    /// <returns>The same instance when it is valid; otherwise a failure with every validation error.</returns>
    public static async Task<Result<T>> ValidateToResultAsync<T>(
        this IValidator<T> validator,
        T instance,
        string? codePrefix = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ValidationResult validationResult = await validator.ValidateAsync(instance, cancellationToken).ConfigureAwait(false);
        Result result = validationResult.ToResult(codePrefix ?? CodePrefixOf(typeof(T)));
        return result.IsSuccess ? Result<T>.Success(instance) : Result<T>.Failure(result.Errors);
    }

    /// <summary>
    /// Returns the default code prefix of a type: its name without the generic arity (<c>List`1</c> becomes <c>List</c>).
    /// </summary>
    /// <param name="type">The validated type.</param>
    /// <returns>The prefix of the generated codes.</returns>
    public static string CodePrefixOf(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        int arity = type.Name.IndexOf('`', StringComparison.Ordinal);
        return arity < 0 ? type.Name : type.Name[..arity];
    }

    private static Error ToError(ValidationFailure failure, string codePrefix, JsonNamingPolicy? namingPolicy)
    {
        string code = failure.ErrorCode;
        if (string.IsNullOrEmpty(code) || code.EndsWith(DefaultCodeSuffix, StringComparison.Ordinal))
        {
            string rule = string.IsNullOrEmpty(code) ? "Invalid" : code[..^DefaultCodeSuffix.Length];
            string path = PropertyPath.WithoutIndexes(failure.PropertyName);
            code = path.Length == 0 ? $"{codePrefix}.{rule}" : $"{codePrefix}.{path}.{rule}";
        }

        string property = PropertyPath.ToJsonPath(failure.PropertyName, namingPolicy);
        return Error.Validation(code, failure.ErrorMessage, property.Length == 0 ? null : property);
    }
}
