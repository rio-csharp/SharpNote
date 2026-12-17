using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media;
using SharpNote.Application.Media.UserStorage;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/storage/config")]
[Tags("Storage")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class StorageConfigController(ISender sender) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<UserStorageConfigResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<UserStorageConfigResponse>> Get(CancellationToken cancellationToken = default) =>
        sender.Send(new GetUserStorageConfigQuery(), cancellationToken).ToActionResult(this);

    [HttpPut]
    [ProducesResponseType<UserStorageConfigResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<UserStorageConfigResponse>> Update(
        UpdateUserStorageConfigRequest request,
        CancellationToken cancellationToken = default
    ) =>
        sender
            .Send(
                new UpsertUserStorageConfigCommand(
                    request.Enabled,
                    request.Endpoint,
                    request.Region,
                    request.Bucket,
                    request.AccessKeyId,
                    request.SecretAccessKey,
                    request.PublicBaseUrl,
                    request.ForcePathStyle
                ),
                cancellationToken
            )
            .ToActionResult(this);

    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Delete(CancellationToken cancellationToken = default) =>
        sender.Send(new DeleteUserStorageConfigCommand(), cancellationToken).ToActionResult(this);
}

public sealed record UpdateUserStorageConfigRequest(
    bool Enabled,
    string Endpoint,
    string Region,
    string Bucket,
    string AccessKeyId,
    string? SecretAccessKey,
    string? PublicBaseUrl,
    bool ForcePathStyle = true
);
