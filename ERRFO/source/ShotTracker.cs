namespace ERRFO;

// A consumed record prevents a surviving projectile from being classified as a new shot.
internal sealed class ShotTracker
{
    private const float RecordSeconds=240,ViewSeconds=10;
    private readonly Dictionary<IntPtr, (float ShotTime, bool Pending, float Expires, AirImpactSource Air, object? ActiveView)> records = new();
    internal bool Contains(IntPtr pointer, float shotTime) => records.TryGetValue(pointer, out var r) && r.ShotTime == shotTime;
    internal void Observe(IntPtr pointer, float shotTime, bool player, bool createdDuringImpact, float now, AirImpactSource air = default, object? activeView = null)
    {
        if (Contains(pointer, shotTime)) return;
        records[pointer] = (shotTime, player && !createdDuringImpact, now + RecordSeconds, air, records.Count<4096?activeView:null);
    }
    internal AirImpactSource Source(IntPtr pointer,float shotTime) => records.TryGetValue(pointer,out var r) && r.ShotTime==shotTime ? r.Air : default;
    internal bool TakeFirstHit(IntPtr pointer, float shotTime)
    {
        if (!records.TryGetValue(pointer, out var r) || r.ShotTime != shotTime || !r.Pending) return false;
        records[pointer] = (r.ShotTime, false, r.Expires, r.Air, r.ActiveView);
        return true;
    }
    // Keep the interop pool's weak entry alive only for this flight. The
    // wrapper is never used to resolve an address or identify another shot.
    internal void ReleaseView(IntPtr pointer,float shotTime)
    {
        if(records.TryGetValue(pointer,out var r)&&r.ShotTime==shotTime&&r.ActiveView!=null)
            records[pointer]=(r.ShotTime,r.Pending,r.Expires,r.Air,null);
    }
    internal void ReleaseViews()
    {
        expired.Clear();
        foreach(var pair in records)if(pair.Value.ActiveView!=null)expired.Add(pair.Key);
        foreach(var key in expired)ReleaseView(key,records[key].ShotTime);
        expired.Clear();
    }
    internal void Reset(){records.Clear();expired.Clear();}
    internal void Forget(IntPtr pointer) => records.Remove(pointer);
    private readonly List<IntPtr> expired=new();
    internal void Prune(float now)
    {
        expired.Clear();
        // Broken or abandoned flights must not pin an interop handle for
        // the full HUD bookkeeping lifetime. Long flights still run normally.
        foreach(var pair in records)
            if(pair.Value.Expires<now||pair.Value.ActiveView!=null&&pair.Value.Expires-RecordSeconds+ViewSeconds<now)
                expired.Add(pair.Key);
        foreach(var key in expired)
        {
            var row=records[key];
            if(row.Expires<now)records.Remove(key);
            else ReleaseView(key,row.ShotTime);
        }
    }
}
