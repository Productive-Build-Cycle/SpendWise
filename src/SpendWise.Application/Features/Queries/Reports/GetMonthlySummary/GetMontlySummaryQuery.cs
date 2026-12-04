
using MediatR;

namespace SpendWise.Application.Features.Queries.Reports.GetMonthlySummery
{
    public sealed record GetMontlySummaryQuery(
        int year) : IRequest<IReadOnlyList<MontlySummaryResult>>;

}
