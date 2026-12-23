using System.Security.Cryptography;
namespace ERRFO;
// Only temporary readback arrays are pooled. Permanent asset arrays stay owned.
internal static class ArmorReadBuffers<T> where T:struct
{
    private static readonly Dictionary<int,Stack<T[]>> pool=new();private static int elements,arrays;
    internal static T[] Rent(int count){if(pool.TryGetValue(count,out var rows)&&rows.Count>0){elements-=count;arrays--;var result=rows.Pop();if(rows.Count==0)pool.Remove(count);return result;}return new T[count];}
    internal static void Return(T[] array){if(array.Length>500000||elements+array.Length>1000000||arrays>=64)return;if(!pool.TryGetValue(array.Length,out var rows))pool.Add(array.Length,rows=new());if(rows.Count>=4)return;rows.Push(array);elements+=array.Length;arrays++;}
}
internal readonly struct ArmorHashLease:IDisposable
{
    private static readonly Stack<IncrementalHash> pool=new();
    internal readonly IncrementalHash Hash;
    private ArmorHashLease(IncrementalHash hash)=>Hash=hash;
    internal static ArmorHashLease Rent()=>new(pool.Count>0?pool.Pop():IncrementalHash.CreateHash(HashAlgorithmName.SHA256));
    public void Dispose(){Span<byte> discard=stackalloc byte[32];Hash.TryGetHashAndReset(discard,out _);if(pool.Count<4)pool.Push(Hash);else Hash.Dispose();}
}
