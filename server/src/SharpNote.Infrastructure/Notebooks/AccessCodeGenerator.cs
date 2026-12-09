using System.Security.Cryptography;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Notebooks;

internal sealed class AccessCodeGenerator : IAccessCodeGenerator
{
    public AccessCode Generate() =>
        AccessCode.Parse(RandomNumberGenerator.GetString(NotebookAccessCodeFormat.Alphabet, NotebookAccessCodeFormat.Length));
}
