using Microsoft.AspNetCore.Http;

namespace Lattice.Server;

internal static class OpenAiError
{
    public static IResult BadRequest(string message) =>
        Results.BadRequest(new
        {
            error = new
            {
                message,
                type = "invalid_request_error",
                param = (string?)null,
                code = (string?)null
            }
        });
}
