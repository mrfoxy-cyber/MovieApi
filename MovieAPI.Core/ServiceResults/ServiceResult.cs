namespace MovieAPI.Core.ServiceResults;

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
}

public sealed class ServiceResult<T> : IServiceResult
{
    public T? Value { get; }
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

    public static ServiceResult<T> Failure(ServiceError error, string message, string? field = null)
        => new(default, error, message, field);
}
