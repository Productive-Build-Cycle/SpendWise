using MediatR;
using SpendWise.Application.Common.Exceptions;
using SpendWise.Application.Common.Idempotency;
using SpendWise.Application.Interfaces;
using System.Text.Json;

namespace SpendWise.Application.Common.Idempotency
{
    public sealed class IdempotencyBehavior<TRequest, TResponse>
        : IPipelineBehavior<TRequest, TResponse>
        where TRequest : notnull
    {
        private readonly ICurrentUser _currentUser;
        private readonly IIdempotencyService _idempotencyService;
        private readonly ITransactionManager _transactionManager;
        public IdempotencyBehavior(ICurrentUser currentUser,
            IIdempotencyService idempotencyService,
            ITransactionManager transactionManager
            )
        {
            _currentUser = currentUser;
            _idempotencyService = idempotencyService;
            _transactionManager = transactionManager;
        }

        public async Task<TResponse> Handle(
            TRequest request,
            RequestHandlerDelegate<TResponse> next,
            CancellationToken cancellationToken)
        {
            if (request is not IRequiresIdempotency)
            {
                return await next();
            }
            var idempotentRequest = (IRequiresIdempotency)request;
            var idempotencyKey = idempotentRequest.IdempotencyKey;

            TResponse? response = default;

            await _transactionManager.ExecuteAsync(async ct =>
            {
                var userId = _currentUser.UserId;

                var requestHash = RequestHashGenerator.Generate(request);

                var idempotencyResult = await _idempotencyService.StartOrGetAsync(
                    userId,
                    idempotencyKey,
                    requestHash,
                    ct);

                if (idempotencyResult.State == IdempotencyRequestState.Completed)
                {
                    response = JsonSerializer.Deserialize<TResponse>(
                        idempotencyResult.ResponseBody!)!;

                    return;
                }
                if (idempotencyResult.State == IdempotencyRequestState.InProgress)
                {
                    throw new ConflictException("This request is currently being processed.");
                }

                if (idempotencyResult.State == IdempotencyRequestState.New)
                {
                    response = await next();

                    var responseBody = JsonSerializer.Serialize(response);
                    await _idempotencyService.CompleteRequestAsync(
                        userId,
                        idempotencyKey,
                        responseBody,
                        200,
                        ct);
                }
            }, cancellationToken);

            return response!;
        }
    }


}
