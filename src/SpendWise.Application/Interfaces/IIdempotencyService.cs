
using SpendWise.Application.Common.Idempotency;

namespace SpendWise.Application.Interfaces
{
    public interface IIdempotencyService
    {
        Task<IdempotencyResult> StartOrGetAsync(
            Guid userId,
            string key,
            string requestHash,
            CancellationToken cancellationToken = default
            );


        Task CompleteRequestAsync(
            Guid userId,
            string key,
            string responseBody,
            int httpStatusCode,
            CancellationToken cancellationToken = default
            );

    }
}
