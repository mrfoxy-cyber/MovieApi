using System.Reflection;
using MovieAPI.Contracts.Services;
using MovieAPI.Core.DomainContracts;

namespace MovieAPI.Services;

// DispatchProxy intercepts calls made through IMovieService.
public class MovieServiceInterceptor : DispatchProxy
{
    private static readonly InterfaceMapping MovieServiceMethods = typeof(MovieService).GetInterfaceMap(typeof(IMovieService));
    private IMovieService service = null!;
    private IUnitOfwork unitOfWork = null!;

    public static IMovieService Create(IUnitOfwork unitOfWork)
    {
        var service = Create<IMovieService, MovieServiceInterceptor>();
        var interceptor = (MovieServiceInterceptor)service;
        interceptor.unitOfWork = unitOfWork;
        interceptor.service = new MovieService(unitOfWork);
        return service;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        // DispatchProxy supplies the interface method. The attribute lives on its implementation.
        int index = Array.IndexOf(MovieServiceMethods.InterfaceMethods, targetMethod);
        var implementationMethod = MovieServiceMethods.TargetMethods[index];
        object? CallService() => implementationMethod.Invoke(service, BindingFlags.DoNotWrapExceptions, null, args, null);

        if (!implementationMethod.IsDefined(typeof(UnitOfWorkAttribute)))
            return CallService();

        if (targetMethod.ReturnType != typeof(Task<bool>))
            throw new InvalidOperationException($"[UnitOfWork] requires {targetMethod.Name} to return Task<bool>.");

        return unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            bool changed = await (Task<bool>)CallService()!;
            if (changed) await unitOfWork.SaveChangesAsync();
            return changed;
        });
    }
}
