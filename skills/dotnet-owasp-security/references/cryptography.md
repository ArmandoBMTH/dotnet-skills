# Cryptography in .NET 10 (OWASP A04)

General rule: **do not invent cryptography**. Use the platform's high-level APIs
(Identity, Data Protection, TLS) and, if you need primitives, the ones in this table.

## Contents
- [Allowed and prohibited algorithms](#allowed-and-prohibited-algorithms)
- [Passwords](#passwords)
- [Authenticated encryption](#authenticated-encryption)
- [Integrity and signatures](#integrity-and-signatures)
- [Protected data in the application](#protected-data-in-the-application)
- [Key management](#key-management)
- [TLS](#tls)
- [Post-quantum cryptography in .NET 10](#post-quantum-cryptography-in-net-10)

## Allowed and prohibited algorithms

| Use | Use this | Do not use (analyzer) |
|---|---|---|
| Passwords | Argon2id, PBKDF2-HMAC-SHA256/512 with OWASP iteration counts, a configured Identity `PasswordHasher` | MD5/SHA-x without a KDF, PBKDF2 with few iterations (CA5387) or SHA-1 (CA5379) |
| Symmetric encryption | AES-GCM (`AesGcm`), ChaCha20-Poly1305 | DES, 3DES, RC2 (CA5351), AES-ECB, AES-CBC without a MAC |
| Integrity hash | SHA-256/384/512, SHA-3 | MD5 (CA5351), SHA-1 (CA5350) for security |
| MAC | HMAC-SHA256 | A hash concatenated with a secret |
| Signatures | ECDSA P-256/P-384, RSA-PSS ≥ 3072, ML-DSA (.NET 10) | RSA < 2048, RSA PKCS#1 v1.5 for new designs |
| Randomness | `RandomNumberGenerator` | `Random` (CA5394) |
| TLS | TLS 1.2/1.3 chosen by the operating system | Pinning `Tls`/`Tls11`/`Ssl3` (CA5364) |

## Passwords

Parameters from the OWASP Password Storage Cheat Sheet (checked against the current sheet in
December 2026; older copies say 210,000 for PBKDF2-HMAC-SHA512):

| Algorithm | Minimum parameters |
|---|---|
| **Argon2id** (preferred) | m = 19 MiB (19456 KiB), t = 2, p = 1 |
| scrypt | N = 2^17, r = 8, p = 1 |
| bcrypt (legacy only) | cost ≥ 10; password at most 72 bytes |
| PBKDF2-HMAC-SHA256 | 600,000 iterations |
| PBKDF2-HMAC-SHA512 | 220,000 iterations |

**With ASP.NET Core Identity** (recommended): its `PasswordHasher` uses PBKDF2-HMAC-SHA512 with
**100,000 iterations by default in .NET 10** (verified); raise it to 220,000 with
`PasswordHasherOptions.IterationCount` ([aspnetcore.md](aspnetcore.md#authentication)).

**Without Identity**, use the BCL's PBKDF2 and store the algorithm and iteration count next to the hash so they can
be raised later:

```csharp
public static class PasswordHashing
{
    private const int SaltSize = 16;
    private const int HashSize = 32;

    // OWASP: PBKDF2-HMAC-SHA256.
    private const int Iterations = 600_000;

    public static string Hash(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize);
        return $"pbkdf2-sha256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string stored, out bool needsRehash)
    {
        needsRehash = false;
        string[] parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2-sha256" || !int.TryParse(parts[1], out int iterations))
        {
            return false;
        }

        byte[] salt = Convert.FromBase64String(parts[2]);
        byte[] expected = Convert.FromBase64String(parts[3]);
        byte[] actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        bool valid = CryptographicOperations.FixedTimeEquals(actual, expected);
        needsRehash = valid && iterations < Iterations;
        return valid;
    }
}
```

**Argon2id**: it is not in the BCL. Permissive option: `NSec.Cryptography` (MIT, built on libsodium):

```csharp
public static class Argon2idHashing
{
    // OWASP: m = 19 MiB, t = 2, p = 1
    private static readonly PasswordBasedKeyDerivationAlgorithm s_algorithm =
        PasswordBasedKeyDerivationAlgorithm.Argon2id(new Argon2Parameters
        {
            DegreeOfParallelism = 1,
            MemorySize = 19 * 1024,
            NumberOfPasses = 2,
        });

    public static (byte[] Salt, byte[] Hash) Hash(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(s_algorithm.MaxSaltSize);
        return (salt, s_algorithm.DeriveBytes(password, salt, 32));
    }

    public static bool Verify(string password, byte[] salt, byte[] expected) =>
        CryptographicOperations.FixedTimeEquals(s_algorithm.DeriveBytes(password, salt, expected.Length), expected);
}
```

Also: check for breached passwords (the k-anonymity API of compromised-password
services) and do not impose composition rules (uppercase, symbol); prioritize length.

## Authenticated encryption

AES-GCM with a random nonce per message (**never** reuse a nonce with the same key) and an
explicit tag size:

```csharp
public static class AuthenticatedEncryption
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static byte[] Encrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> associatedData = default)
    {
        byte[] output = new byte[NonceSize + TagSize + plaintext.Length];
        Span<byte> nonce = output.AsSpan(0, NonceSize);
        Span<byte> tag = output.AsSpan(NonceSize, TagSize);
        Span<byte> ciphertext = output.AsSpan(NonceSize + TagSize);

        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);
        return output;
    }

    public static byte[] Decrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> message, ReadOnlySpan<byte> associatedData = default)
    {
        if (message.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Invalid message.");
        }

        byte[] plaintext = new byte[message.Length - NonceSize - TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(message[..NonceSize], message.Slice(NonceSize + TagSize), message.Slice(NonceSize, TagSize), plaintext, associatedData);

        // If someone tampered with the message, Decrypt throws.
        return plaintext;
    }
}
```

`associatedData` binds the encryption to its context (record id, tenant): a ciphertext
copied to another record does not decrypt.

## Integrity and signatures

| Need | Solution |
|---|---|
| Verify incoming webhooks | HMAC-SHA256 of the raw body + `FixedTimeEquals` + a timestamp to prevent replay |
| Your own short-lived tokens | Data Protection `ITimeLimitedDataProtector` |
| Documents verifiable by third parties | ECDSA/RSA-PSS or ML-DSA signatures |
| Packages and artifacts | NuGet and pipeline signatures ([supply-chain.md](supply-chain.md)) |

```csharp
public static class WebhookSignature
{
    public static bool IsValid(ReadOnlySpan<byte> secret, ReadOnlySpan<byte> body, string receivedHexSignature)
    {
        Span<byte> expected = stackalloc byte[HMACSHA256.HashSizeInBytes];
        HMACSHA256.HashData(secret, body, expected);

        byte[] received;
        try
        {
            received = Convert.FromHexString(receivedHexSignature);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(expected, received);
    }
}
```

## Protected data in the application

**ASP.NET Core Data Protection** encrypts and authenticates application data (cookies, tokens,
sensitive fields) with automatically rotated keys:

```csharp
public static class DataProtectionSetup
{
    public static IServiceCollection AddPersistentDataProtection(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDataProtection()
            // Same on every instance.
            .SetApplicationName("my-app")
            .PersistKeysToFileSystem(new DirectoryInfo(configuration["DataProtection:KeysPath"] ?? "keys"))
            .SetDefaultKeyLifetime(TimeSpan.FromDays(90));
        // Production: protect the key ring with ProtectKeysWithCertificate(...) or a key vault.
        return services;
    }
}
```

For sensitive columns in the database, see [data-access-efcore.md](data-access-efcore.md#sensitive-data).

## Key management

- Keys and secrets in a vault (Key Vault, AWS KMS/Secrets Manager, HashiCorp Vault), never
  in the repository or in container images.
- Managed identities instead of secrets when the platform allows it.
- Planned rotation; design with a key/version identifier so old data can be decrypted.
- Separation: a different key per purpose (encryption, HMAC, tokens).

## TLS

- Do not pin protocol versions in code (`SslProtocols`): let the system choose TLS 1.2/1.3.
- Never disable certificate validation (a `ServerCertificateCustomValidationCallback`
  that returns `true`, `DangerousAcceptAnyServerCertificateValidator`): no analyzer
  detects it in every case, but the skill's scanner does.
- Databases: `Encrypt=True/Strict` (SQL Server), `SSL Mode=VerifyFull` (PostgreSQL)
  ([databases.md](databases.md#encryption-in-transit-and-at-rest)).

## Post-quantum cryptography in .NET 10

.NET 10 includes `MLKem` (FIPS 203, key exchange) and the signature algorithms `MLDsa`
(FIPS 204), `SlhDsa` (FIPS 205) and `CompositeMLDsa`. `MLDsa`, `SlhDsa` and `CompositeMLDsa` are
experimental (`SYSLIB5006`). They require OpenSSL 3.5+ or Windows CNG with PQC support: always check
`IsSupported`.

```csharp
public static class PostQuantumCheck
{
    public static string Describe() => MLKem.IsSupported
        ? "ML-KEM available on this platform"
        : "ML-KEM not available: requires OpenSSL 3.5+ or Windows CNG with PQC";

    public static byte[]? NewMlKem768PublicKey()
    {
        if (!MLKem.IsSupported)
        {
            return null;
        }

        using MLKem key = MLKem.GenerateKey(MLKemAlgorithm.MLKem768);
        return key.ExportEncapsulationKey();
    }
}
```

Use them for **crypto agility** (planning the migration of long-lived data), not to
replace TLS or Identity today.
