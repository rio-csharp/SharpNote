using MediatR;

namespace SharpNote.Application.Common.Messaging;

public interface ICommand<out TResult> : IRequest<TResult>;
