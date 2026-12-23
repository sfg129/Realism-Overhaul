namespace ERRFO;

internal static class AircraftOrbitPolicy
{
    // Keep signed heading changes. Weaving back and forth never adds up to a circle.
    internal struct Watch
    {
        internal IntPtr Opponent;
        internal float Last,Angle,Turn,StalledSince;
        internal bool Nominated;
        private float start,heading,startAngle,startRange;

        internal bool Sample(IntPtr opponent,float time,float yaw,float range,float angle,bool aligned)
        {
            if(aligned || !float.IsFinite(yaw+range+angle))
            {
                this=default;
                return false;
            }
            if(Opponent!=opponent || time<Last || time-Last>1 ||
               startAngle-angle>=8 || startRange-range>=Math.Max(50,startRange*.15f))
            {
                this=new Watch{Opponent=opponent,start=time,Last=time,heading=yaw,
                    startAngle=angle,Angle=angle,startRange=range};
                return false;
            }
            Turn+=MathF.IEEERemainder(yaw-heading,360);
            Last=time;
            heading=yaw;
            Angle=angle;
            if(time-start<12 || Math.Abs(Turn)<270)
            {
                StalledSince=0;
                Nominated=false;
                return false;
            }
            if(StalledSince==0)StalledSince=time;
            return true;
        }
    }

    // A larger angle means a worse firing position. Alternate repeat ties.
    internal static bool ChooseSelf(float own,float other,float lastSelf,float lastOther,float coin)
    {
        if(Math.Abs(own-other)>10)return own>other;
        if(lastSelf!=lastOther)return lastSelf<lastOther;
        return coin<.5f;
    }

    internal static bool DiveClear(float altitude,float terrain,float travel)
        => float.IsFinite(terrain) && altitude-Math.Max(0,terrain)>150+.25f*travel;
}
