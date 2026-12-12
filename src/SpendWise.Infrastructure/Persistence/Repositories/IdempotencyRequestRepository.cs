using Microsoft.EntityFrameworkCore;
using SpendWise.Application.Interfaces;
using SpendWise.Domain.Entities;

namespace SpendWise.Infrastructure.Persistence.Repositories
{
    public class IdempotencyRequestRepository : IIdempotencyRequestRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public IdempotencyRequestRepository(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }
        public void Add(IdempotencyRequest request)
        {
            _dbContext.IdempotencyRequests.Add(request);
        }
        public async Task<IdempotencyRequest?> GetByKeyAsync(Guid userId, string key,
            CancellationToken cancellationToken = default)
        {
            return await _dbContext.IdempotencyRequests
                .FirstOrDefaultAsync(i => i.UserId == userId &&
                i.Key == key, cancellationToken);
        }
    }
}
