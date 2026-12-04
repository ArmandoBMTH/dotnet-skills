using System.Diagnostics.CodeAnalysis;

namespace MyApp.Results;

/// <summary>
/// Represents the outcome of an operation without a return value, such as a command.
/// </summary>
/// <remarks>
/// <para>
/// It is a <see langword="readonly"/> struct so that the success path does not allocate on the heap.
/// </para>
/// <para>
/// <c>default(Result)</c> is not a success: it is treated as the <c>Result.Uninitialized</c> failure.
/// </para>
/// </remarks>
public readonly struct Result : IEquatable<Result>
{
    internal static readonly Error s_uninitializedError =
        Error.Unexpected("Result.Uninitialized", "An uninitialized result was used.");

    internal static readonly Error[] s_uninitializedErrors = [s_uninitializedError];

    private readonly Error[]? _errors;
    private readonly bool _isSuccess;

    private Result(bool isSuccess, Error[]? errors)
    {
        _isSuccess = isSuccess;
        _errors = errors;
    }

    /// <summary>
    /// Gets a value indicating whether the operation succeeded.
    /// </summary>
    public bool IsSuccess => _isSuccess;

    /// <summary>
    /// Gets a value indicating whether the operation failed.
    /// </summary>
    public bool IsFailure => !_isSuccess;

    /// <summary>
    /// Gets the errors of the operation.
    /// </summary>
    /// <value>An empty list on success; at least one error on failure.</value>
    public IReadOnlyList<Error> Errors => ErrorArray;

    /// <summary>
    /// Gets the first error of a failed operation.
    /// </summary>
    /// <exception cref="InvalidOperationException">The result is a success; reading the error is a programming error.</exception>
    public Error Error => _isSuccess
        ? throw new InvalidOperationException("A successful result has no error.")
        : ErrorArray[0];

    // Shared when failures propagate between result types, so that errors are not copied.
    internal Error[] ErrorArray => _isSuccess ? [] : _errors ?? s_uninitializedErrors;

    /// <summary>
    /// Creates a successful result.
    /// </summary>
    /// <returns>A successful result.</returns>
    public static Result Success() => new(true, null);

    /// <summary>
    /// Creates a successful result when the condition holds, or a failure with the given error otherwise.
    /// </summary>
    /// <remarks>
    /// Pass a cached static error to avoid an allocation per call.
    /// </remarks>
    /// <param name="condition">The rule that must hold for the operation to succeed.</param>
    /// <param name="error">The error to return when the condition does not hold.</param>
    /// <returns>A success if <paramref name="condition"/> is <see langword="true"/>; otherwise, a failure with <paramref name="error"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="condition"/> is <see langword="false"/> and <paramref name="error"/> is <see langword="null"/>.</exception>
    public static Result SuccessIf(bool condition, Error error) => condition ? Success() : Failure(error);

    /// <summary>
    /// Creates a failed result with a single error.
    /// </summary>
    /// <param name="error">The error that caused the failure.</param>
    /// <returns>A failed result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is <see langword="null"/>.</exception>
    public static Result Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Result(false, [error]);
    }

    /// <summary>
    /// Creates a failed result with several errors.
    /// </summary>
    /// <param name="errors">The errors that caused the failure.</param>
    /// <returns>A failed result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="errors"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="errors"/> is empty or contains <see langword="null"/>.</exception>
    public static Result Failure(IEnumerable<Error> errors) => new(false, ToErrorArray(errors));

    internal static Result FailureShared(Error[] errors) => new(false, errors);

    /// <summary>
    /// Creates a successful result with a value.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value of the successful operation.</param>
    /// <returns>A successful result that contains <paramref name="value"/>.</returns>
    public static Result<T> Success<T>(T value) => Result<T>.Success(value);

    /// <summary>
    /// Creates a failed result for an operation that would return a value.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="error">The error that caused the failure.</param>
    /// <returns>A failed result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is <see langword="null"/>.</exception>
    public static Result<T> Failure<T>(Error error) => Result<T>.Failure(error);

    /// <summary>
    /// Converts an error into a failed result, so that a method can <c>return error;</c>.
    /// </summary>
    /// <param name="error">The error that caused the failure.</param>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is <see langword="null"/>.</exception>
    public static implicit operator Result(Error error) => Failure(error);

    internal static Error[] ToErrorArray(IEnumerable<Error> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        Error[] array = errors.ToArray();
        if (array.Length == 0)
        {
            throw new ArgumentException("A failure requires at least one error.", nameof(errors));
        }

        if (Array.IndexOf(array, null) >= 0)
        {
            throw new ArgumentException("The list contains null errors.", nameof(errors));
        }

        return array;
    }

    /// <inheritdoc/>
    public bool Equals(Result other) => _isSuccess == other._isSuccess && ErrorArray.AsSpan().SequenceEqual(other.ErrorArray);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is Result other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _isSuccess ? 1 : HashCode.Combine(false, ErrorArray[0]);

    /// <summary>
    /// Determines whether two results are equal.
    /// </summary>
    /// <param name="left">The first result to compare.</param>
    /// <param name="right">The second result to compare.</param>
    /// <returns><see langword="true"/> if both results are equal; otherwise, <see langword="false"/>.</returns>
    public static bool operator ==(Result left, Result right) => left.Equals(right);

    /// <summary>
    /// Determines whether two results are different.
    /// </summary>
    /// <param name="left">The first result to compare.</param>
    /// <param name="right">The second result to compare.</param>
    /// <returns><see langword="true"/> if the results are different; otherwise, <see langword="false"/>.</returns>
    public static bool operator !=(Result left, Result right) => !left.Equals(right);

    /// <inheritdoc/>
    public override string ToString() =>
        _isSuccess ? "Success" : $"Failure({string.Join(", ", ErrorArray.Select(static error => error.Code))})";
}

/// <summary>
/// Represents the outcome of an operation that returns a value of type <typeparamref name="T"/> on success.
/// </summary>
/// <remarks>
/// Implicit conversions allow <c>return value;</c> and <c>return error;</c> in methods that return
/// <see cref="Result{T}"/>. C# does not apply user-defined conversions from interfaces: if
/// <typeparamref name="T"/> is an interface (<c>IReadOnlyList&lt;X&gt;</c>, <c>IEnumerable&lt;X&gt;</c>...),
/// use <see cref="Success(T)"/>.
/// </remarks>
/// <typeparam name="T">The type of the value.</typeparam>
[SuppressMessage("Design", "CA1000", Justification = "Success/Failure factories: same design as Nullable<T> and Task<T>.")]
public readonly struct Result<T> : IEquatable<Result<T>>
{
    private readonly T? _value;
    private readonly Error[]? _errors;
    private readonly bool _isSuccess;

    private Result(T? value, bool isSuccess, Error[]? errors)
    {
        _value = value;
        _isSuccess = isSuccess;
        _errors = errors;
    }

    /// <summary>
    /// Gets a value indicating whether the operation succeeded.
    /// </summary>
    public bool IsSuccess => _isSuccess;

    /// <summary>
    /// Gets a value indicating whether the operation failed.
    /// </summary>
    public bool IsFailure => !_isSuccess;

    /// <summary>
    /// Gets the errors of the operation.
    /// </summary>
    /// <value>An empty list on success; at least one error on failure.</value>
    public IReadOnlyList<Error> Errors => ErrorArray;

    /// <summary>
    /// Gets the first error of a failed operation.
    /// </summary>
    /// <exception cref="InvalidOperationException">The result is a success; reading the error is a programming error.</exception>
    public Error Error => _isSuccess
        ? throw new InvalidOperationException("A successful result has no error.")
        : ErrorArray[0];

    /// <summary>
    /// Gets the value of a successful operation.
    /// </summary>
    /// <exception cref="InvalidOperationException">The result is a failure; reading the value is a programming error, so it fails fast.</exception>
    public T Value => _isSuccess
        ? _value!
        : throw new InvalidOperationException($"The result is a failure ({ErrorArray[0].Code}); it has no value.");

    internal Error[] ErrorArray => _isSuccess ? [] : _errors ?? Result.s_uninitializedErrors;

    /// <summary>
    /// Creates a successful result with a value.
    /// </summary>
    /// <param name="value">The value of the successful operation.</param>
    /// <returns>A successful result that contains <paramref name="value"/>.</returns>
    public static Result<T> Success(T value) => new(value, true, null);

    /// <summary>
    /// Creates a failed result with a single error.
    /// </summary>
    /// <param name="error">The error that caused the failure.</param>
    /// <returns>A failed result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is <see langword="null"/>.</exception>
    public static Result<T> Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Result<T>(default, false, [error]);
    }

    /// <summary>
    /// Creates a failed result with several errors.
    /// </summary>
    /// <param name="errors">The errors that caused the failure.</param>
    /// <returns>A failed result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="errors"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="errors"/> is empty or contains <see langword="null"/>.</exception>
    public static Result<T> Failure(IEnumerable<Error> errors) => new(default, false, Result.ToErrorArray(errors));

    internal static Result<T> FailureShared(Error[] errors) => new(default, false, errors);

    /// <summary>
    /// Gets the value of a successful operation without throwing.
    /// </summary>
    /// <param name="value">When this method returns <see langword="true"/>, the value; otherwise, the default value.</param>
    /// <returns><see langword="true"/> if the operation succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue([MaybeNullWhen(false)] out T value)
    {
        value = _value!;
        return _isSuccess;
    }

    /// <summary>
    /// Gets the value of a successful operation, or the first error of a failed one, without throwing.
    /// </summary>
    /// <param name="value">When this method returns <see langword="true"/>, the value; otherwise, the default value.</param>
    /// <param name="error">When this method returns <see langword="false"/>, the first error; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the operation succeeded; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue([MaybeNullWhen(false)] out T value, [NotNullWhen(false)] out Error? error)
    {
        value = _value!;
        error = _isSuccess ? null : ErrorArray[0];
        return _isSuccess;
    }

    /// <summary>
    /// Discards the value, for example so that a command returns <see cref="Result"/>.
    /// </summary>
    /// <returns>A result with the same outcome and errors, without the value.</returns>
    public Result ToResult() => _isSuccess ? Result.Success() : Result.FailureShared(ErrorArray);

    /// <summary>
    /// Converts a value into a successful result, so that a method can <c>return value;</c>.
    /// </summary>
    /// <param name="value">The value of the successful operation.</param>
    public static implicit operator Result<T>(T value) => Success(value);

    /// <summary>
    /// Converts an error into a failed result, so that a method can <c>return error;</c>.
    /// </summary>
    /// <param name="error">The error that caused the failure.</param>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is <see langword="null"/>.</exception>
    public static implicit operator Result<T>(Error error) => Failure(error);

    /// <inheritdoc/>
    public bool Equals(Result<T> other) =>
        _isSuccess == other._isSuccess &&
        (_isSuccess
            ? EqualityComparer<T>.Default.Equals(_value, other._value)
            : ErrorArray.AsSpan().SequenceEqual(other.ErrorArray));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is Result<T> other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _isSuccess ? HashCode.Combine(true, _value) : HashCode.Combine(false, ErrorArray[0]);

    /// <summary>
    /// Determines whether two results are equal.
    /// </summary>
    /// <param name="left">The first result to compare.</param>
    /// <param name="right">The second result to compare.</param>
    /// <returns><see langword="true"/> if both results are equal; otherwise, <see langword="false"/>.</returns>
    public static bool operator ==(Result<T> left, Result<T> right) => left.Equals(right);

    /// <summary>
    /// Determines whether two results are different.
    /// </summary>
    /// <param name="left">The first result to compare.</param>
    /// <param name="right">The second result to compare.</param>
    /// <returns><see langword="true"/> if the results are different; otherwise, <see langword="false"/>.</returns>
    public static bool operator !=(Result<T> left, Result<T> right) => !left.Equals(right);

    /// <inheritdoc/>
    public override string ToString() =>
        _isSuccess ? $"Success({_value})" : $"Failure({string.Join(", ", ErrorArray.Select(static error => error.Code))})";
}
