using System.Diagnostics;
using System.Reflection;
using Microsoft.Extensions.Logging;
using MovieAPI.Contracts.Diagnostics;

namespace MovieAPI.Data.Transactions;

/// <summary>Only methods marked on the step interface are timed. Cached delegates never capture a transaction.</summary>
internal class TransactionLogInterceptor<TSteps> : DispatchProxy where TSteps : class
{
    private delegate object TimedCall(TransactionLogInterceptor<TSteps> proxy, MethodInvoker call,
        object?[]? args, string phase, ILogger log);
    private sealed record Step(MethodInvoker Call, string? Phase, TimedCall? Timed);
    private static readonly Dictionary<MethodInfo, Step> Steps = typeof(TSteps).GetMethods().ToDictionary(m => m, Bind);
    private TSteps _target = null!;
    private TransactionAttempt _attempt = null!;

    public static TSteps Wrap(TSteps target, TransactionAttempt attempt)
    {
        // Skip proxy creation when this interface has no enabled timings.
        if (!Steps.Values.Any(step => step.Phase is { } phase && attempt.PhaseLogger(phase).IsEnabled(LogLevel.Debug)))
            return target;

        var steps = Create<TSteps, TransactionLogInterceptor<TSteps>>();
        var proxy = (TransactionLogInterceptor<TSteps>)(object)steps;
        proxy._target = target;
        proxy._attempt = attempt;
        return steps;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var step = Steps[targetMethod ?? throw new ArgumentNullException(nameof(targetMethod))];
        if (step.Phase is { } phase && step.Timed is { } timed)
        {
            var log = _attempt.PhaseLogger(phase);
            if (log.IsEnabled(LogLevel.Debug)) return timed(this, step.Call, args, phase, log);
        }
        return step.Call.Invoke(_target, args.AsSpan());
    }

    private static Step Bind(MethodInfo method)
    {
        var call = MethodInvoker.Create(method);
        if (method.GetCustomAttribute<LogTimeAttribute>() is not { } attribute)
            return new Step(call, null, null);

        var phase = attribute.Phase ?? (method.Name.EndsWith("Async", StringComparison.Ordinal) ? method.Name[..^5] : method.Name);
        var type = method.ReturnType;
        if (type == typeof(Task))
            return new Step(call, phase, static (proxy, call, args, phase, log) => proxy.InvokeAsync(call, args, phase, log));
        if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(Task<>))
            throw new InvalidOperationException($"[LogTime] requires {method.Name} to return Task or Task<T>.");

        var wrapper = typeof(TransactionLogInterceptor<TSteps>)
            .GetMethod(nameof(InvokeResultAsync), BindingFlags.Instance | BindingFlags.NonPublic)!
            .MakeGenericMethod(type.GenericTypeArguments)
            .CreateDelegate<TimedCall>();
        return new Step(call, phase, wrapper);
    }

    private async Task InvokeAsync(MethodInvoker call, object?[]? args, string phase, ILogger log)
    {
        var start = Stopwatch.GetTimestamp();
        await (Task)call.Invoke(_target, args.AsSpan())!;
        _attempt.Completed(log, _target.GetType().Name, phase, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    private async Task<TResult> InvokeResultAsync<TResult>(MethodInvoker call, object?[]? args, string phase, ILogger log)
    {
        var start = Stopwatch.GetTimestamp();
        var result = await (Task<TResult>)call.Invoke(_target, args.AsSpan())!;
        _attempt.Completed(log, _target.GetType().Name, phase, Stopwatch.GetElapsedTime(start).TotalMilliseconds, result);
        return result;
    }
}
