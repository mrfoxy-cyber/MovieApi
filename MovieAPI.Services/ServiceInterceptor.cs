using System.Reflection;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.Errors;

namespace MovieAPI.Services;

/// <summary>Routes methods marked <c>[UnitOfWork]</c> through a transaction. Reads call the service directly.</summary>
/// <remarks>Only calls through the service interface trigger interception.</remarks>
public class ServiceInterceptor<TService> : DispatchProxy where TService : class
{
    private delegate object? Operation(ServiceInterceptor<TService> proxy, object?[]? args);

    private IReadOnlyDictionary<MethodInfo, Operation> operations = null!;
    private Func<IUnitOfwork, TService> create = null!;
    private TService service = null!;
    private IUnitOfwork work = null!;

    internal static TService Wrap<TImplementation>(Func<IUnitOfwork, TImplementation> factory, IUnitOfwork work)
        where TImplementation : class, TService
    {
        var wrapped = Create<TService, ServiceInterceptor<TService>>();
        var proxy = (ServiceInterceptor<TService>)(object)wrapped;
        proxy.operations = Dispatch<TImplementation>.Operations;
        proxy.create = factory;
        proxy.service = factory(work);
        proxy.work = work;
        return wrapped;
    }

    /// <summary>Dispatch through the interface map prepared when the service was wrapped.</summary>
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        operations[targetMethod ?? throw new ArgumentNullException(nameof(targetMethod))](this, args);

    // Cache open invokers only. Neither the service nor its scoped unit of work belongs in this cache.
    private static class Dispatch<TImplementation>
    {
        internal static readonly Dictionary<MethodInfo, Operation> Operations = Build();

        private static Dictionary<MethodInfo, Operation> Build()
        {
            var map = typeof(TImplementation).GetInterfaceMap(typeof(TService));
            var handlers = new Dictionary<MethodInfo, Operation>();
            for (var i = 0; i < map.InterfaceMethods.Length; i++)
                handlers.Add(map.InterfaceMethods[i], Bind(map.TargetMethods[i]));
            return handlers;
        }
    }

    private static Operation Bind(MethodInfo method)
    {
        var invoke = MethodInvoker.Create(method);
        if (!method.IsDefined(typeof(UnitOfWorkAttribute)))
            return (proxy, args) => invoke.Invoke(proxy.service, args.AsSpan());

        var task = method.ReturnType;
        if (!task.IsGenericType || task.GetGenericTypeDefinition() != typeof(Task<>) ||
            task.GenericTypeArguments[0] is not { IsGenericType: true } result ||
            result.GetGenericTypeDefinition() != typeof(ServiceResult<>))
            throw new InvalidOperationException($"[UnitOfWork] requires {method.Name} to return Task<ServiceResult<T>>.");

        return typeof(ServiceInterceptor<TService>)
            .GetMethod(nameof(RunInTransactionAsync), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(result.GenericTypeArguments).CreateDelegate<Operation>(invoke);
    }

    /// <summary>Run the service, save pending edits on success and complete the result before commit.</summary>
    /// <remarks>Map business failures only after the unit of work has rolled back the operation.</remarks>
    private static async Task<ServiceResult<T>> RunInTransactionAsync<T>(
        MethodInvoker invoke, ServiceInterceptor<TService> proxy, object?[]? args)
    {
        try
        {
            return await proxy.work.ExecuteWriteAsync<T>(async work =>
            {
                var service = ReferenceEquals(work, proxy.work) ? proxy.service : proxy.create(work);
                var result = await (Task<ServiceResult<T>>)invoke.Invoke(service, args.AsSpan())!;
                if (!result.IsSuccess) return result;

                var saved = work.HasPendingChanges() ? await work.SaveChangesAsync() : 0;
                await result.CompleteAfterSaveAsync(saved);
                return result;
            });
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
}
