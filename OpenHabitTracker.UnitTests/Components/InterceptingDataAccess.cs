using System.Reflection;
using OpenHabitTracker.Data;

namespace OpenHabitTracker.UnitTests.Components;

// The real store, with the calls a test names answered by the test instead: a call that waits, or one that throws.
// Public, because DispatchProxy derives the proxy type from it in another assembly.
public class InterceptingDataAccess : DispatchProxy
{
    private IDataAccess _target = null!;

    private Func<MethodInfo, object?[]?, IDataAccess, object?>? _intercept;

    // The intercept returns the result of the call it takes over, or null to pass the call to the store.
    public static IDataAccess Create(IDataAccess target, Func<MethodInfo, object?[]?, IDataAccess, object?> intercept)
    {
        IDataAccess proxy = Create<IDataAccess, InterceptingDataAccess>();

        InterceptingDataAccess interceptor = (InterceptingDataAccess)(object)proxy;
        interceptor._target = target;
        interceptor._intercept = intercept;

        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (_intercept?.Invoke(targetMethod!, args, _target) is object result)
            return result;

        try
        {
            return targetMethod!.Invoke(_target, args);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            throw exception.InnerException;
        }
    }
}
