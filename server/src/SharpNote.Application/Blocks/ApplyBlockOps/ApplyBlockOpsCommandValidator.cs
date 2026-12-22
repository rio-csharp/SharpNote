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
                    RuleFor(op => op.ParentBlockId)
                        .Must(id => !string.IsNullOrWhiteSpace(id))
                        .WithMessage("ParentBlockId cannot be empty; use null for root.")
                        .When(op => op.ParentBlockId is not null);
                    RuleFor(op => op.AfterBlockId)
                        .Must(id => !string.IsNullOrWhiteSpace(id))
                        .WithMessage("AfterBlockId cannot be empty; use null for the first position.")
                        .When(op => op.AfterBlockId is not null);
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
                op => op.Op == BlockOpNames.Move,
                () =>
                {
                    RuleFor(op => op.BlockId).NotEmpty();
                    RuleFor(op => op.BaseVersion).NotNull().GreaterThanOrEqualTo(1);
                    RuleFor(op => op.ParentBlockId)
                        .Must(id => !string.IsNullOrWhiteSpace(id))
                        .WithMessage("ParentBlockId cannot be empty; use null for root.")
                        .When(op => op.ParentBlockId is not null);
                    RuleFor(op => op.AfterBlockId)
                        .Must(id => !string.IsNullOrWhiteSpace(id))
                        .WithMessage("AfterBlockId cannot be empty; use null for the first position.")
                        .When(op => op.AfterBlockId is not null);
                }
            );

            When(
                op => op.Op == BlockOpNames.Delete,
                () =>
                {
                    RuleFor(op => op.BlockId).NotEmpty();
                    RuleFor(op => op.BaseVersion).NotNull().GreaterThanOrEqualTo(1);
                }
            );
        }
    }
}
