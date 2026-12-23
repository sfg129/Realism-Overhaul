namespace ERRFO;

internal static class AmmoTableEdits
{
    private sealed record Snapshot(BulletData Data,float Damage,int Pen,float Radius,float BlastPen,
        float BlastDamage,string Effect,BulletBehaviour Behavior)
    {
        internal static Snapshot Capture(BulletData b)=>new(b,b.penetrationDamage,b.mmPenetration,
            b.explosion_radius,b.explosion_penetration,b.explosionDamage,b.explosion_particle_prefab,b.behaviour);
        internal void Restore(){Data.penetrationDamage=Damage;Data.mmPenetration=Pen;Data.explosion_radius=Radius;
            Data.explosion_penetration=BlastPen;Data.explosionDamage=BlastDamage;Data.explosion_particle_prefab=Effect;Data.behaviour=Behavior;}
    }
    private static readonly List<Snapshot> saved=new();
    private static readonly HashSet<IntPtr> fixedPen=new();
    internal static bool HasFixedPen(BulletData data)=>fixedPen.Contains(data.Pointer);
    internal static void Apply()
    {
        foreach(var r in AmmoTablePolicy.Rules)
        {
            if(!AmmoCompatibility.Donor("AmmoTable",r.Id,out var b))continue;
            var before=Snapshot.Capture(b);
            Compatibility.Ledger.Attempt("AmmoTable",r.Id,()=>{
                AmmoCompatibility.Observe("AmmoTable",r.Id,b,r.ToString());
                Write(b,r);Verify(b,r);
                if(r.FixedPen)
                {
                    fixedPen.Add(b.Pointer);
                    if(b.CalculateMmPenetrationWithFallof(2000)!=b.mmPenetration)
                        Compatibility.Report("AmmoTable",r.Id,"FIXED_CURVE_UNAVAILABLE","2000 m native penetration does not match the table");
                }
                saved.Add(before);
            },()=>{fixedPen.Remove(b.Pointer);before.Restore();},true);
        }
        Plugin.Logger.LogInfo($"AMMO TABLE FINAL: {saved.Count}/{AmmoTablePolicy.Rules.Length} targets; applied after donor clones; per-target rollback; no recurring scan.");
    }
    internal static void Write(BulletData b,AmmoTableRule r)
    {
        if(r.Damage is float d)b.penetrationDamage=d;
        if(r.Pen is int p)b.mmPenetration=p;
        if(r.Radius is float rad)b.explosion_radius=rad;
        if(r.BlastPen is float bp)b.explosion_penetration=bp;
        if(r.BlastDamage is float bd)b.explosionDamage=bd;
        if(r.Effect is string fx)b.explosion_particle_prefab=fx;
        if(r.Explosive is bool explosive)b.behaviour=explosive?BulletBehaviour.ExplodeOnImpact:(BulletBehaviour)0;
    }
    internal static void Verify(BulletData b,AmmoTableRule r)
    {
        if(r.Damage is float d&&b.penetrationDamage!=d||r.Pen is int p&&b.mmPenetration!=p
            ||r.Radius is float rad&&b.explosion_radius!=rad||r.BlastPen is float bp&&b.explosion_penetration!=bp
            ||r.BlastDamage is float bd&&b.explosionDamage!=bd||r.Effect is string fx&&b.explosion_particle_prefab!=fx
            ||r.Explosive is bool ex&&b.behaviour!=(ex?BulletBehaviour.ExplodeOnImpact:(BulletBehaviour)0))
            throw new InvalidOperationException("Final table mismatch: "+r.Id);
    }
    internal static void Restore(){fixedPen.Clear();for(int i=saved.Count-1;i>=0;i--)saved[i].Restore();saved.Clear();}
}
