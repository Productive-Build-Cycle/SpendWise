
namespace SpendWise.Application.Common.Idempotency
{
    public class IdempotencyResult
    {
        public IdempotencyResult(
            IdempotencyRequestState state,
            string? responseBody,
            int? httpStatusCode)
        {
            State = state;
            ResponseBody = responseBody;
            HttpStatusCode = httpStatusCode;
        }

        public IdempotencyRequestState State { get; private set; }
        public string? ResponseBody { get; private set; }
        public int? HttpStatusCode { get; private set; }
    }
}
