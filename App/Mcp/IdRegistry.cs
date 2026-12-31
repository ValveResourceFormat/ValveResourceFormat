#if DEBUG
using System.Runtime.CompilerServices;
using System.Threading;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Numbers that name objects in the replies of the tools. A number is never given again, and keeps no object in memory.</summary>
internal sealed class IdRegistry<T>
    where T : class
{
    private static int LastId;
    private static readonly Func<T, StrongBox<int>> NextId = static _ => new StrongBox<int>(Interlocked.Increment(ref LastId));

    private readonly ConditionalWeakTable<T, StrongBox<int>> Ids = [];

    public int IdOf(T item) => Ids.GetOrAdd(item, NextId).Value;

    public T? Find(int id)
    {
        foreach (var (item, itemId) in Ids)
        {
            if (itemId.Value == id)
            {
                return item;
            }
        }

        return null;
    }
}
#endif
