using Core.WebApi.Http;
using JasperFx;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Orders.Api.Payments;

namespace Orders.Api;

public class ApiExceptionHandler(IProblemDetailsService problemDetails): IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var status = exception switch
        {
            ConcurrencyException => StatusCodes.Status412PreconditionFailed,
            PreconditionRequiredException => StatusCodes.Status428PreconditionRequired,
            KeyNotFoundException => StatusCodes.Status404NotFound,
            InvalidOperationException => StatusCodes.Status409Conflict,
            ArgumentException => StatusCodes.Status400BadRequest,
            GatewayException => StatusCodes.Status502BadGateway,
            _ => (int?)null
        };

        if (status == null)
            return false;

        context.Response.StatusCode = status.Value;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails { Status = status, Detail = exception.Message },
            Exception = exception
        });
    }
}
