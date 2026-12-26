namespace CopperPlay;

public static partial class ObjectAttribution
{
    // Standard attribution stops when either route becomes unmeasurable.
    // Keep an independently observed approach for planning only. A second
    // pair of routes must show the same asymmetry before spending a probe.
    static void DiscoverProbes(AttributionTrial trial,AttributionTracks tracks,ContactBody[] bodies,
        ContrastDiagnostics primary,ContrastDiagnostics repeat)
    {
        var times=trial.Times;
        int horizon=Math.Max(primary.OnsetField,repeat.OnsetField);
        var views=tracks.Paths.Select(path=>path.TakeWhile((_,k)=>times[k]<=horizon)
            .Select(frame=>bodies.Select(b=>b.Read(frame)).ToArray())
            .ToArray()).ToArray();
        for(int i=0;i<bodies.Length;i++)
        for(int j=0;j<i;j++)
        {
            var a=bodies[i];var b=bodies[j];
            int start=Math.Max(a.Start,b.Start);
            if(start>=times.Length || times[start]>Math.Min(primary.OnsetField,repeat.OnsetField)) continue;
            UnresolvedContact? Candidate(int arm,int onset)
            {
                var hit=views[arm];var other=views[arm^1];
                var p=start==0 ? a.Members : hit[start-1][i];
                var q=start==0 ? b.Members : hit[start-1][j];
                var u=start==0 ? a.Members : other[start-1][i];
                var v=start==0 ? b.Members : other[start-1][j];
                if(p==null || q==null || u==null || v==null) return null;
                bool clear=Gap(p,q)>=1.25;
                bool shared=Gap(p,q)<=1 && Gap(u,v)<=1;
                int missing=0;
                for(int k=start;k<times.Length && times[k]<=onset;k++)
                {
                    var r=other[k][i];var s=other[k][j];
                    if((r==null || s==null) && missing==0) missing=times[k];
                    if(hit[k][i] is not {} x || hit[k][j] is not {} y)
                    {
                        clear=shared=false;
                        continue;
                    }
                    double gap=Gap(x,y);
                    if(gap>=1.25) {clear=true;shared=false;continue;}
                    if(gap>1) continue;
                    if(r!=null && s!=null && Gap(r,s)<=1)
                    {
                        shared=true;
                        clear=false;
                        continue;
                    }
                    if(times[k]<5) return null;
                    if(clear && (r==null || s==null))
                        return new(a.Root.Id,b.Root.Id,times[k],arm%2==0,missing,"unobserved alternative");
                    if((shared || clear) && r!=null && s!=null && Gap(r,s)>=1.25)
                        return new(a.Root.Id,b.Root.Id,times[k],arm%2==0,times[k],
                            shared ? "different release" : "different proximity");
                }
                return null;
            }
            for(int arm=0;arm<2;arm++)
                if(Candidate(arm,primary.OnsetField) is {} first &&
                   Candidate(arm+2,repeat.OnsetField) is {} second)
                {
                    primary.ProbeCandidates.Add(first);
                    repeat.ProbeCandidates.Add(second);
                }
        }
    }
}