namespace CopperPlay;

public static partial class TrackContinuity
{
    // Use observations on both sides of a short interruption. Only original
    // measurements may anchor a match. A previous recovery cannot bootstrap
    // another identity or make an absence count as a measurement.
    static void ResolveOcclusions(EncounterSample[] path,IReadOnlyList<ObjectTrack[]> detections,
        int[] times,int[] original)
    {
        if(path.Length<5) return;
        var anchors=path.Select((s,i)=>s.Objects.Concat(s.Additional.Take(original[i]))
            .Where(o=>o.Missing==0 && !o.Detached).ToDictionary(o=>o.Id)).ToArray();
        var rejected=new HashSet<(int Index,int Id)>();
        var proposals=new List<(int Index,ObjectTrack Track,ObjectTrack Part,double Cost,bool Conflict)>();
        for(int start=1;start<path.Length-3;start++)
        foreach(var a in anchors[start].Values)
        {
            if(a.Samples<3 || anchors[start+1].ContainsKey(a.Id) ||
               !anchors[start-1].TryGetValue(a.Id,out var prior) || prior.Color!=a.Color) continue;
            int end=start+2;
            while(end<path.Length-1 && end-start<=5 && !anchors[end].ContainsKey(a.Id)) end++;
            if(end>=path.Length-1 || end-start>5 || !anchors[end].TryGetValue(a.Id,out var b) ||
               !anchors[end+1].TryGetValue(a.Id,out var after) || b.Samples<=a.Samples ||
               b.Color!=a.Color || after.Color!=a.Color) continue;
            bool compatible=Resembles(a,b);
            bool thin=Math.Max(a.Width,a.Height)>4*Math.Min(a.Width,a.Height);
            if(!compatible && !thin) continue;

            for(int i=start+1;i<end;i++)
            {
                double t=(double)(times[i]-times[start])/(times[end]-times[start]);
                double dt=(double)(times[i]-times[start])/(times[start]-times[start-1]);
                double back=(double)(times[end]-times[i])/(times[end+1]-times[end]);
                double Axis(int before,int first,int last,int next,int value,int span)
                {
                    double tolerance=Math.Clamp(span*.15,2,6);
                    double residual=Math.Abs(value-(first+t*(last-first)));
                    double forward=Math.Abs(value-first-dt*(first-before));
                    double reverse=Math.Abs(value-last+back*(next-last));
                    return Math.Max(residual,Math.Min(forward,reverse))/tolerance;
                }
                // A parallel strip can impersonate the track for several
                // frames. Check tentative continuations against both ends
                // even if the earlier one-way pass already accepted them.
                bool Conflict(ObjectTrack c)
                {
                    if(!thin) return false;
                    // A fixed silhouette can remain fully visible while a
                    // differently shaped region moves past it.
                    bool Exact(ObjectTrack o)=>Same(a,o) && a.Shape==o.Shape;
                    if(a.Shape!=0 && Exact(prior) && Exact(b) && Exact(after) && Exact(c) &&
                       detections[i].Count(Exact)==1) return false;
                    bool horizontal=a.Width>a.Height;
                    int Across(ObjectTrack o)=>horizontal ? o.Y : o.X;
                    int Thickness(ObjectTrack o)=>horizontal ? o.Height : o.Width;
                    int lo=Math.Min(Across(a),Across(b)),hi=Math.Max(Across(a),Across(b));
                    if(Across(c)<lo-1 || Across(c)>hi+1 ||
                       Thickness(a)==Thickness(b) && Thickness(c)!=Thickness(a)) return true;
                    return detections[i].Any(o=>o.Color==c.Color && !Same(o,c) &&
                        Math.Abs(o.X-c.X)<=Math.Clamp(a.Width*.4,8,32) &&
                        Math.Abs(o.Y-c.Y)<=Math.Clamp(a.Height*.4,8,32) &&
                        o.Width>=a.Width*.5 && o.Width<=a.Width*2 &&
                        o.Height>=a.Height*.5 && o.Height<=a.Height*2 &&
                        !(SeparateFragment(a,c,o) && SeparateFragment(b,c,o)));
                }
                if(end-start>2 && path[i].Additional.Skip(original[i]).Any(o=>o.Id==a.Id && Conflict(o)))
                {
                    // Later tentative matches can depend on the rejected position.
                    // Reassess the entire suffix against both original anchors.
                    for(int j=i;j<end;j++) rejected.Add((j,a.Id));
                }
                if(!compatible) continue;
                foreach(var c in detections[i])
                {
                    if(c.Id!=0 || c.Missing!=0 || c.Color!=a.Color || !Resembles(a,c) || !Resembles(b,c)) continue;
                    double error=Math.Max(Axis(prior.X,a.X,b.X,after.X,c.X,Math.Min(a.Width,b.Width)),
                        Axis(prior.Y,a.Y,b.Y,after.Y,c.Y,Math.Min(a.Height,b.Height)));
                    if(error>1.5) continue;
                    proposals.Add((i,a,c,error,Conflict(c)));
                }
            }
        }

        foreach(int i in rejected.Select(x=>x.Index).Distinct())
            path[i]=path[i] with {Additional=path[i].Additional
                .Where((o,j)=>j<original[i] || !rejected.Contains((i,o.Id))).ToArray()};

        foreach(var batch in proposals.GroupBy(o=>o.Index).OrderBy(g=>g.Key))
        {
            int i=batch.Key;
            var frame=path[i];
            var measured=frame.Objects.Concat(frame.Additional).Where(o=>o.Missing==0).ToArray();
            List<ObjectTrack> extra=[];
            foreach(var (_,a,c,cost,conflict) in batch)
            {
                // Assigned and detached regions participate in ambiguity
                // checks but cannot be taken from another track.
                if(cost>1 || conflict || c.Detached || measured.Any(o=>o.Id==a.Id || Same(o,c)) ||
                   batch.Count(m=>(m.Track.Id==a.Id || Same(m.Part,c)) && m.Cost<=cost+.5)!=1) continue;
                var prev=path[i-1].Objects.Concat(path[i-1].Additional).FirstOrDefault(o=>o.Continues(a));
                extra.Add(c with {Id=a.Id,RecoveryOnly=false,FirstColor=a.FirstColor??a.Color,
                    PreviousColor=a.PreviousColor,Samples=(prev??a).Samples+1,
                    Dx=prev==null ? 0 : c.X-prev.X,Dy=prev==null ? 0 : c.Y-prev.Y});
            }
            if(extra.Count>0) path[i]=frame with {Additional=[..frame.Additional,..extra]};
        }

        static bool Resembles(ObjectTrack a,ObjectTrack b)
        {
            double x=(double)b.Width/a.Width,y=(double)b.Height/a.Height;
            return x is >=.8 and <=1.25 && y is >=.8 and <=1.25 &&
                b.Area/(a.Area*x*y) is >=.8 and <=1.25 &&
                System.Numerics.BitOperations.PopCount((uint)(a.Shape^b.Shape))<=3;
        }
    }
}