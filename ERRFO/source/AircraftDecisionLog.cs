#if AIR_DECISIONS
using System.Text;

namespace ERRFO;

// FlightTrace build only. One small, bounded session per process. No Unity
// objects or logging APIs may be accessed from ProcessExit.
internal sealed class AircraftDecisionLog
{
    internal const string FileName="aircraft-decisions.tsv";
    internal readonly string Folder;
    private readonly object sync=new();
    private readonly StreamWriter writer;
    private long remaining;
    private long flushAt;
    private int rows;
    internal bool Closed {get;private set;}

    internal AircraftDecisionLog(string root,string header,long sessionLimit=16L<<20,long totalLimit=64L<<20)
    {
        Directory.CreateDirectory(root);
        long budget=totalLimit;
        foreach(string dir in Directory.EnumerateDirectories(root,"????????-??????-*"))
        {
            var info=new FileInfo(Path.Combine(dir,FileName));
            if(info.Exists)budget-=info.Length;
        }
        remaining=Math.Min(sessionLimit,budget);
        if(remaining<Encoding.UTF8.GetByteCount(header)+1024)throw new IOException("Aircraft decision trace budget exhausted");
        Folder=Path.Combine(root,$"{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}");
        if(Directory.Exists(Folder))throw new IOException("Session already exists");
        Directory.CreateDirectory(Folder);
        var stream=new FileStream(Path.Combine(Folder,FileName),FileMode.CreateNew,FileAccess.Write,FileShare.Read,16384);
        writer=new(stream,new UTF8Encoding(false),8192){NewLine="\n"};
        Write(header,true);
    }
    internal void Write(string row,bool urgent=false)
    {
        lock(sync)
        {
            if(Closed)return;
            int n=Encoding.UTF8.GetByteCount(row)+1;
            if(n>remaining){Finish("capacity");return;}
            writer.WriteLine(row);
            remaining-=n;rows++;
            long now=Environment.TickCount64;
            if(urgent||now>=flushAt){writer.Flush();flushAt=now+1000;}
        }
    }
    internal void Finish(string reason)
    {
        lock(sync)
        {
            if(Closed)return;
            Closed=true;
            try
            {
                writer.Dispose();
                if(reason=="writer-error")File.WriteAllText(Path.Combine(Folder,"writer-error.txt"),"Aircraft trace write failed");
                else File.WriteAllText(Path.Combine(Folder,"completed.json"),
                    $@"{{""kind"":""aircraft-decisions"",""rows"":{rows-1},""end"":""{reason}""}}");
            }
            catch(Exception e)
            {
                try{File.WriteAllText(Path.Combine(Folder,"writer-error.txt"),e.Message);}catch{}
            }
        }
    }
}
#endif
