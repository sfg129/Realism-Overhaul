namespace ERRFO;

internal sealed class CompatibilityMismatchException:InvalidOperationException
{internal CompatibilityMismatchException(string message):base(message){}}

// Retry construction only a bounded number of times. Thereafter a cheap,
// throttled resource-state comparison can reopen this weapon when loading or
// replacement actually changes its inputs; no endless reconstruction loop.
internal readonly record struct AircraftAudioResourceStamp(IntPtr Data,IntPtr Near,IntPtr Far,IntPtr Tail,int NearState,int FarState);

internal sealed class AircraftAudioRetry
{
    private readonly Dictionary<(IntPtr Gun,IntPtr Weapon),(float Until,int Count)> failures=new();
    private readonly Dictionary<(IntPtr Gun,IntPtr Weapon),AircraftAudioResourceStamp> resources=new();
    private readonly Dictionary<(IntPtr Gun,IntPtr Weapon),float> nextCheck=new();
    internal bool Blocked(IntPtr gun,IntPtr weapon,float now)=>failures.TryGetValue((gun,weapon),out var s)&&now<s.Until;
    internal bool HasFailure(IntPtr gun,IntPtr weapon)=>failures.ContainsKey((gun,weapon));
    internal bool CheckDue(IntPtr gun,IntPtr weapon,float now)
    {var k=(gun,weapon);if(nextCheck.TryGetValue(k,out float n)&&now<n)return false;nextCheck[k]=now+1;return true;}
    internal bool Resource(IntPtr gun,IntPtr weapon,AircraftAudioResourceStamp stamp)
    {
        var k=(gun,weapon);bool changed=resources.TryGetValue(k,out var old)&&old!=stamp;
        resources[k]=stamp;if(changed)failures.Remove(k);return changed;
    }
    internal float Fail(IntPtr gun,IntPtr weapon,float now)
    {
        var k=(gun,weapon);int count=failures.TryGetValue(k,out var old)?Math.Min(6,old.Count+1):1;
        float delay=count>=6?float.PositiveInfinity:1<<(count-1);failures[k]=(now+delay,count);return delay;
    }
    internal void Disable(IntPtr gun,IntPtr weapon)=>failures[(gun,weapon)]=(float.PositiveInfinity,6);
    internal void Succeeded(IntPtr gun,IntPtr weapon)=>failures.Remove((gun,weapon));
    internal void ForgetGun(IntPtr gun)
    {foreach(var k in failures.Keys.Where(k=>k.Gun==gun).ToArray())failures.Remove(k);foreach(var k in resources.Keys.Where(k=>k.Gun==gun).ToArray()){resources.Remove(k);nextCheck.Remove(k);}}
    internal void Clear(){failures.Clear();resources.Clear();nextCheck.Clear();}
}
