using System.Reflection;
namespace ERRFO;

// Pure decision state: no Unity calls or polling. Independently fault-tested.
internal sealed class CompatibilityLedger
{
    internal readonly record struct Entry(string Feature,string Target,string Status,string Detail);
    private readonly Dictionary<(string,string),Entry> entries=new();
    private sealed class Notice
    {
        internal readonly HashSet<string> First=new(StringComparer.Ordinal);
        internal string Last="";
        internal int Changes;
    }
    private readonly Dictionary<(string,string,string),Notice> notices=new();
    private static bool Normal(string status)=>status is "APPLIED" or "ALREADY_MATCHED" or "OBSERVED" or "PASS" or "READY" or "NOT_OBSERVED";
    private readonly HashSet<(string,string)> blocked=new();
    internal Action<string,bool>? Write;
    internal bool Blocked(string feature,string target)=>blocked.Contains((feature,target));
    internal void Report(string feature,string target,string status,string detail="")
    {
        entries.TryGetValue((feature,target),out var previous);
        entries[(feature,target)]=new(feature,target,status,detail);
        if(Normal(status))
        {
            // Per-target success remains in the summary. A recovery is worth a
            // line even in release builds, unlike ordinary successful setup.
            if(previous.Feature!=null&&!Normal(previous.Status))
            {
                notices.Remove((feature,target,previous.Status));
                Write?.Invoke($"COMPAT feature={Quote(feature)} target={Quote(target)} status=RECOVERED result={status} {detail}",false);
            }
            return;
        }
        var key=(feature,target,status);
        if(!notices.TryGetValue(key,out var notice))notices.Add(key,notice=new());
        if(notice.First.Contains(detail)||(notice.Changes>0&&notice.Last==detail))return;
        notice.Last=detail;notice.Changes++;
        if(notice.First.Count<3)notice.First.Add(detail);
        else if(notice.Changes<64||(notice.Changes&(notice.Changes-1))!=0)return;
        string repeats=notice.Changes>3?$";changed-details={notice.Changes};repetitions condensed":"";
        Write?.Invoke($"COMPAT feature={Quote(feature)} target={Quote(target)} status={status} {detail}{repeats}",true);
    }
    internal bool Attempt(string feature,string target,Action action,Action? rollback=null,bool latch=false)
    {
        if(Blocked(feature,target))return false;
        try{action();Report(feature,target,target=="startup"?"READY":"APPLIED",target=="startup"?"initializer completed; per-target results logged separately":"");return true;}
        catch(Exception error)
        {
            if(latch)blocked.Add((feature,target));
            bool restored=rollback==null;
            if(rollback!=null)try{rollback();restored=true;}catch(Exception clean){Report(feature+".cleanup",target,"ERROR",Describe(clean));}
            Report(feature,target,restored?(rollback!=null?"ERROR_ROLLED_BACK":"ERROR_SKIPPED"):"ERROR_ROLLBACK_INCOMPLETE",Describe(error)+(latch?"; retry=disabled-for-this-session":""));return false;
        }
    }
    internal void Block(string feature,string target,string detail){blocked.Add((feature,target));Report(feature,target,"CHANGED_BLOCKED",detail);}
    internal string Summary()=>string.Join(";",entries.Values.GroupBy(e=>e.Status).OrderBy(g=>g.Key).Select(g=>g.Key+"="+g.Count()));
    internal static string Describe(Exception error)
    {
        while((error is TargetInvocationException or TypeInitializationException) && error.InnerException!=null)error=error.InnerException;
        return "error="+Quote(error.GetType().Name+": "+error.Message)+"; at="+Quote(error.StackTrace??"");
    }
    internal static string Quote(string value)=>"\""+value.Replace("\\","\\\\").Replace("\"","\\\"").Replace("\r"," ").Replace("\n"," ")+"\"";
}
