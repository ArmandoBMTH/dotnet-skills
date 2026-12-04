namespace MyApp.Results;

/// <summary>
/// Provides result composition ("railway-oriented programming") with C# 14 extension members.
/// </summary>
/// <remarks>
/// Each step runs only if the previous one succeeded; the first failure propagates without copying errors.
/// </remarks>
public static class ResultExtensions
{
    /// <summary>
    /// Provides composition members for results with a value.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="result">The result to compose.</param>
    extension<T>(Result<T> result)
    {
        /// <summary>
        /// Turns the result into a final value, forcing both paths to be handled.
        /// </summary>
        /// <typeparam name="TOut">The type of the final value.</typeparam>
        /// <param name="onSuccess">The function applied to the value on success.</param>
        /// <param name="onFailure">The function applied to the errors on failure.</param>
        /// <returns>The value produced by the path that ran.</returns>
        public TOut Match<TOut>(Func<T, TOut> onSuccess, Func<IReadOnlyList<Error>, TOut> onFailure) =>
            result.IsSuccess ? onSuccess(result.Value) : onFailure(result.Errors);

        /// <summary>
        /// Transforms the value with a function that cannot fail.
        /// </summary>
        /// <typeparam name="TOut">The type of the transformed value.</typeparam>
        /// <param name="map">The transformation applied to the value on success.</param>
        /// <returns>The transformed value on success; otherwise, the same errors.</returns>
        public Result<TOut> Map<TOut>(Func<T, TOut> map) =>
            result.IsSuccess ? Result<TOut>.Success(map(result.Value)) : Result<TOut>.FailureShared(result.ErrorArray);

        /// <summary>
        /// Chains another operation that can fail and returns a value.
        /// </summary>
        /// <typeparam name="TOut">The type of the value of the next operation.</typeparam>
        /// <param name="bind">The next operation, which receives the value on success.</param>
        /// <returns>The result of the next operation on success; otherwise, the same errors.</returns>
        public Result<TOut> Bind<TOut>(Func<T, Result<TOut>> bind) =>
            result.IsSuccess ? bind(result.Value) : Result<TOut>.FailureShared(result.ErrorArray);

        /// <summary>
        /// Chains another operation that can fail and returns no value.
        /// </summary>
        /// <param name="bind">The next operation, which receives the value on success.</param>
        /// <returns>The result of the next operation on success; otherwise, the same errors.</returns>
        public Result Bind(Func<T, Result> bind) =>
            result.IsSuccess ? bind(result.Value) : Result.FailureShared(result.ErrorArray);

        /// <summary>
        /// Applies an additional rule to the value.
        /// </summary>
        /// <param name="predicate">The rule that the value must satisfy.</param>
        /// <param name="error">The error to return when the rule does not hold.</param>
        /// <returns>The same result if it failed or the rule holds; otherwise, a failure with <paramref name="error"/>.</returns>
        public Result<T> Ensure(Func<T, bool> predicate, Error error) =>
            result.IsFailure || predicate(result.Value) ? result : Result<T>.Failure(error);

        /// <summary>
        /// Runs a side effect, such as logging or metrics, only on success.
        /// </summary>
        /// <param name="action">The side effect, which receives the value.</param>
        /// <returns>The same result, unchanged.</returns>
        public Result<T> Tap(Action<T> action)
        {
            if (result.IsSuccess)
            {
                action(result.Value);
            }

            return result;
        }

        /// <summary>
        /// Runs a side effect, such as logging of expected errors, only on failure.
        /// </summary>
        /// <param name="action">The side effect, which receives the errors.</param>
        /// <returns>The same result, unchanged.</returns>
        public Result<T> TapError(Action<IReadOnlyList<Error>> action)
        {
            if (result.IsFailure)
            {
                action(result.Errors);
            }

            return result;
        }

        /// <summary>
        /// Translates the errors between layers, for example from an external client to your own errors.
        /// </summary>
        /// <param name="map">The translation applied to each error.</param>
        /// <returns>The same result on success; otherwise, a failure with the translated errors.</returns>
        public Result<T> MapError(Func<Error, Error> map) =>
            result.IsSuccess ? result : Result<T>.Failure(result.Errors.Select(map));

        /// <summary>
        /// Gets the value on success, or a fallback value on failure.
        /// </summary>
        /// <param name="fallback">The value to return on failure.</param>
        /// <returns>The value on success; otherwise, <paramref name="fallback"/>.</returns>
        public T ValueOr(T fallback) => result.IsSuccess ? result.Value : fallback;

        /// <summary>
        /// Chains an asynchronous operation that can fail and returns a value.
        /// </summary>
        /// <typeparam name="TOut">The type of the value of the next operation.</typeparam>
        /// <param name="bind">The next operation, which receives the value on success.</param>
        /// <returns>The result of the next operation on success; otherwise, the same errors.</returns>
        public async Task<Result<TOut>> BindAsync<TOut>(Func<T, Task<Result<TOut>>> bind) =>
            result.IsSuccess
                ? await bind(result.Value).ConfigureAwait(false)
                : Result<TOut>.FailureShared(result.ErrorArray);

        /// <summary>
        /// Transforms the value with an asynchronous function that cannot fail.
        /// </summary>
        /// <typeparam name="TOut">The type of the transformed value.</typeparam>
        /// <param name="map">The transformation applied to the value on success.</param>
        /// <returns>The transformed value on success; otherwise, the same errors.</returns>
        public async Task<Result<TOut>> MapAsync<TOut>(Func<T, Task<TOut>> map) =>
            result.IsSuccess
                ? Result<TOut>.Success(await map(result.Value).ConfigureAwait(false))
                : Result<TOut>.FailureShared(result.ErrorArray);

        /// <summary>
        /// Projects the value; enables LINQ query syntax such as <c>from a in r1 from b in F(a) select (a, b)</c>.
        /// </summary>
        /// <typeparam name="TOut">The type of the projected value.</typeparam>
        /// <param name="selector">The projection applied to the value on success.</param>
        /// <returns>The projected value on success; otherwise, the same errors.</returns>
        public Result<TOut> Select<TOut>(Func<T, TOut> selector) => result.Map(selector);

        /// <summary>
        /// Chains another operation and projects both values; enables multiple <c>from</c> clauses in LINQ query syntax.
        /// </summary>
        /// <typeparam name="TMiddle">The type of the value of the chained operation.</typeparam>
        /// <typeparam name="TOut">The type of the projected value.</typeparam>
        /// <param name="bind">The chained operation, which receives the value on success.</param>
        /// <param name="project">The projection applied to both values when both operations succeed.</param>
        /// <returns>The projected value when both operations succeed; otherwise, the errors of the first failure.</returns>
        public Result<TOut> SelectMany<TMiddle, TOut>(Func<T, Result<TMiddle>> bind, Func<T, TMiddle, TOut> project)
        {
            if (result.IsFailure)
            {
                return Result<TOut>.FailureShared(result.ErrorArray);
            }

            Result<TMiddle> middle = bind(result.Value);
            return middle.IsSuccess
                ? Result<TOut>.Success(project(result.Value, middle.Value))
                : Result<TOut>.FailureShared(middle.ErrorArray);
        }
    }

    /// <summary>
    /// Provides composition members for results without a value.
    /// </summary>
    /// <param name="result">The result to compose.</param>
    extension(Result result)
    {
        /// <summary>
        /// Turns the result into a final value, forcing both paths to be handled.
        /// </summary>
        /// <typeparam name="TOut">The type of the final value.</typeparam>
        /// <param name="onSuccess">The function invoked on success.</param>
        /// <param name="onFailure">The function applied to the errors on failure.</param>
        /// <returns>The value produced by the path that ran.</returns>
        public TOut Match<TOut>(Func<TOut> onSuccess, Func<IReadOnlyList<Error>, TOut> onFailure) =>
            result.IsSuccess ? onSuccess() : onFailure(result.Errors);

        /// <summary>
        /// Chains another operation that can fail and returns no value.
        /// </summary>
        /// <param name="bind">The next operation, invoked on success.</param>
        /// <returns>The result of the next operation on success; otherwise, the same result.</returns>
        public Result Bind(Func<Result> bind) => result.IsSuccess ? bind() : result;

        /// <summary>
        /// Chains another operation that can fail and returns a value.
        /// </summary>
        /// <typeparam name="TOut">The type of the value of the next operation.</typeparam>
        /// <param name="bind">The next operation, invoked on success.</param>
        /// <returns>The result of the next operation on success; otherwise, the same errors.</returns>
        public Result<TOut> Bind<TOut>(Func<Result<TOut>> bind) =>
            result.IsSuccess ? bind() : Result<TOut>.FailureShared(result.ErrorArray);

        /// <summary>
        /// Produces a value after a successful command.
        /// </summary>
        /// <typeparam name="TOut">The type of the produced value.</typeparam>
        /// <param name="map">The function that produces the value on success.</param>
        /// <returns>The produced value on success; otherwise, the same errors.</returns>
        public Result<TOut> Map<TOut>(Func<TOut> map) =>
            result.IsSuccess ? Result<TOut>.Success(map()) : Result<TOut>.FailureShared(result.ErrorArray);

        /// <summary>
        /// Chains an asynchronous operation that can fail and returns no value.
        /// </summary>
        /// <param name="bind">The next operation, invoked on success.</param>
        /// <returns>The result of the next operation on success; otherwise, the same result.</returns>
        public async Task<Result> BindAsync(Func<Task<Result>> bind) =>
            result.IsSuccess ? await bind().ConfigureAwait(false) : result;
    }

    /// <summary>
    /// Provides chaining over asynchronous operations, such as
    /// <c>await repository.FindAsync(id).Ensure(...).Map(...)</c>.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="task">The pending result to compose.</param>
    extension<T>(Task<Result<T>> task)
    {
        /// <summary>
        /// Awaits the result and transforms its value with a function that cannot fail.
        /// </summary>
        /// <typeparam name="TOut">The type of the transformed value.</typeparam>
        /// <param name="map">The transformation applied to the value on success.</param>
        /// <returns>The transformed value on success; otherwise, the same errors.</returns>
        public async Task<Result<TOut>> Map<TOut>(Func<T, TOut> map) =>
            (await task.ConfigureAwait(false)).Map(map);

        /// <summary>
        /// Awaits the result and chains another operation that can fail.
        /// </summary>
        /// <typeparam name="TOut">The type of the value of the next operation.</typeparam>
        /// <param name="bind">The next operation, which receives the value on success.</param>
        /// <returns>The result of the next operation on success; otherwise, the same errors.</returns>
        public async Task<Result<TOut>> Bind<TOut>(Func<T, Result<TOut>> bind) =>
            (await task.ConfigureAwait(false)).Bind(bind);

        /// <summary>
        /// Awaits the result and chains an asynchronous operation that can fail and returns a value.
        /// </summary>
        /// <typeparam name="TOut">The type of the value of the next operation.</typeparam>
        /// <param name="bind">The next operation, which receives the value on success.</param>
        /// <returns>The result of the next operation on success; otherwise, the same errors.</returns>
        public async Task<Result<TOut>> BindAsync<TOut>(Func<T, Task<Result<TOut>>> bind) =>
            await (await task.ConfigureAwait(false)).BindAsync(bind).ConfigureAwait(false);

        /// <summary>
        /// Awaits the result and chains an asynchronous operation that can fail and returns no value.
        /// </summary>
        /// <param name="bind">The next operation, which receives the value on success.</param>
        /// <returns>The result of the next operation on success; otherwise, the same errors.</returns>
        public async Task<Result> BindAsync(Func<T, Task<Result>> bind)
        {
            Result<T> result = await task.ConfigureAwait(false);
            return result.IsSuccess ? await bind(result.Value).ConfigureAwait(false) : result.ToResult();
        }

        /// <summary>
        /// Awaits the result and applies an additional rule to its value.
        /// </summary>
        /// <param name="predicate">The rule that the value must satisfy.</param>
        /// <param name="error">The error to return when the rule does not hold.</param>
        /// <returns>The same result if it failed or the rule holds; otherwise, a failure with <paramref name="error"/>.</returns>
        public async Task<Result<T>> Ensure(Func<T, bool> predicate, Error error) =>
            (await task.ConfigureAwait(false)).Ensure(predicate, error);

        /// <summary>
        /// Awaits the result and runs a side effect only on success.
        /// </summary>
        /// <param name="action">The side effect, which receives the value.</param>
        /// <returns>The same result, unchanged.</returns>
        public async Task<Result<T>> Tap(Action<T> action) =>
            (await task.ConfigureAwait(false)).Tap(action);

        /// <summary>
        /// Awaits the result and turns it into a final value, forcing both paths to be handled.
        /// </summary>
        /// <typeparam name="TOut">The type of the final value.</typeparam>
        /// <param name="onSuccess">The function applied to the value on success.</param>
        /// <param name="onFailure">The function applied to the errors on failure.</param>
        /// <returns>The value produced by the path that ran.</returns>
        public async Task<TOut> Match<TOut>(Func<T, TOut> onSuccess, Func<IReadOnlyList<Error>, TOut> onFailure) =>
            (await task.ConfigureAwait(false)).Match(onSuccess, onFailure);
    }

    /// <summary>
    /// Collects the errors of several independent validations without stopping at the first one.
    /// </summary>
    /// <param name="results">The results of the validations.</param>
    /// <returns>A success if every result succeeded; otherwise, a failure with all the errors in order.</returns>
    public static Result Combine(params ReadOnlySpan<Result> results)
    {
        List<Error>? errors = null;
        foreach (Result result in results)
        {
            if (result.IsFailure)
            {
                (errors ??= []).AddRange(result.ErrorArray);
            }
        }

        return errors is null ? Result.Success() : Result.FailureShared([.. errors]);
    }

    /// <summary>
    /// Converts a possibly null reference, for example the output of <c>FirstOrDefaultAsync</c>, into a result.
    /// </summary>
    /// <typeparam name="T">The reference type of the value.</typeparam>
    /// <param name="value">The value, or <see langword="null"/> if it was not found.</param>
    /// <param name="errorIfNull">The error to return when <paramref name="value"/> is <see langword="null"/>.</param>
    /// <returns>A success with the value; otherwise, a failure with <paramref name="errorIfNull"/>.</returns>
    public static Result<T> ToResult<T>(this T? value, Error errorIfNull) where T : class =>
        value is null ? Result<T>.Failure(errorIfNull) : Result<T>.Success(value);

    /// <summary>
    /// Converts a possibly null value type into a result.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The value, or <see langword="null"/> if it was not found.</param>
    /// <param name="errorIfNull">The error to return when <paramref name="value"/> has no value.</param>
    /// <returns>A success with the value; otherwise, a failure with <paramref name="errorIfNull"/>.</returns>
    public static Result<T> ToResult<T>(this T? value, Error errorIfNull) where T : struct =>
        value.HasValue ? Result<T>.Success(value.Value) : Result<T>.Failure(errorIfNull);
}
