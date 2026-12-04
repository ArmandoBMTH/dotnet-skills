using System.Security.Cryptography;
using StackExchange.Redis;

namespace MyApp.Redis.Idempotency;

/// <summary>
/// Records operations by idempotency key so that a retried request or a redelivered message runs only once, and later
/// duplicates receive the stored response.
/// </summary>
/// <remarks>
/// <para>
/// A key moves from "in progress" (with a short time to live, so a crashed instance does not block it forever) to
/// "completed" (kept for the retention period with the response). Each record stores the fingerprint of the request, so
/// the same key with a different request is detected (the IETF Idempotency-Key draft recommends 422 for it), and each
/// attempt gets its own token: an attempt whose "in progress" record expired cannot complete or abandon the record of a
/// newer attempt.
/// </para>
/// <para>
/// When the operation writes to a database, record completion in the same transaction there as well (a processed-message
/// table with a unique key): Redis makes the duplicate cheap to detect, the database makes it impossible.
/// </para>
/// </remarks>
/// <param name="connection">The shared connection to the server.</param>
/// <param name="keyspace">The key builder of the application.</param>
public sealed class RedisIdempotencyStore(IConnectionMultiplexer connection, RedisKeyspace keyspace)
{
    // Records: "p|{fingerprint}|{attempt token}" while in progress, "c|{fingerprint}|{response}" when completed. Neither the
    // fingerprint nor the attempt token contains '|', so the first two separators delimit the fields; the response may.
    private const string BeginScript = """
        local value = redis.call('GET', KEYS[1])
        if not value then
          redis.call('SET', KEYS[1], 'p|' .. ARGV[1] .. '|' .. ARGV[3], 'PX', ARGV[2])
          return {'started', ''}
        end
        local state = string.sub(value, 1, 1)
        local rest = string.sub(value, 3)
        local separator = string.find(rest, '|', 1, true)
        if not separator or string.sub(rest, 1, separator - 1) ~= ARGV[1] then
          return {'reused', ''}
        end
        if state == 'p' then
          return {'progress', ''}
        end
        return {'completed', string.sub(rest, separator + 1)}
        """;

    private const string CompleteScript = """
        if redis.call('GET', KEYS[1]) == 'p|' .. ARGV[1] .. '|' .. ARGV[2] then
          redis.call('SET', KEYS[1], 'c|' .. ARGV[1] .. '|' .. ARGV[3], 'PX', ARGV[4])
          return 1
        end
        return 0
        """;

    private const string AbandonScript = """
        if redis.call('GET', KEYS[1]) == 'p|' .. ARGV[1] .. '|' .. ARGV[2] then
          return redis.call('DEL', KEYS[1])
        end
        return 0
        """;

    private static readonly TimeSpan s_minimumDuration = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Computes the fingerprint of a request body: the hexadecimal SHA-256 of its bytes.
    /// </summary>
    /// <param name="requestBody">The canonical bytes of the request.</param>
    /// <returns>The fingerprint.</returns>
    public static string Fingerprint(ReadOnlySpan<byte> requestBody) => Convert.ToHexStringLower(SHA256.HashData(requestBody));

    /// <summary>
    /// Starts an operation under an idempotency key, unless it is running or completed.
    /// </summary>
    /// <param name="scope">The operation the key belongs to, for example <c>create-payment</c>.</param>
    /// <param name="idempotencyKey">The key sent by the client or the message identifier.</param>
    /// <param name="fingerprint">The fingerprint of the request, from <see cref="Fingerprint(ReadOnlySpan{byte})"/>.</param>
    /// <param name="processingTimeout">How long the key stays "in progress" if the instance dies before completing it.</param>
    /// <param name="cancellationToken">Checked before the command is sent; a command already sent cannot be canceled.</param>
    /// <returns>What the caller must do, the attempt token when it started, or the stored response.</returns>
    public async Task<IdempotencyCheck> BeginAsync(
        string scope,
        string idempotencyKey,
        string fingerprint,
        TimeSpan processingTimeout,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateToken(fingerprint, nameof(fingerprint));
        ArgumentOutOfRangeException.ThrowIfLessThan(processingTimeout, s_minimumDuration);
        string attemptToken = Guid.NewGuid().ToString("N");
        RedisResult[] outcome = (RedisResult[])(await connection.GetDatabase()
            .ScriptEvaluateAsync(
                BeginScript,
                [keyspace.Idempotency(scope, idempotencyKey)],
                [fingerprint, (long)processingTimeout.TotalMilliseconds, attemptToken])
            .ConfigureAwait(false))!;
        return (string?)outcome[0] switch
        {
            "started" => new IdempotencyCheck(IdempotencyStatus.Started, attemptToken, null),
            "progress" => new IdempotencyCheck(IdempotencyStatus.InProgress, null, null),
            "completed" => new IdempotencyCheck(IdempotencyStatus.Completed, null, (string?)outcome[1]),
            _ => new IdempotencyCheck(IdempotencyStatus.KeyReused, null, null),
        };
    }

    /// <summary>
    /// Marks the operation as completed and stores its response for later duplicates, if this attempt still owns the record.
    /// </summary>
    /// <param name="scope">The operation the key belongs to.</param>
    /// <param name="idempotencyKey">The idempotency key.</param>
    /// <param name="fingerprint">The fingerprint used in <see cref="BeginAsync"/>.</param>
    /// <param name="attemptToken">The token returned by <see cref="BeginAsync"/>.</param>
    /// <param name="response">The serialized response to return to duplicates, including its status code; keep it small and free of secrets.</param>
    /// <param name="retention">How long duplicates are recognized, for example 24 hours; at least one second.</param>
    /// <returns>
    /// <see langword="true"/> when the record was completed; <see langword="false"/> when the "in progress" record expired
    /// and another attempt may have started (log it: the operation may have run twice).
    /// </returns>
    public async Task<bool> CompleteAsync(
        string scope,
        string idempotencyKey,
        string fingerprint,
        string attemptToken,
        string response,
        TimeSpan retention)
    {
        ValidateToken(fingerprint, nameof(fingerprint));
        ValidateToken(attemptToken, nameof(attemptToken));
        ArgumentNullException.ThrowIfNull(response);
        ArgumentOutOfRangeException.ThrowIfLessThan(retention, s_minimumDuration);
        RedisResult completed = await connection.GetDatabase()
            .ScriptEvaluateAsync(
                CompleteScript,
                [keyspace.Idempotency(scope, idempotencyKey)],
                [fingerprint, attemptToken, response, (long)retention.TotalMilliseconds])
            .ConfigureAwait(false);
        return (long)completed == 1;
    }

    /// <summary>
    /// Removes the "in progress" record of this attempt after a failure, so that a retry can run the operation.
    /// </summary>
    /// <param name="scope">The operation the key belongs to.</param>
    /// <param name="idempotencyKey">The idempotency key.</param>
    /// <param name="fingerprint">The fingerprint used in <see cref="BeginAsync"/>.</param>
    /// <param name="attemptToken">The token returned by <see cref="BeginAsync"/>.</param>
    /// <returns><see langword="true"/> when the record was removed.</returns>
    public async Task<bool> AbandonAsync(string scope, string idempotencyKey, string fingerprint, string attemptToken)
    {
        ValidateToken(fingerprint, nameof(fingerprint));
        ValidateToken(attemptToken, nameof(attemptToken));
        RedisResult removed = await connection.GetDatabase()
            .ScriptEvaluateAsync(AbandonScript, [keyspace.Idempotency(scope, idempotencyKey)], [fingerprint, attemptToken])
            .ConfigureAwait(false);
        return (long)removed == 1;
    }

    private static void ValidateToken(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(value, parameterName);
        if (value.Length > 128 || value.Contains('|', StringComparison.Ordinal))
        {
            throw new ArgumentException("The value must have up to 128 characters and no '|'.", parameterName);
        }
    }
}
