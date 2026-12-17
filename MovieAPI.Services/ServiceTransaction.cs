using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

/// <summary>Coordinates a marked service method with the unit of work that runs each attempt.</summary>
internal static class ServiceTransaction
{
    /// <summary>Run the service, save pending edits on success and complete the result before commit.</summary>
    /// <remarks>Map business exceptions to failures. A surrounding operation still has to roll back.</remarks>
    internal static async Task<ServiceResult<T>> RunAsync<T>(
        IUnitOfwork work, Func<IUnitOfwork, Task<ServiceResult<T>>> call)
    {
        try
        {
            return await work.ExecuteWriteAsync(scope => InvokeAndSaveAsync(scope, call));
        }
        catch (BusinessRuleValidationException ex)
        {
            return ServiceResult<T>.Failure(ServiceError.Validation, ex.Message, ex.Field, ex.Errors);
        }
        catch (BusinessRuleConflictException ex)
        {
            return ServiceResult<T>.Failure(ServiceError.Conflict, ex.Message, ex.Field, ex.Errors);
        }
    }

    private static async Task<ServiceResult<T>> InvokeAndSaveAsync<T>(
        IUnitOfwork scope, Func<IUnitOfwork, Task<ServiceResult<T>>> call)
    {
        var result = await call(scope);
        if (!result.IsSuccess) return result;

        var saved = scope.HasPendingChanges() ? await scope.SaveChangesAsync() : 0;
        await result.CompleteAfterSaveAsync(saved);
        return result;
    }
}
