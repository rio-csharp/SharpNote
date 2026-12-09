using Microsoft.AspNetCore.Mvc.ModelBinding;
using SharpNote.Application.Common.Errors;
using System.Text.Json;

namespace SharpNote.Host.ErrorHandling;

internal static class ModelStateErrors
{
    private const string DefaultMessage = "The request body is invalid.";
    private const string InvalidJsonValueMessage = "The request body contains an invalid value.";

    public static Error ToValidationError(ModelStateDictionary modelState)
    {
        var details = modelState
            .SelectMany(entry => entry.Value?.Errors.Select(error => Format(entry.Key, error)) ?? [])
            .Where(detail => !string.IsNullOrWhiteSpace(detail))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (details.Count == 0)
        {
            return Error.Validation("validation_error", DefaultMessage);
        }

        return Error.Validation("validation_error", string.Join("; ", details));
    }

    private static string Format(string key, ModelError error)
    {
        var message = error.Exception is JsonException || LooksLikeParserDetail(error.ErrorMessage)
            ? InvalidJsonValueMessage
            : error.ErrorMessage;

        if (string.IsNullOrWhiteSpace(message))
        {
            return key;
        }

        return string.IsNullOrWhiteSpace(key) ? message : $"{key}: {message}";
    }

    private static bool LooksLikeParserDetail(string? message)
        => !string.IsNullOrEmpty(message)
            && (message.Contains("JSON", StringComparison.OrdinalIgnoreCase)
                || message.Contains("System.", StringComparison.Ordinal)
                || message.Contains("Path:", StringComparison.Ordinal));
}
