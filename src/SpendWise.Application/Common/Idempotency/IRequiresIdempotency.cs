
namespace SpendWise.Application.Common.Idempotency
{
    public interface IRequiresIdempotency
    {
        string IdempotencyKey { get; }
    }
}
