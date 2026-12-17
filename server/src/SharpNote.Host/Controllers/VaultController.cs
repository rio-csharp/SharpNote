using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Vault;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/vault")]
[Tags("Vault")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class VaultController(ISender sender) : ControllerBase
{
    [HttpGet("status")]
    [ProducesResponseType<VaultStatusResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<VaultStatusResponse>> Status(CancellationToken cancellationToken = default) =>
        sender.Send(new GetVaultStatusQuery(), cancellationToken).ToActionResult(this);

    [HttpPost("setup")]
    [ProducesResponseType<VaultStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<VaultStatusResponse>> Setup(VaultPassphraseRequest request, CancellationToken cancellationToken = default) =>
        sender.Send(new SetupVaultCommand(request.Passphrase), cancellationToken).ToActionResult(this);

    [HttpPost("unlock")]
    [ProducesResponseType<VaultStatusResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<VaultStatusResponse>> Unlock(VaultPassphraseRequest request, CancellationToken cancellationToken = default) =>
        sender.Send(new UnlockVaultCommand(request.Passphrase), cancellationToken).ToActionResult(this);

    [HttpPost("lock")]
    [ProducesResponseType<VaultStatusResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<VaultStatusResponse>> Lock(CancellationToken cancellationToken = default) =>
        sender.Send(new LockVaultCommand(), cancellationToken).ToActionResult(this);

    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Reset(CancellationToken cancellationToken = default) =>
        sender.Send(new ResetVaultCommand(), cancellationToken).ToActionResult(this);
}

public sealed record VaultPassphraseRequest(string Passphrase);
