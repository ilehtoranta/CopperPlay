namespace CopperPlay;

// The route cursor is independent of the forward-only input journal.
// Require an ordered, distinctive match before resuming an earlier part
// of the route. No emulator state is restored.
public sealed class RouteAlignment
{
    const int Window=4;
    readonly Queue<byte[]> views=new();
    int expected=-1;
    public int RecoveredFields {get;private set;}

    public sealed record State(int Expected,int RecoveredFields,byte[][] Views);
    public State Capture()=>new(expected,RecoveredFields,views.Select(v=>v.ToArray()).ToArray());
    public RouteAlignment() { }
    public RouteAlignment(State saved)
    {
        if(saved is not {Expected:>=-1,RecoveredFields:>=0 and <=3*InputMacro.MaxDuration,Views.Length:<=Window} ||
            saved.Views.Any(v=>v?.Length!=DemonstrationPolicy.Size))
            throw new InvalidDataException("Invalid route alignment.");
        expected=saved.Expected;
        RecoveredFields=saved.RecoveredFields;
        foreach(var view in saved.Views) views.Enqueue(view.ToArray());
    }

    public int Locate(PerformanceMemory route,DemonstrationPolicy policy,int next,byte[] view)
    {
        if(next!=expected) views.Clear();
        expected=next+1;
        views.Enqueue(view.ToArray());
        if(views.Count>Window) views.Dequeue();
        if(views.Count!=Window || next<policy.Start+Window || next>=route.Steps.Length ||
           RecoveredFields>=3*InputMacro.MaxDuration) return next;
        int start=policy.Start;
        foreach(var b in route.Earlier??[])
            if(b.End<=next) start=Math.Max(start,b.End);
        var frames=views.ToArray();
        double Distance(int i,int lag)=>DemonstrationPolicy.Distance(frames[i],
            policy.Frames[next-Window+i-policy.Start-lag]);
        double[] current=Enumerable.Range(0,Window).Select(i=>Distance(i,0)).ToArray();
        if(current.Average()<.045 || current[^1]<.04 ||
           DemonstrationPolicy.Distance(frames[0],frames[^1])<.025) return next;

        double best=current.Average()*.68;
        int shift=0,fields=0,cost=0;
        for(int lag=1;lag<=next-start-Window;lag++)
        {
            var action=route.Steps[next-lag].Input;
            fields+=action.Fields;
            if(fields>InputMacro.MaxDuration || fields+RecoveredFields>3*InputMacro.MaxDuration ||
               !DemonstrationPolicy.Movable(action)) break;
            // Do not replay an isolated event such as a menu confirmation.
            if(!policy.Lessons.Any(l=>l.Corrected<.85*l.Baseline &&
               (DemonstrationPolicy.Same(action,route.Steps[l.At].Input) ||
                DemonstrationPolicy.Same(action,route.Steps[l.Response].Input)))) break;
            double total=0;
            int votes=0;
            for(int i=0;i<Window;i++)
            {
                double d=Distance(i,lag);
                if(d+.008<current[i]) votes++;
                total+=d;
            }
            double mean=total/Window;
            if(votes<3 || mean>=best || mean>.055 || Distance(Window-1,lag)>.065) continue;
            best=mean;
            shift=lag;
            cost=fields;
        }
        if(shift==0) return next;
        RecoveredFields+=cost;
        views.Clear();
        return next-shift;
    }
}
