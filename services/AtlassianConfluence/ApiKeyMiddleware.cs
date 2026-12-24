using System.Security.Cryptography;
using System.Text;

namespace AtlassianConfluence;

public sealed class ApiKeyMiddleware(RequestDelegate next, string apiKey)
{
    private readonly byte[] _expected = SHA256.HashData(Encoding.UTF8.GetBytes(apiKey));

    public async Task InvokeAsync(HttpContext context)
    {
        var supplied = context.Request.Headers["X-Api-Key"].ToString();
        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(supplied));
        if (string.IsNullOrEmpty(supplied) || !CryptographicOperations.FixedTimeEquals(actual, _expected))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        await next(context);
    }
}
