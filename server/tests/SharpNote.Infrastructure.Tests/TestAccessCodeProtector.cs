using Microsoft.Extensions.Options;
using SharpNote.Infrastructure.Notebooks;

namespace SharpNote.Infrastructure.Tests;

internal static class TestAccessCodeProtector
{
    public const string Key = "qxyCpllCGjdGSsXYl79eq3cDUMTIraYgJe0IkF9xGwk=";

    public const string OtherKey = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";

    public static AccessCodeProtector Create(string key = Key, string keyId = "default") =>
        new(Options.Create(new AccessCodeEncryptionOptions { KeyId = keyId, Key = key }));
}
