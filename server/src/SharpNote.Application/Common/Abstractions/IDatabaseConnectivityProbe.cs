namespace SharpNote.Application.Common.Abstractions;

public interface IDatabaseConnectivityProbe
{
    Task<bool> CanConnectAsync(CancellationToken cancellationToken);
}
