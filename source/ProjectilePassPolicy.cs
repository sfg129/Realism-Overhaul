using UnityEngine;

namespace ERRFO;

internal static class ProjectilePassPolicy
{
    internal static int Layers(float calibre, bool pureAp, bool rocket, bool antiTank, bool heavyMachineGun, string name)
    {
        if (!pureAp || rocket || !float.IsFinite(calibre) || calibre <= 0 || calibre > 155) return 0;
        var designation = name.AsSpan().Trim();
        int separator = designation.LastIndexOf(' ');
        if (separator >= 0) designation = designation[(separator + 1)..];
        if (designation.Contains("APHE", StringComparison.OrdinalIgnoreCase)) return 0;
        if (antiTank) return 5;

        bool ap = designation.Contains("AP", StringComparison.OrdinalIgnoreCase);
        bool ordinary = !designation.Contains("A", StringComparison.OrdinalIgnoreCase);
        return calibre switch
        {
            < 10 => 0,
            < 20 when heavyMachineGun => ap ? 4 : ordinary ? 2 : 0,
            < 20 => 0,
            <= 30 => ap ? 5 : ordinary ? 3 : 0,
            < 57 => ap ? 8 : 0,
            _ => ap ? 10 : 0
        };
    }

    internal static int Remaining(int layers, int spent, float metres) =>
        Math.Max(0, layers - spent - (int)(Math.Min(metres, layers * 250f) / 250f));

    internal static float Retained(int spent) => 1f - spent * .05f;
}

internal readonly record struct PassTarget(IntPtr Owner, int Layers);

internal sealed class ProjectilePassMotion
{
    private readonly Vector3 launchVelocity,gravity;
    private readonly RebuiltBallistics.Flight? drag;
    private readonly List<(float Time, Vector3 Delta)> losses = new();
    internal readonly HashSet<PassTarget> Passed;

    internal ProjectilePassMotion(Vector3 launchVelocity, Vector3 gravity, ProjectilePassMotion? parent,RebuiltBallistics.Flight? drag=null)
    {
        this.launchVelocity = launchVelocity;
        this.gravity = gravity;
        this.drag=drag;
        Passed = parent == null ? new() : new(parent.Passed);
    }

    internal Vector3 Offset(float time)
    {
        Vector3 offset = Vector3.zero;
        foreach (var loss in losses)
            if (time >= loss.Time) offset += loss.Delta * (time - loss.Time);
        return offset;
    }

    internal Vector3 Velocity(float time)
    {
        if(drag!=null)return drag.Velocity(time);
        Vector3 velocity = launchVelocity + gravity * time;
        foreach (var loss in losses)
            if (time >= loss.Time) velocity += loss.Delta;
        return velocity;
    }

    internal void Slow(float time, int before, int after)
    {
        // Express each step relative to the current velocity while taking five
        // percentage points per spent layer from the original speed factor.
        float step = ProjectilePassPolicy.Retained(after) / ProjectilePassPolicy.Retained(before);
        if(drag!=null){drag.Slow(time,step);return;}
        losses.Add((time, Velocity(time) * (step - 1)));
    }
    internal bool UsesDrag=>drag!=null;
    internal Vector3 HitVelocity(float time)=>drag!=null&&float.IsFinite(drag.LastHitTime)?drag.Velocity(drag.LastHitTime):Velocity(time);
}
