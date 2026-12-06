using SpendWise.Domain.Enums;


namespace SpendWise.Application.DTOs
{
    public sealed record CategoryBreakdownDto
    (
         Guid CategoryId,
         string CategoryName,
         TransactionTypes TransactionType,
         decimal TotalAmount
    );
}
