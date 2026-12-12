using MediatR;
using SpendWise.Application.Common.Idempotency;

namespace SpendWise.Application.Features.Commands.Accounts.Create;

public sealed record CreateAccountCommand(
    string AccountName,
    string AccountType,
    decimal OpeningBalance,
    decimal? CreditLimit,
    string IdempotencyKey
) : IRequest<Guid>, IRequiresIdempotency;