using System.Reflection;
using MovieAPI.Contracts.Repositories;
using MovieAPI.Contracts.ServiceResults;
using MovieAPI.Contracts.Services;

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
            .GetMethod(nameof(DispatchWriteAsync), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(result.GenericTypeArguments).CreateDelegate<Operation>(invoke);
    }

    private static Task<ServiceResult<T>> DispatchWriteAsync<T>(
        MethodInvoker invoke, ServiceInterceptor<TService> proxy, object?[]? args) =>
        ServiceTransaction.RunAsync<T>(proxy.work, scope =>
            (Task<ServiceResult<T>>)invoke.Invoke(proxy.ServiceFor(scope), args.AsSpan())!);

    private TService ServiceFor(IUnitOfwork scope) =>
        ReferenceEquals(scope, work) ? service : create(scope);
}
