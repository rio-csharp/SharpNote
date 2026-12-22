using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.DeletePage;

public sealed record DeletePageCommand(Guid PageId, DateTimeOffset ExpectedTrashedAtUtc) : ICommand<Result>;
