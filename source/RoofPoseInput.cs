namespace ERRFO;

// Keyboard and native gamepad action share one release latch. Holding either
// source cannot produce repeats or carry a click into a different crew station.
internal sealed class RoofPoseInput
{
    private bool wasDown,armed,ready=true;
    private IntPtr owner,station;
    internal bool Step(bool down,bool allowed,bool cancel,IntPtr unit,IntPtr seat)
    {
        bool pressed=down&&!wasDown,released=!down&&wasDown;wasDown=down;
        if(!allowed){armed=false;ready=false;return false;}
        if(cancel||unit==IntPtr.Zero||seat==IntPtr.Zero||owner!=unit||station!=seat)armed=false;
        if(pressed&&ready&&!cancel&&unit!=IntPtr.Zero&&seat!=IntPtr.Zero)
        {owner=unit;station=seat;armed=true;}
        bool fire=released&&armed;
        if(!down){armed=false;ready=true;}
        return fire;
    }
}
