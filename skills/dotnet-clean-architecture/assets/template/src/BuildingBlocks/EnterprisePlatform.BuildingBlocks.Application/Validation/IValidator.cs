namespace EnterprisePlatform.BuildingBlocks.Application.Validation;

/// <summary>
/// Validates a command or query before its handler runs (<see cref="Behaviors.ValidationBehavior{TRequest, TResponse}"/>).
/// Each failure is an <see cref="Error"/> of type validation with the property it refers to. The same contract as the
/// <c>csharp-design-patterns</c> skill; FluentValidation validators fit through an adapter (<c>dotnet-input-validation</c>).
/// </summary>
/// <typeparam name="T">The validated type.</typeparam>
public interface IValidator<in T>
{
    /// <summary>
    /// Validates every rule and accumulates the errors.
    /// </summary>
    /// <param name="instance">The value.</param>
    /// <returns>Success, or every validation error.</returns>
    Result Validate(T instance);
}
