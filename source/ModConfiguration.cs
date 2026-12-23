using ERRFOArmorViewer;

namespace ERRFO;

internal sealed record ModConfiguration(bool TimedMovementEnabled,bool IsolateWorkshopAI)
{
    // This ID remains part of plugin dependency resolution and Harmony ordering.
    internal const string Id="er2realismfixesnoverhaul";
    internal static ModConfiguration Load(string directory,Action<string> warn)
    {
        var file=new ReleaseConfig(directory,"realismoverhaul.cfg","RO",warn,
            Id+".cfg","errfo.cfg","local.er2.massweighteddamage.cfg");
        file.Section("GroundCombatAI");
        bool movement=file.Flag("TimedMovementEnabled",true,
            "启用AI履带载具对装甲目标按时间和概率停车、移动及正面对敌的战斗行为。",
            "Enable timed, chance-based stops, movement and turning to face armored targets for AI tracked vehicles.");
        file.Section("Compatibility");
        bool isolate=file.Flag("IsolateWorkshopAI",false,
            "模组AI隔离：启用后，不对创意工坊资源引用的AI应用RO行为修改。",
            "Exclude AI referenced by Workshop assets from RO behavior changes.");
        file.Finish();
        return new(movement,isolate);
    }
}
