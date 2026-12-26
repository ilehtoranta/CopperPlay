namespace CopperPlay;

// Field is elapsed time in host ticks. Height is a direction-normalized
// progress estimate. Use a single scale and time base within each scope.
public interface IDangerPoint
{
    string Anchor {get;}
    int Field {get;}
    int Height {get;}
}

// Advisory only. Learn the time from short progress patterns to a confirmed
// loss, never infer state identity or a guaranteed deadline from these samples.
public sealed class DangerMemory
{
    readonly string scope;
    readonly (string Anchor,int Field,int Height) origin;
    readonly int stride;
    readonly int band;
    readonly List<(int Field,int Height)> boundaries=new();
    readonly HashSet<string> losses=new();
    readonly Dictionary<(int,int,int),List<int>> leads=new();
    public int LossCount=>losses.Count;
    public int? RewindBefore {get;private set;}

    public DangerMemory(string key,IDangerPoint start,int step,int progressBand=16)
    {
        if(!GameMemoryScope.Valid(key) || !GameMemoryScope.Valid(start.Anchor) ||
           start.Field<0 || step<1 || progressBand<1) throw new ArgumentException();
        scope=key;
        origin=(start.Anchor,start.Field,start.Height);
        stride=step;
        band=progressBand;
    }

    (int,int,int) Pattern(IReadOnlyList<IDangerPoint> path,int i)
    {
        // Direction of travel over two successive time windows and a coarse
        // progress band relative to this practice origin.
        var p=path[i];
        int j=i-1;
        while(j>0 && path[j].Field>p.Field-stride) j--;
        int k=Math.Max(0,j-1);
        while(k>0 && path[k].Field>path[j].Field-stride) k--;
        return (Math.Sign((long)path[j].Height-path[k].Height),
            Math.Sign((long)p.Height-path[j].Height),
            (int)(((long)p.Height-origin.Height)/band));
    }

    void Check(string key,IReadOnlyList<IDangerPoint> path)
    {
        if(key!=scope || path.Count is <1 or >512 || path[0].Anchor!=origin.Anchor || path[0].Field!=origin.Field || path[0].Height!=origin.Height ||
           path.Where((p,i)=>!GameMemoryScope.Valid(p.Anchor) ||
             i>0 && p.Field<=path[i-1].Field).Any()) throw new ArgumentException();
    }

    public void ObserveVerifiedLoss(string key,IReadOnlyList<IDangerPoint> path,int margin)
    {
        Check(key,path);
        if(margin<1 || path.Count<2) throw new ArgumentException();
        if(losses.Count>=100 || !losses.Add(path[^1].Anchor)) return;
        int end=path[^1].Field;
        long earliest=(long)end-margin-16L*stride;
        var seen=new HashSet<(int,int,int)>();
        for(int i=path.Count-2;i>=2 && path[i].Field>=earliest;i--)
        {
            // Exclude the terminal animation and estimate time to the last
            // actionable boundary, not the later loss notification.
            if(path[i].Field>=end-margin) continue;
            var pattern=Pattern(path,i);
            if(!seen.Add(pattern)) continue;
            if(!leads.TryGetValue(pattern,out var samples)) leads[pattern]=samples=new();
            samples.Add(end-margin-path[i].Field);
        }
        // Go back to the earliest point near the last pre-loss peak. Repeated
        // losses expand the buffer even when the peak keeps creeping forward.
        var candidates=path.Where(p=>p.Field>=earliest && p.Field<=end-margin).ToArray();
        if(candidates.Length==0) return;
        boundaries.Add((end-margin,candidates[^1].Height));
        int peak=candidates.Max(p=>p.Height);
        int onset=candidates.First(p=>(long)p.Height>=peak- Math.Max(1L,((long)peak-origin.Height)/10)).Field;
        long cutoff=Math.Min(onset,(long)end-margin-4L*stride);
        cutoff-=Math.Min(6,losses.Count)* (long)stride;
        RewindBefore=(int)Math.Max(origin.Field,Math.Min(RewindBefore??int.MaxValue,cutoff));
    }

    // Return the exact index in this verified path. Hosts must check the
    // selected anchor in their simulator before applying any inputs.
    public int? RestartIndex(string key,IReadOnlyList<IDangerPoint> path)
    {
        Check(key,path);
        if(RewindBefore is not int cutoff) return null;
        for(int i=path.Count-1;i>=0;i--)
            if(path[i].Field<=cutoff) return i;
        return null;
    }

    public int? EstimateLead(string key,IReadOnlyList<IDangerPoint> path,bool sharedClock=false)
    {
        Check(key,path);
        if(path.Count<3) return null;
        int? lead=null;
        if(leads.TryGetValue(Pattern(path,path.Count-1),out var samples) && samples.Count>=2)
            lead=samples.Order().ElementAt((samples.Count-1)/2);
        // Only compare elapsed times when the host replays a common clock.
        // Require independent losses near the same progress and time. Expire
        // the advisory after one stride beyond the learned boundary.
        if(sharedClock)
        {
            var now=path[^1];
            var times=boundaries.Where(b=>Math.Abs((long)b.Height-now.Height)<=band &&
                b.Field>=(long)now.Field-stride).Select(b=>b.Field).Order().ToArray();
            for(int i=1;i<times.Length;i++)
                if(times[i]-times[i-1]<=stride)
                {
                    lead=Math.Min(lead??int.MaxValue,Math.Max(0,times[i-1]-now.Field));
                    break;
                }
        }
        return lead;
    }
}
