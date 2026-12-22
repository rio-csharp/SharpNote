using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Media.DeleteMedia;

public sealed record DeleteMediaCommand(Guid Id) : IRequest<Result>;
