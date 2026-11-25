using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Notebooks.VerifyNotebookAccessCode;

public sealed record VerifyNotebookAccessCodeCommand(string UserName, string Slug, string Code) : ICommand<Result>;
