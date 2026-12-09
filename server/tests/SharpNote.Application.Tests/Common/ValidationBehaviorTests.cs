using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Behaviors;
using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Tests.Common;

public class ValidationBehaviorTests
{
    [Fact]
    public async Task Invalid_request_returns_a_validation_result_and_skips_the_handler()
    {
        var validator = new InlineValidator<TestRequest>();
        validator.RuleFor(request => request.Name).NotEmpty().WithMessage("Name is required.");

        var behavior = new ValidationBehavior<TestRequest, Result<TestResponse>>([validator]);
        var nextCalled = false;

        var result = await behavior.Handle(
            new TestRequest(string.Empty),
            _ =>
            {
                nextCalled = true;
                return Task.FromResult(Result.Success(new TestResponse()));
            },
            CancellationToken.None
        );

        Assert.False(nextCalled);
        Assert.Equal("validation_error", result.Error!.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
        Assert.Contains("Name", result.Error.Message);
    }

    [Fact]
    public async Task A_plain_result_response_also_carries_the_validation_error()
    {
        var validator = new InlineValidator<TestRequest>();
        validator.RuleFor(request => request.Name).NotEmpty();

        var behavior = new ValidationBehavior<TestRequest, Result>([validator]);
        var nextCalled = false;

        var result = await behavior.Handle(
            new TestRequest(string.Empty),
            _ =>
            {
                nextCalled = true;
                return Task.FromResult(Result.Success());
            },
            CancellationToken.None
        );

        Assert.False(nextCalled);
        Assert.Equal("validation_error", result.Error!.Code);
    }

    [Fact]
    public async Task Valid_request_invokes_the_handler()
    {
        var validator = new InlineValidator<TestRequest>();
        validator.RuleFor(request => request.Name).NotEmpty();

        var behavior = new ValidationBehavior<TestRequest, Result<TestResponse>>([validator]);
        var nextCalled = false;

        var result = await behavior.Handle(
            new TestRequest("note"),
            _ =>
            {
                nextCalled = true;
                return Task.FromResult(Result.Success(new TestResponse()));
            },
            CancellationToken.None
        );

        Assert.True(nextCalled);
        Assert.True(result.IsSuccess);
    }

    private sealed record TestRequest(string Name);

    private sealed record TestResponse;
}
