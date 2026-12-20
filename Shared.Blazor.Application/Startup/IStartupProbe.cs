namespace Shared.Blazor.Application.Startup;

public enum Readiness { Waiting, Ready, Failed }

public interface IStartupProbe
{
    Task<Readiness> CheckAsync(CancellationToken cancellationToken);
}
