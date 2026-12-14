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

    private Task<TResult> RunInTransactionAsync<TResult>(MethodInfo method, object?[]? args)
    {
        return unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            var operation = (Task<TResult>)method.Invoke(service, BindingFlags.DoNotWrapExceptions, null, args, null)!;
            var result = await operation;
            if (!ShouldSave(result)) return result;

            var savedEntries = unitOfWork.HasPendingChanges() ? await unitOfWork.SaveChangesAsync() : 0;
            if (result is IServiceResult outcome)
                await outcome.CompleteAfterSaveAsync(savedEntries);
            return result;
        });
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
