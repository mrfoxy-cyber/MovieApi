using System.Reflection;
using MovieAPI.Contracts.Services;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

/// <summary>Routes methods marked <c>[UnitOfWork]</c> through a transaction and calls unmarked methods directly.</summary>
/// <remarks>
/// One proxy handles saving, result completion and error mapping across services. This keeps individual
/// methods focused on the operation, but the boundary depends on how they are called. Only calls through
/// the proxy trigger interception. A direct call between methods on the implementation bypasses it.
/// </remarks>
public class ServiceInterceptor<TService> : DispatchProxy where TService : class
{
    private static readonly MethodInfo TransactionMethod = typeof(ServiceInterceptor<TService>)
        .GetMethod(nameof(RunInTransactionAsync), BindingFlags.Instance | BindingFlags.NonPublic)!;
    private InterfaceMapping methods;
    private TService service = null!;
    private IUnitOfwork unitOfWork = null!;

    /// <summary>Cache the interface map for this implementation so the proxy can find attributes on the concrete method.</summary>
    internal static TService Wrap(TService implementation, IUnitOfwork work)
    {
        var service = Create<TService, ServiceInterceptor<TService>>();
        var interceptor = (ServiceInterceptor<TService>)(object)service;
        interceptor.service = implementation;
        interceptor.unitOfWork = work;
        interceptor.methods = implementation.GetType().GetInterfaceMap(typeof(TService));
        return service;
    }

    /// <summary>The proxy checks the implementation method for <c>[UnitOfWork]</c>. For a marked write, it calls ExecuteInTransactionAsync before invoking the service.</summary>
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        var index = Array.IndexOf(methods.InterfaceMethods, targetMethod);
        var method = methods.TargetMethods[index];
        if (!method.IsDefined(typeof(UnitOfWorkAttribute)))
            return method.Invoke(service, BindingFlags.DoNotWrapExceptions, null, args, null);

        var returnType = method.ReturnType;
        if (!returnType.IsGenericType || returnType.GetGenericTypeDefinition() != typeof(Task<>))
            throw new InvalidOperationException($"[UnitOfWork] requires {method.Name} to return Task<T>.");

        return TransactionMethod.MakeGenericMethod(returnType.GetGenericArguments())
            .Invoke(this, BindingFlags.DoNotWrapExceptions, null, [method, args], null);
    }

    /// <summary>The interceptor saves only successful results with pending changes. It completes the service result before the unit of work commits.</summary>
    /// <remarks>After rollback, the interceptor maps validation and conflict exceptions to failures for service results. The controller returns 400 for invalid input or 409 for a conflict.</remarks>
    private async Task<TResult> RunInTransactionAsync<TResult>(MethodInfo method, object?[]? args)
    {
        IServiceResult? outcome = null;
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                outcome = null;
                var operation = (Task<TResult>)method.Invoke(service, BindingFlags.DoNotWrapExceptions, null, args, null)!;
                var result = await operation;
                if (!ShouldSave(result)) return result;

                outcome = result as IServiceResult;
                var savedEntries = unitOfWork.HasPendingChanges() ? await unitOfWork.SaveChangesAsync() : 0;
                if (outcome is not null)
                    await outcome.CompleteAfterSaveAsync(savedEntries);
                return result;
            });
        }
        catch (ActorHasMoviesException) when (typeof(TResult) == typeof(DeleteActorResult))
        {
            return (TResult)(object)DeleteActorResult.HasMovies;
        }
        catch (BusinessRuleValidationException ex) when (outcome is not null)
        {
            return (TResult)outcome.AsFailure(ServiceError.Validation, ex.Message, ex.Field, ex.Errors);
        }
        catch (BusinessRuleConflictException ex) when (outcome is not null)
        {
            // The unit of work has rolled back before the controller receives a conflict.
            return (TResult)outcome.AsFailure(ServiceError.Conflict, ex.Message, ex.Field, ex.Errors);
        }
    }

    /// <summary>Interpret each service's result before asking the change tracker whether there is anything to persist.</summary>
    /// <remarks>
    /// A plain false means no deletion took place. A successful <c>ServiceResult&lt;bool&gt;</c> may contain
    /// false when existing details were replaced. Checking the wrapper's success flag prevents that update
    /// from being skipped. A rejected operation must return before leaving edits in the shared context.
    /// </remarks>
    private static bool ShouldSave<TResult>(TResult result) => result switch
    {
        null => false,
        bool changed => changed,
        IServiceResult outcome => outcome.IsSuccess,
        DeleteActorResult deletion => deletion == DeleteActorResult.Deleted,
        _ => true // An update that returns its DTO succeeded.
    };
}
