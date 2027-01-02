using FSH.Framework.Core.Exceptions;
using Microsoft.AspNetCore.Diagnostics;

namespace FSH.Starter.Api;

// Preserve localized validation and domain errors. Never serialize raw runtime exceptions.
internal sealed class ProductionExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        int status = exception switch
        {
            FluentValidation.ValidationException => 0,
            CustomException domain when (int)domain.StatusCode < 500 => 0,
            LocalizedUnauthorizedAccessException or LocalizedKeyNotFoundException => 0,
            UnauthorizedAccessException => 401,
            KeyNotFoundException => 404,
            BadHttpRequestException bad => bad.StatusCode,
            _ => 500
        };
        if (status == 0)
        {
            return false;
        }

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = status,
            Title = Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status),
            Extensions = { ["traceId"] = httpContext.TraceIdentifier }
        }, cancellationToken).ConfigureAwait(false);
        return true;
    }
}
