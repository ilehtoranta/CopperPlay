namespace CopperPlay;

// Optional relative donor indices preserve legacy timing-only checkpoints.
public sealed record RouteEdit(string Route,int Start,int[] Durations,string Finish,int[]? Donors=null);
public sealed record SectionResult(string Finish,double JoinError,double FollowError,double FinalError);

public static partial class RouteRefinement
{
    public const int Width=4;
    public static int[] Windows(PerformanceMemory route,int boundary)
    {
        if(!route.ValidChain() || boundary<0) return [];
        boundary=Math.Max(boundary,route.Earlier?.LastOrDefault()?.End??0);
        List<int> starts=[];
        // Preserve at least two subsequent inputs for testing the rejoin.
        for(int end=route.Steps.Length-2;end-Width>=boundary;end-=Width)
        {
            var window=route.Steps[(end-Width)..end];
            if(window.Any(s=>s.Input.Fields>=4) && window.All(s=>s.Input.X==0 && s.Input.Y==0))
                starts.Add(end-Width);
        }
        return starts.ToArray();
    }

    public static IEnumerable<int[]> Variants(PerformanceMemory route,int start)
    {
        var original=route.Steps[start..(start+Width)].Select(s=>s.Input.Fields).ToArray();
        foreach(int i in Enumerable.Range(0,Width).OrderByDescending(i=>original[i]))
        {
            if(original[i]<4) continue;
            var shorter=original.ToArray();
            shorter[i]-=Math.Max(1,original[i]/4);
            yield return shorter;
        }
        // Try a smaller distributed reduction and an earlier control switch.
        yield return original.Select(n=>n-Math.Max(0,n/10)).ToArray();
        int pivot=Array.IndexOf(original,original.Max());
        int shift=original[pivot]/4;
        if(pivot+1<Width && shift>=2 && original[pivot+1]+shift/2<=InputMacro.MaxDuration)
        {
            original[pivot]-=shift;
            original[pivot+1]+=shift/2;
            yield return original;
        }
    }

    public static RouteEdit? Search(PerformanceMemory route,string key,int start,
        Func<int[],SectionResult> evaluate,CancellationToken cancel=default)
    {
        if(!Windows(route,0).Contains(start)) throw new ArgumentOutOfRangeException(nameof(start));
        int initial=route.Steps[start..(start+Width)].Sum(s=>s.Input.Fields);
        double best=0;
        RouteEdit? winner=null;
        foreach(var durations in Variants(route,start))
        {
            cancel.ThrowIfCancellationRequested();
            int gain=initial-durations.Sum();
            if(gain<=0) continue;
            var result=evaluate(durations);
            // Pixel agreement is a shortlist filter. Completion still needs
            // independent review and a deterministic replay from the origin.
            if(!(result.JoinError is >=0 and <=.16 && result.FollowError is >=0 and <=.16 && result.FinalError is >=0 and <=.12)) continue;
            double score=gain/(1+result.JoinError+result.FollowError+4*result.FinalError);
            if(score>best)
            {
                best=score;
                winner=new(key,start,durations,result.Finish);
            }
        }
        return winner;
    }

    public static double Error(int[] reference,int[] pixels)
    {
        if(reference.Length==0 || pixels.Length!=reference.Length) throw new ArgumentException();
        long sum=0;
        for(int i=0;i<pixels.Length;i++)
            for(int shift=0;shift<24;shift+=8)
                sum+=Math.Abs(((pixels[i]>>shift)&255)-((reference[i]>>shift)&255));
        return sum/(765d*pixels.Length);
    }
}
