using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Xunit;

namespace MovieAPI.Tests.Endpoints;

internal sealed class ResponseContractFilter : IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        var result = Assert.IsAssignableFrom<IStatusCodeActionResult>(context.Result);
        var declared = context.ActionDescriptor.EndpointMetadata.OfType<ProducesResponseTypeAttribute>();
        var response = declared.SingleOrDefault(item => item.StatusCode == result.StatusCode);
        var action = context.ActionDescriptor.DisplayName;
        Assert.True(response is not null, $"{action} returned undeclared HTTP {result.StatusCode}.");

        var body = (context.Result as ObjectResult)?.Value;
        var actualType = body?.GetType() ?? typeof(void);
        Assert.True(response.Type.IsAssignableFrom(actualType),
            $"{action} returned {actualType.Name} for HTTP {result.StatusCode}, expected {response.Type.Name}.");
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}
