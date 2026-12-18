using FluentValidation;

namespace SharpNote.Application.Blocks.ApplyBlockOps;

public sealed class ApplyBlockOpsCommandValidator : AbstractValidator<ApplyBlockOpsCommand>
{
    public const int MaxOpsPerBatch = 500;
    public const int MaxTempIdLength = 64;

    public ApplyBlockOpsCommandValidator()
    {
        RuleFor(command => command.PageId).NotEmpty();

        RuleFor(command => command.Ops)
            .NotNull()
            .Must(ops => ops is not null && ops.Count > 0)
            .WithMessage("At least one block operation is required.")
            .Must(ops => ops is null || ops.Count <= MaxOpsPerBatch)
            .WithMessage($"A batch cannot contain more than {MaxOpsPerBatch} operations.");

        RuleForEach(command => command.Ops).NotNull().SetValidator(new BlockOpRequestValidator());
    }

    private sealed class BlockOpRequestValidator : AbstractValidator<BlockOpRequest>
    {
        public BlockOpRequestValidator()
        {
            RuleFor(op => op.Op)
                .NotEmpty()
                .Must(kind => kind is BlockOpNames.Insert or BlockOpNames.Update or BlockOpNames.Move or BlockOpNames.Delete)
                .WithMessage("Operation 'op' must be one of: insert, update, move, delete.");

            When(
                op => op.Op == BlockOpNames.Insert,
                () =>
                {
                    RuleFor(op => op.Type).NotEmpty();
                    RuleFor(op => op.Content).NotNull();
                    RuleFor(op => op.TempId)
                        .MaximumLength(MaxTempIdLength)
                        .Must(tempId => !Guid.TryParse(tempId, out _))
                        .WithMessage("TempId must not be a GUID.")
                        .When(op => !string.IsNullOrWhiteSpace(op.TempId));
                }
            );

            When(
                op => op.Op == BlockOpNames.Update,
                () =>
                {
                    RuleFor(op => op.BlockId).NotEmpty();
                    RuleFor(op => op.Content).NotNull();
                    RuleFor(op => op.BaseVersion).NotNull().GreaterThanOrEqualTo(1);
                }
            );

            When(
                op => op.Op is BlockOpNames.Move or BlockOpNames.Delete,
                () =>
                {
                    RuleFor(op => op.BlockId).NotEmpty();
                    RuleFor(op => op.BaseVersion).GreaterThanOrEqualTo(1).When(op => op.BaseVersion is not null);
                }
            );
        }
    }
}
