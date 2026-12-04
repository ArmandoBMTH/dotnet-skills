namespace EnterprisePlatform.SharedKernel.Abstractions;

/// <summary>
/// A rule an aggregate must keep. A broken rule is an expected outcome, returned as a <see cref="Result"/> with
/// <see cref="Error"/>, never thrown.
/// </summary>
public interface IBusinessRule
{
    /// <summary>
    /// Gets the error returned when the rule is broken.
    /// </summary>
    Error Violation { get; }

    /// <summary>
    /// Evaluates the rule.
    /// </summary>
    /// <returns><see langword="true"/> when the rule is broken.</returns>
    bool IsBroken();
}
