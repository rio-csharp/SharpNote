using System.Buffers.Binary;
using System.Security.Cryptography;
using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Infrastructure.Auth;

internal sealed class PasswordHasher : IPasswordHasher
{
    private const byte FormatMarkerV3 = 0x01;
    private const int PrfHmacSha1 = 0;
    private const int PrfHmacSha256 = 1;
    private const int PrfHmacSha512 = 2;
    private const int SaltSize = 16;
    private const int SubkeySize = 32;
    private const int HeaderSize = 13;
    private const int DefaultPbkdf2Iterations = 210_000;

    private readonly int _iterations;
    private readonly string _dummyHash;

    public PasswordHasher()
        : this(DefaultPbkdf2Iterations) { }

    internal PasswordHasher(int iterations)
    {
        _iterations = iterations;
        _dummyHash = Hash("DummyPassword");
    }

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var subkey = Rfc2898DeriveBytes.Pbkdf2(password, salt, _iterations, HashAlgorithmName.SHA512, SubkeySize);

        var output = new byte[HeaderSize + SaltSize + SubkeySize];
        output[0] = FormatMarkerV3;
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(1, 4), PrfHmacSha512);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(5, 4), (uint)_iterations);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(9, 4), SaltSize);
        salt.CopyTo(output.AsSpan(HeaderSize, SaltSize));
        subkey.CopyTo(output.AsSpan(HeaderSize + SaltSize, SubkeySize));

        return Convert.ToBase64String(output);
    }

    public bool Verify(string password, string passwordHash, out bool needsRehash)
    {
        needsRehash = false;
        if (password is null || string.IsNullOrEmpty(passwordHash))
        {
            return false;
        }

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(passwordHash);
        }
        catch (FormatException)
        {
            return false;
        }

        if (decoded.Length < HeaderSize || decoded[0] != FormatMarkerV3)
        {
            return false;
        }

        var prf = (int)BinaryPrimitives.ReadUInt32BigEndian(decoded.AsSpan(1, 4));
        var iterCount = (int)BinaryPrimitives.ReadUInt32BigEndian(decoded.AsSpan(5, 4));
        var saltLength = (int)BinaryPrimitives.ReadUInt32BigEndian(decoded.AsSpan(9, 4));

        if (iterCount <= 0 || saltLength < SaltSize || decoded.Length < HeaderSize + saltLength)
        {
            return false;
        }

        var subkeyLength = decoded.Length - HeaderSize - saltLength;
        if (subkeyLength < SaltSize)
        {
            return false;
        }

        var algorithm = prf switch
        {
            PrfHmacSha1 => HashAlgorithmName.SHA1,
            PrfHmacSha256 => HashAlgorithmName.SHA256,
            PrfHmacSha512 => HashAlgorithmName.SHA512,
            _ => default,
        };
        if (algorithm == default)
        {
            return false;
        }

        var salt = decoded.AsSpan(HeaderSize, saltLength);
        var expectedSubkey = decoded.AsSpan(HeaderSize + saltLength, subkeyLength);
        var actualSubkey = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterCount, algorithm, subkeyLength);

        if (!CryptographicOperations.FixedTimeEquals(actualSubkey, expectedSubkey))
        {
            return false;
        }

        needsRehash = prf != PrfHmacSha512 || iterCount < _iterations;
        return true;
    }

    public void VerifyDummy(string password) => Verify(password, _dummyHash, out _);
}
