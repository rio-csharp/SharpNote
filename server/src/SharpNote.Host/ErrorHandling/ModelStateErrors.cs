using Microsoft.AspNetCore.Mvc.ModelBinding;
using SharpNote.Application.Common.Errors;

namespace SharpNote.Host.ErrorHandling;

internal static class ModelStateErrors
{
    private const string DefaultMessage = "The request body is invalid.";

    public static Error ToValidationError(ModelStateDictionary modelState)
    {
        var details = modelState
            .SelectMany(entry => entry.Value?.Errors.Select(error => Format(entry.Key, error)) ?? [])
            .ToList();

        if (details.Count == 0)
        {
            return Error.Validation("validation_error", DefaultMessage);
        }

        return Error.Validation("validation_error", string.Join("; ", details));
    }

    private static string Format(string key, ModelError error)
    {
        if (string.IsNullOrWhiteSpace(error.ErrorMessage))
        {
            return key;
        }

        return $"{key}: {error.ErrorMessage}";
    }
}
