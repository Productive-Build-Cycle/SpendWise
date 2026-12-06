using SpendWise.Application.Common.Idempotency;
using SpendWise.Application.Interfaces;
using SpendWise.Application.Common.Exceptions;
using SpendWise.Domain.Enums;
using SpendWise.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SpendWise.Infrastructure.Persistence.Repositories
{
    public class IdempotencyService : IIdempotencyService
    {
        private readonly ApplicationDbContext _dbContext;
        private readonly IIdempotencyRequestRepository _idempotencyRepository;

        public IdempotencyService(ApplicationDbContext dbContext,
            IIdempotencyRequestRepository idempotencyRepository)
        {
            _dbContext = dbContext;
            _idempotencyRepository = idempotencyRepository;
        }
        public async Task<IdempotencyResult> StartOrGetAsync(
            Guid userId,
            string key,
            string requestHash,
            CancellationToken cancellationToken = default
            )
        {
            var existingRequest = await _idempotencyRepository.GetByKeyAsync(
                userId, key, cancellationToken);

            if (existingRequest != null &&
                existingRequest.RequestHash != requestHash)
            {
                throw new ConflictException(
                    "The idempotency key was already used with a different request");
            }
            if (existingRequest != null &&
                existingRequest.Status == IdempotencyStatus.Completed)
            {
                return new IdempotencyResult(
                    IdempotencyRequestState.Completed,
                    existingRequest.ResponseBody,
                    existingRequest.HttpStatusCode
                    );
            }
            if (existingRequest != null &&
                existingRequest.Status == IdempotencyStatus.InProgress)
            {
                return new IdempotencyResult(
                    IdempotencyRequestState.InProgress,
                    null,
                    null
                    );
            }
            if (existingRequest == null)
            {
                var newRequest = new IdempotencyRequest(
                    userId, key, requestHash
                    );
                _idempotencyRepository.Add(newRequest);
                try
                {
                    await _dbContext.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException ex) when (
                ex.InnerException is PostgresException postgresException &&
                postgresException.SqlState == PostgresErrorCodes.UniqueViolation &&
                postgresException.ConstraintName == "IX_IdempotencyRequests_UserId_Key")
                {
                    _dbContext.Entry(newRequest).State = EntityState.Detached;

                    var duplicateRequest = await _idempotencyRepository.GetByKeyAsync(
                        userId, key, cancellationToken);

                    if (duplicateRequest == null)
                    {
                        throw;
                    }
                    if (duplicateRequest.RequestHash != requestHash)
                    {
                        throw new ConflictException(
                            "The idempotency key was already used with a different request");
                    }
                    if (duplicateRequest.Status == IdempotencyStatus.Completed)
                    {
                        return new IdempotencyResult(
                            IdempotencyRequestState.Completed,
                            duplicateRequest.ResponseBody,
                            duplicateRequest.HttpStatusCode);
                    }
                    if (duplicateRequest.Status == IdempotencyStatus.InProgress)
                    {
                        return new IdempotencyResult(
                            IdempotencyRequestState.InProgress,
                            null,
                            null);
                    }
                    throw new InvalidOperationException(
                        $"Unknown idempotency request status: {duplicateRequest.Status}");
                }

                return new IdempotencyResult(
                    IdempotencyRequestState.New,
                    null,
                    null
                    );
            }
            throw new InvalidOperationException(
                $"Unknown idempotency request status: {existingRequest.Status}");
        }

        public async Task CompleteRequestAsync(

            Guid userId,
            string key,
            string responseBody,
            int httpStatusCode,
            CancellationToken cancellationToken)
        {
            var existingRequest = await _idempotencyRepository.GetByKeyAsync(
                userId, key, cancellationToken);

            if (existingRequest == null)
            {
                throw new InvalidOperationException(
                    "Idempotency request was not found");
            }
            existingRequest.MarkAsCompleted(responseBody, httpStatusCode);

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

    }
}
