using SharpNote.Application.Ai;
using SharpNote.Infrastructure.Ai;

namespace SharpNote.Infrastructure.Tests.Ai;

public class AiOptionsPostConfigureTests
{
    [Fact]
    public void Placeholder_resolves_from_environment_variable()
    {
        var postConfigure = new AiOptionsPostConfigure(name => name == "DeepSeek_API_Key" ? "sk-secret" : null);
        var options = new AiOptions { ApiKey = "${DeepSeek_API_Key}" };

        postConfigure.PostConfigure(null, options);

        Assert.Equal("sk-secret", options.ApiKey);
    }

    [Fact]
    public void Missing_environment_variable_resolves_to_empty_string()
    {
        var postConfigure = new AiOptionsPostConfigure(_ => null);
        var options = new AiOptions { ApiKey = "${Missing_API_Key}" };

        postConfigure.PostConfigure(null, options);

        Assert.Equal("", options.ApiKey);
    }

    [Fact]
    public void Plaintext_api_key_is_preserved()
    {
        var postConfigure = new AiOptionsPostConfigure(_ => "should-not-be-used");
        var options = new AiOptions { ApiKey = "sk-plaintext" };

        postConfigure.PostConfigure(null, options);

        Assert.Equal("sk-plaintext", options.ApiKey);
    }
}
