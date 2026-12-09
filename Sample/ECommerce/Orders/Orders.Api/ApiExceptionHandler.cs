using Core.Projections;
using Core.WebApi.Http;
using JasperFx;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Orders.Api.CustomerOrders;
using Orders.Api.Payments;

namespace Orders.Api;

public class ApiExceptionHandler(IProblemDetailsService problemDetails, LongPollingDeadline longPolling): IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var status = exception switch
        {
            ConcurrencyException => StatusCodes.Status412PreconditionFailed,
            PreconditionRequiredException => StatusCodes.Status428PreconditionRequired,
            KeyNotFoundException => StatusCodes.Status404NotFound,
            ViewNotCaughtUpException => StatusCodes.Status503ServiceUnavailable,
            InvalidOperationException => StatusCodes.Status409Conflict,
            ArgumentException => StatusCodes.Status400BadRequest,
            GatewayException => StatusCodes.Status502BadGateway,
            _ => (int?)null
        };

        if (status == null)
            return false;

        context.Response.StatusCode = status.Value;
        if (exception is ViewNotCaughtUpException)
            context.Response.Headers.RetryAfter = Math.Max(1, (long)longPolling.Deadline.TotalSeconds).ToString();

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails { Status = status, Detail = exception.Message },
            Exception = exception
        });
    }
}
