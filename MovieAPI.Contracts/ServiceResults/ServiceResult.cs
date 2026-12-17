using MovieAPI.Contracts.Validation;

namespace MovieAPI.Contracts.ServiceResults;

public enum ServiceError
{
    NotFound,
    Validation,
    Conflict
}

public interface IServiceResult
{
    bool IsSuccess { get; }
}

public sealed class ServiceResult<T> : IServiceResult
{
    private Func<int, Task<T>>? createValueAfterSave;
    public T? Value
    {
        get
        {
            if (!IsSuccess) throw new InvalidOperationException("A failed service result has no value.");
            if (createValueAfterSave is not null)
                throw new InvalidOperationException("The result is unavailable until the save completes.");
            return field;
        }
        private set;
    }

    public ServiceError? Error { get; private init; }
    public string? Message { get; private init; }
    public string? Field { get; private init; }
    public IReadOnlyDictionary<string, string[]>? Errors { get; private init; }
    public bool IsSuccess => Error is null;

    private ServiceResult() { }

    public static ServiceResult<T> Success(T value) => new() { Value = value };

    // ServiceTransaction calls the factory after EF has populated database-generated values.
    public static ServiceResult<T> SuccessAfterSave(Func<T> createValue) =>
        SuccessAfterSave(_ => Task.FromResult(createValue()));

    public static ServiceResult<T> SuccessAfterSave(Func<int, Task<T>> createValue) =>
        new() { createValueAfterSave = createValue ?? throw new ArgumentNullException(nameof(createValue)) };

    public async Task CompleteAfterSaveAsync(int savedEntries)
    {
        if (createValueAfterSave is null) return;
        Value = await createValueAfterSave(savedEntries);
        createValueAfterSave = null;
    }

    public static ServiceResult<T> Failure(ValidationError error) =>
        Failure(error is ConflictError ? ServiceError.Conflict : ServiceError.Validation, error.Message, error.Field);

    public static ServiceResult<T> InvalidInput(IReadOnlyList<ValidationError> errors)
    {
        if (errors.Count == 1) return Failure(errors[0]);
        var messages = errors.ByField();
        return new()
        {
            Error = ServiceError.Validation, Field = errors[0].Field, Errors = messages,
            Message = string.Join(" ", messages.Values.SelectMany(group => group))
        };
    }

    public static ServiceResult<T> NotFound(string message) => Failure(ServiceError.NotFound, message);

    public static ServiceResult<T> Failure(ServiceError error, string message, string? field = null,
        IReadOnlyDictionary<string, string[]>? errors = null)
        => new() { Error = error, Message = message, Field = field, Errors = errors };
}
