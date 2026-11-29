namespace Kootam.Caching.Abstractions;

/// <summary>
/// Cache read and write. Keys are stored exactly as supplied.
/// The same literal key space is used by <see cref="IAtomicCounter"/> and <see cref="IDistributedLock"/>.
/// There is no hidden prefix; <c>auth:*</c> keys stay literal.
/// </summary>
public interface ICacheStore : ICacheReader, ICacheWriter
{
}