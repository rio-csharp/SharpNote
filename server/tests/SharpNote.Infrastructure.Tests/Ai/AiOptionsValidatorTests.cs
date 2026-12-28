using SharpNote.Application.Ai;
using SharpNote.Infrastructure.Ai;

namespace SharpNote.Infrastructure.Tests.Ai;

public sealed class AiOptionsValidatorTests
{
    private readonly AiOptionsValidator _validator = new();

    [Fact]
    public void Disabled_default_options_succeed()
    {
        var result = _validator.Validate(null, new AiOptions());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Enabled_without_model_or_api_key_still_allows_startup()
    {
        var result = _validator.Validate(
            null,
            new AiOptions
            {
                Enabled = true,
                Model = "",
                ApiKey = "",
            }
        );

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Non_positive_max_tool_iterations_fails()
    {
        var result = _validator.Validate(null, new AiOptions { MaxToolIterations = 0 });

        Assert.True(result.Failed);
    }

    [Fact]
    public void Negative_max_output_tokens_fails()
    {
        var result = _validator.Validate(null, new AiOptions { MaxOutputTokens = -1 });

        Assert.True(result.Failed);
    }

    [Fact]
    public void Zero_max_output_tokens_succeeds()
    {
        var result = _validator.Validate(null, new AiOptions { MaxOutputTokens = 0 });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Invalid_base_url_fails()
    {
        var result = _validator.Validate(null, new AiOptions { BaseUrl = "not-a-uri" });

        Assert.True(result.Failed);
    }
}
