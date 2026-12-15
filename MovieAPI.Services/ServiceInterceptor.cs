using System.Reflection;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;
using MovieAPI.Core.ServiceResults;

using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

public class ServiceInterceptor<TService> : DispatchProxy where TService : class
{
    private static readonly MethodInfo TransactionMethod = typeof(ServiceInterceptor<TService>)
        .GetMethod(nameof(RunInTransactionAsync), BindingFlags.Instance | BindingFlags.NonPublic)!;
    private InterfaceMapping methods;
    private TService service = null!;
    private IUnitOfwork unitOfWork = null!;

    internal static TService Wrap(TService implementation, IUnitOfwork work)
    {
        var service = Create<TService, ServiceInterceptor<TService>>();
        var interceptor = (ServiceInterceptor<TService>)(object)service;
        interceptor.service = implementation;
        interceptor.unitOfWork = work;
        interceptor.methods = implementation.GetType().GetInterfaceMap(typeof(TService));
        return service;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        var index = Array.IndexOf(methods.InterfaceMethods, targetMethod);
        var method = methods.TargetMethods[index];
        if (!method.IsDefined(typeof(UnitOfWorkAttribute)))
            return method.Invoke(service, BindingFlags.DoNotWrapExceptions, null, args, null);

        var returnType = method.ReturnType;
        if (!returnType.IsGenericType || returnType.GetGenericTypeDefinition() != typeof(Task<>))
            throw new InvalidOperationException(ErrorMessages.UnitOfWorkRequiresTask(method.Name));

        return TransactionMethod.MakeGenericMethod(returnType.GetGenericArguments())
            .Invoke(this, BindingFlags.DoNotWrapExceptions, null, [method, args], null);
    }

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
            return (TResult)outcome.AsFailure(ServiceError.Validation, ex.Message, ex.Field);
        }
        catch (BusinessRuleConflictException ex) when (outcome is not null)
        {
            // The unit of work has rolled back before the controller receives a conflict.
            return (TResult)outcome.AsFailure(ServiceError.Conflict, ex.Message, ex.Field);
        }
    }

    private static bool ShouldSave<TResult>(TResult result) => result switch
    {
        null => false,
        bool changed => changed,
        IServiceResult outcome => outcome.IsSuccess,
        DeleteActorResult deletion => deletion == DeleteActorResult.Deleted,
        _ => true // An update that returns its DTO succeeded.
    };
}
