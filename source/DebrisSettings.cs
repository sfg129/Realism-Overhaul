
namespace ERRFO;

internal static class DebrisSettings
{
    internal const bool DefaultPhysics=true,DefaultMutual=false;
    internal const int DefaultLimit=120,DefaultLifetime=20,DefaultRadius=5;
    internal static readonly int[] Counts={120,600,1200,3000,6000,12000,-1};
    internal static readonly int[] Lifetimes={3,20,60,120,300,600,-1};
    internal static readonly int[] Radii={5,10,20,50,100,-1};
    internal static int Revision {get;private set;}
    internal static bool Initialized {get;private set;}
    internal static bool Enabled {get;private set;}=true;
    private static bool physics=DefaultPhysics,mutual=DefaultMutual;
    internal static bool Physics=>Enabled&&physics;
    internal static bool Mutual=>Physics&&mutual;
    internal static int Limit {get;private set;}=DefaultLimit;
    internal static int Lifetime {get;private set;}=DefaultLifetime;
    internal static int Radius {get;private set;}=DefaultRadius;
    internal static int RadiusIndex=>Array.IndexOf(Radii,Radius);
    internal static bool RadiusWarning=>Radius<0||Radius>=50;
    internal static bool WithinSquared(float distanceSquared)=>Within(Radius,distanceSquared);
    internal static bool Within(int metres,float distanceSquared)=>metres<0||float.IsFinite(distanceSquared)&&distanceSquared>=0&&distanceSquared<=metres*metres;
    internal static bool GenerationEnabled=>Enabled;
    internal static int CountIndex=>Array.IndexOf(Counts,Limit);
    internal static int LifetimeIndex=>Array.IndexOf(Lifetimes,Lifetime);
    internal static bool CountWarning=>Limit<0||Limit>=3000;
    internal static bool LifetimeWarning=>Lifetime<0||Lifetime>=120;
    internal static void Initialize()
    {
        int Choice(string key,int[] valid,int fallback)
        {
            int value=GamePreferences.Read(key,fallback);
            return valid.Contains(value)?value:fallback;
        }
        Enabled=GamePreferences.Read("Debris.Enabled",1)!=0;
        physics=GamePreferences.Read("Debris.Physics",DefaultPhysics?1:0)!=0;
        mutual=physics&&GamePreferences.Read("Debris.Mutual",DefaultMutual?1:0)!=0;
        Limit=Choice("Debris.Limit",Counts,DefaultLimit);
        Lifetime=Choice("Debris.Lifetime",Lifetimes,DefaultLifetime);
        Radius=Choice("Debris.Radius",Radii,DefaultRadius);
        Initialized=true;
        Revision++;
    }
    private static void Commit()
    {
        if(!physics)mutual=false;
        Revision++;
        GamePreferences.Save(("Debris.Enabled",Enabled?1:0),("Debris.Physics",physics?1:0),
            ("Debris.Mutual",mutual?1:0),("Debris.Limit",Limit),("Debris.Lifetime",Lifetime),("Debris.Radius",Radius));
    }
    internal static void SetEnabled(bool value){if(Initialized){Enabled=value;Commit();MountedMachineGunCases.ApplyGenerationSetting();}}
    internal static void SetPhysics(bool value){if(Initialized){physics=value;Commit();}}
    internal static void SetMutual(bool value){if(Initialized){mutual=Physics&&value;Commit();}}
    internal static void SetCount(int index){if(Initialized&&index>=0&&index<Counts.Length){Limit=Counts[index];Commit();}}
    internal static void SetRadius(int index){if(Initialized&&index>=0&&index<Radii.Length){Radius=Radii[index];Commit();MountedMachineGunCases.EnforceActivityRadius();}}
    internal static void SetLifetime(int index){if(Initialized&&index>=0&&index<Lifetimes.Length){Lifetime=Lifetimes[index];Commit();}}
}
