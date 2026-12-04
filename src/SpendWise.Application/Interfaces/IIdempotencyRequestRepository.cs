
using SpendWise.Domain.Entities;

namespace SpendWise.Application.Interfaces
{
    public interface IIdempotencyRequestRepository
    {
        void Add(IdempotencyRequest request);

        Task<IdempotencyRequest?> GetByKeyAsync(Guid userId,
            string key,
            CancellationToken cancellationToken = default);
    }
}
