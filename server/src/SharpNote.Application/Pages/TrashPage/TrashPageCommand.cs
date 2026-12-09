using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Pages.TrashPage;

public sealed record TrashPageCommand(Guid PageId) : ICommand<Result>;
