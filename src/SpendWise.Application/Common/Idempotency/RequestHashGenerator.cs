using System.Security.Cryptography;
using System.Text.Json;
using System.Text;


namespace SpendWise.Application.Common.Idempotency
{
    public class RequestHashGenerator
    {
        public static string Generate(object requestData)
        {
            var json = JsonSerializer.Serialize(requestData);
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
            return Convert.ToHexString(bytes);
        }
    }
}
