using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Logging;
using MovieAPI.Contracts.Diagnostics;
using MovieAPI.Contracts.Pagination;
using MovieAPI.Presentation.Responses;

namespace MovieAPI.Presentation.Controllers;

/// <summary>Time marked actions before response serialization. An action can override its controller's label.</summary>
public sealed class ControllerTimingFilter(ILoggerFactory factory) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var marker = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<LogTimeAttribute>();
        if (marker is null || context.ActionDescriptor is not ControllerActionDescriptor action)
        {
            await next();
            return;
        }

        var logger = factory.CreateLogger(action.ControllerTypeInfo.FullName!);
        var request = context.HttpContext.Request;
        var write = HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method)
            || HttpMethods.IsPatch(request.Method) || HttpMethods.IsDelete(request.Method);
        if (!logger.IsEnabled(LogLevel.Debug) && !(write && logger.IsEnabled(LogLevel.Information)))
        {
            await next();
            return;
        }

        var name = marker.Phase ?? action.ActionName;
        var start = Stopwatch.GetTimestamp();
        var executed = await next();
        var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (executed.Exception is { } error && !executed.ExceptionHandled)
        {
            logger.LogDebug("{Action} failed with {ExceptionType} after {ElapsedMs:F2} ms", name, error.GetType().Name, ms);
            return;
        }

        var status = (executed.Result as IStatusCodeActionResult)?.StatusCode ?? context.HttpContext.Response.StatusCode;
        var value = (executed.Result as ObjectResult)?.Value;
        var changed = write && status is >= 200 and < 300 && value is not MoviePatchResponse { PatchedFields.Length: 0 };
        // Query strings and bodies can contain personal data. Only include the path and selected result metadata.
        if (changed && executed.Result is CreatedAtActionResult created && created.RouteValues?["id"] is int id)
            logger.LogInformation("{Action} {Method} {Path} returned {StatusCode} in {ElapsedMs:F2} ms. Created ID {Id}",
                name, request.Method, request.Path.Value, status, ms, id);
        else if (value is IPagedResult page)
            logger.LogDebug("{Action} {Method} {Path} returned {StatusCode} in {ElapsedMs:F2} ms. Page {Page}, {Count} of {TotalItems} items",
                name, request.Method, request.Path.Value, status, ms, page.CurrentPage, page.Count, page.TotalItems);
        else
            logger.Log(changed ? LogLevel.Information : LogLevel.Debug,
                "{Action} {Method} {Path} returned {StatusCode} in {ElapsedMs:F2} ms",
                name, request.Method, request.Path.Value, status, ms);
    }
}
