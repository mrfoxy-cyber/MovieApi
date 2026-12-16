namespace MovieAPI.Contracts.ServiceResults;

public enum ServiceError
{
    NotFound,
    Validation,
    Conflict
}

// Services describe an outcome; controllers choose the HTTP response.
public interface IServiceResult
{
    bool IsSuccess { get; }
    Task CompleteAfterSaveAsync(int savedEntries);
    IServiceResult AsFailure(ServiceError error, string message, string? field);
}

public sealed class ServiceResult<T> : IServiceResult
{
    private Func<int, Task<T>>? createValueAfterSave;
    public T? Value { get; private set; }
    public ServiceError? Error { get; }
    public string? Message { get; }
    public string? Field { get; }
    public bool IsSuccess => Error is null;

    private ServiceResult(T? value, ServiceError? error, string? message, string? field)
    {
        Value = value;
        Error = error;
        Message = message;
        Field = field;
    }

    public static ServiceResult<T> Success(T value) => new(value, null, null, null);

    // The interceptor calls the factory after EF has populated database-generated values.
    public static ServiceResult<T> SuccessAfterSave(Func<T> createValue) =>
        SuccessAfterSave(_ => Task.FromResult(createValue()));

    public static ServiceResult<T> SuccessAfterSave(Func<int, Task<T>> createValue) =>
        new(default, null, null, null) { createValueAfterSave = createValue };

    IServiceResult IServiceResult.AsFailure(ServiceError error, string message, string? field) =>
        Failure(error, message, field);

    async Task IServiceResult.CompleteAfterSaveAsync(int savedEntries)
    {
        if (createValueAfterSave is null) return;
        Value = await createValueAfterSave(savedEntries);
        createValueAfterSave = null;
    }

    public static ServiceResult<T> Failure(ServiceError error, string message, string? field = null)
        => new(default, error, message, field);
}
