using SpendWise.Domain.Common;
using SpendWise.Domain.Enums;
using SpendWise.Domain.Exceptions;

namespace SpendWise.Domain.Entities
{
    public class IdempotencyRequest : BaseEntity
    {
        public Guid UserId { get; private set; }

        public string Key { get; private set; } = null!;

        public string RequestHash { get; private set; } = null!;

        public string? ResponseBody { get; private set; }

        public IdempotencyStatus Status { get; private set; }

        public int? HttpStatusCode { get; private set; }

        private IdempotencyRequest()
        {

        }

        public IdempotencyRequest(Guid userId, string key, string requestHash)
        {
            if (userId == Guid.Empty)
            {
                throw new ArgumentException("User ID cannot be empty.", nameof(userId));
            }
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Idempotency key cannot be empty.", nameof(key));
            }
            if (string.IsNullOrWhiteSpace(requestHash))
            {
                throw new ArgumentException("Request hash cannot be empty.", nameof(requestHash));
            }

            UserId = userId;
            Key = key;
            RequestHash = requestHash;
            Status = IdempotencyStatus.InProgress;
        }

        public void MarkAsCompleted(string responseBody, int httpStatusCode)
        {
            if (string.IsNullOrWhiteSpace(responseBody))
            {
                throw new ArgumentException(
                    "Response body cannot be empty.", nameof(responseBody));
            }
            if (httpStatusCode < 100 || httpStatusCode > 599)
            {
                throw new ArgumentOutOfRangeException(nameof(httpStatusCode));
            }
            if (Status == IdempotencyStatus.Completed)
            {
                throw new InvalidOperationException(
                    "Idempotency request is already completed.");
            }
            ResponseBody = responseBody;
            HttpStatusCode = httpStatusCode;
            Status = IdempotencyStatus.Completed;

        }
    }
}
