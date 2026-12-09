using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.RestorePage;

public sealed record RestorePageCommand(Guid PageId) : ICommand<Result<PageResponse>>;
