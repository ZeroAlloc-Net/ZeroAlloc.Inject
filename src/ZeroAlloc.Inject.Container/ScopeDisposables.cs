namespace ZeroAlloc.Inject.Container;

/// <summary>
/// The disposables a scope tracks, in a list the scope creates on the first one. The list is its own
/// lock, so a scope that never tracks anything allocates neither a list nor a lock object.
/// </summary>
internal static class ScopeDisposables
{
    /// <summary>Adds <paramref name="instance"/> to the list in <paramref name="field"/>, creating it when absent.</summary>
    internal static void Add(ref List<object>? field, object instance)
    {
        while (true)
        {
            var list = Volatile.Read(ref field);
            if (list is null)
            {
                var fresh = new List<object>();
                list = Interlocked.CompareExchange(ref field, fresh, null) ?? fresh;
            }

            lock (list)
            {
                // Take() swaps the list out and then waits for this lock, so an add that passes this
                // check lands before Take() hands the list to the disposer; one that fails retries on a
                // fresh list, as an add after disposal always did.
                if (ReferenceEquals(Volatile.Read(ref field), list))
                {
                    list.Add(instance);
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Takes the list out of <paramref name="field"/> and waits for the adds in flight, so the caller
    /// can enumerate it without a lock. Null when nothing was tracked.
    /// </summary>
    internal static List<object>? Take(ref List<object>? field)
    {
        var list = Interlocked.Exchange(ref field, null);
        if (list is not null)
        {
            lock (list)
            {
            }
        }

        return list;
    }
}
