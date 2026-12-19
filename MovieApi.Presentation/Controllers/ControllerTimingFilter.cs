using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Logging;
using MovieAPI.ApiContracts.Pagination;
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
        using var fallback = Activity.Current is null ? new Activity(name).Start() : null;
        var start = Stopwatch.GetTimestamp();
        var executed = await next();
        var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var error = executed.ExceptionHandled ? null : executed.Exception;
        var status = error is null
            ? (executed.Result as IStatusCodeActionResult)?.StatusCode ?? context.HttpContext.Response.StatusCode
            : (int?)null;
        var value = (executed.Result as ObjectResult)?.Value;
        var changed = write && status is >= 200 and < 300 && value is not MoviePatchResponse { PatchedFields.Length: 0 };
        var level = changed ? LogLevel.Information : LogLevel.Debug;
        if (!logger.IsEnabled(level)) return;

        var (title, outcome) = status switch
        {
            null or >= 500 => ("Controller action failed", "Failed"),
            404 => ("Resource not found", "NotFound"),
            >= 400 => ("Request rejected", "Rejected"),
            201 => ("Resource created", "Succeeded"),
            _ => ("Controller action completed", "Succeeded")
        };
        var entry = new OperationLog(title, "Controller", action.ControllerTypeInfo.Name, name, outcome, ms)
        {
            { "Method", request.Method },
            { "Path", request.Path.Value },
            { "StatusCode", status }
        };
        if (error is not null) entry.Add("ExceptionType", error.GetType().Name);
        if (executed.Result is CreatedAtActionResult created && created.RouteValues?["id"] is int id)
            entry.Add("Id", id);
        if (value is IPagedResult page)
            AddPageInfo(page.CurrentPage, page.Count, page.TotalItems);
        else if (value is IPagedResponse response)
            AddPageInfo(response.CurrentPage, response.Count, response.TotalItems);
        logger.Log(level, new EventId(1000, "Controller"), entry, null, OperationLog.Format);

        void AddPageInfo(int currentPage, int count, int totalItems)
        {
            entry.Add("Page", currentPage);
            entry.Add("Count", count);
            entry.Add("TotalItems", totalItems);
        }
    }
}
