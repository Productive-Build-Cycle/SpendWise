

namespace SpendWise.Application.Common.Idempotency
{
    public enum IdempotencyRequestState
    {
        New = 1,
        InProgress = 2,
        Completed = 3
    }
}
