using System.Runtime.InteropServices;

namespace ValveResourceFormat.UI.Base;

/// <summary>Searches in values that are in ascending order.</summary>
internal static class SortedSpan
{
    /// <summary>Finds the last value at or before another one.</summary>
    /// <param name="values">Values in ascending order.</param>
    /// <param name="value">Value to compare with.</param>
    /// <returns>Index of the value, or -1 when all are behind <paramref name="value"/>.</returns>
    public static int FindLast<T, TValue>(this ReadOnlySpan<T> values, TValue value) where TValue : IComparable<T>
    {
        var index = values.BinarySearch(value);
        return index >= 0 ? index : ~index - 1;
    }

    /// <inheritdoc cref="FindLast{T, TValue}(ReadOnlySpan{T}, TValue)"/>
    public static int FindLast<T, TValue>(this List<T> values, TValue value) where TValue : IComparable<T>
        => FindLast<T, TValue>(CollectionsMarshal.AsSpan(values), value);

    /// <summary>Finds the last value whose key is at or before another one.</summary>
    /// <param name="values">Values in ascending order of their keys.</param>
    /// <param name="key">Key to compare with.</param>
    /// <param name="getKey">Static callback that gets the key of a value.</param>
    /// <returns>Index of the value, or -1 when all are behind <paramref name="key"/>.</returns>
    public static int FindLast<T, TKey>(this ReadOnlySpan<T> values, TKey key, Func<T, TKey> getKey) where TKey : IComparable<TKey>
        => values.FindLast(new KeyPlace<T, TKey>(key, getKey));

    /// <inheritdoc cref="FindLast{T, TKey}(ReadOnlySpan{T}, TKey, Func{T, TKey})"/>
    public static int FindLast<T, TKey>(this List<T> values, TKey key, Func<T, TKey> getKey) where TKey : IComparable<TKey>
        => FindLast(CollectionsMarshal.AsSpan(values), key, getKey);

    /// <summary>Compares a key with the one of a value.</summary>
    private readonly struct KeyPlace<T, TKey>(TKey key, Func<T, TKey> getKey) : IComparable<T> where TKey : IComparable<TKey>
    {
        public int CompareTo(T? other) => key.CompareTo(getKey(other!));
    }
}
