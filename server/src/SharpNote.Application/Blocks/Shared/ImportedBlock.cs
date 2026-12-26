namespace SharpNote.Application.Blocks.Shared;

public sealed record ImportedBlock(string Type, string ContentJson, string PlainText, IReadOnlyList<ImportedBlock> Children);
