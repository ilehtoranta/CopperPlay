namespace CopperPlay;

// Visible components, not inferred hitboxes. A box gap is a lower bound
// on pixel separation. Only measured four-neighbour edges count as touch.
public sealed record ImpactPass(int Anchor,int Color,int FromField,int ThroughField,
    int LosingGap,int ClearGap,int LosingTouch,int ClearTouch,int FirstPoseDifference);

public sealed partial class ImpactProbe
{
    sealed record Part(ObjectTrack Body,int Edges);
    sealed record Frame(ObjectTrack Anchor,Part[] Parts);
    readonly List<Frame?> frames=[];
    ObjectTrack? anchor;

    static int Gap(ObjectTrack a,ObjectTrack b)
    {
        // Components use the floor of (first + last) / 2. For even
        // extents the extra pixel is on the positive side.
        static int Axis(int x,int w,int y,int size)=>
            Math.Max(y-(size-1)/2-(x+w/2),x-(w-1)/2-(y+size/2));
        return Math.Max(0,Math.Max(Axis(a.X,a.Width,b.X,b.Width),
            Axis(a.Y,a.Height,b.Y,b.Height)));
    }

    // Collect only the component sharing the flood-fill seed. A box can
    // enclose other islands of the same colour, even inside its silhouette.
    static HashSet<int> Island(int[] pixels,int width,int seed)
    {
        HashSet<int> seen=[seed];
        Queue<int> queue=new();
        queue.Enqueue(seed);
        void Visit(int k)
        {
            if(pixels[k]==pixels[seed] && seen.Add(k)) queue.Enqueue(k);
        }
        while(queue.TryDequeue(out int k))
        {
            if(k%width!=0) Visit(k-1);
            if(k%width<width-1) Visit(k+1);
            if(k>=width) Visit(k-width);
            if(k+width<pixels.Length) Visit(k+width);
        }
        return seen;
    }

    void Observe(int[] pixels)
    {
        if(frames.Count==0) anchor=new SurroundProbe(origin,Width).Anchor;
        if(anchor==null) return;
        Dictionary<ObjectTrack,int> seeds=[];
        var raw=VisualMemory.ImpactParts(pixels,Width,seeds);
        var choices=raw.Where(o=>o.Color==anchor.Color && seeds[o]>=0 &&
            Math.Abs(o.X-anchor.X)<=anchor.Width/3 && Math.Abs(o.Y-anchor.Y)<=anchor.Height/3 &&
            Similar(anchor,o)).Take(2).ToArray();
        if(choices.Length!=1) {frames.Add(null);return;}
        var a=choices[0];
        HashSet<int>? island=null;
        List<Part> others=[];
        foreach(var b in raw)
        {
            if(b.Color==a.Color || seeds[b]<0 || !Similar(a,b)) continue;
            int edges=0;
            if(Gap(a,b)<=1)
            {
                island??=Island(pixels,Width,seeds[a]);
                foreach(int k in Island(pixels,Width,seeds[b]))
                {
                    if(k%Width!=0 && island.Contains(k-1)) edges++;
                    if(k%Width<Width-1 && island.Contains(k+1)) edges++;
                    if(island.Contains(k-Width)) edges++;
                    if(island.Contains(k+Width)) edges++;
                }
            }
            others.Add(new(b,edges));
        }
        frames.Add(new(a,others.ToArray()));
    }

    // Limit this hypothesis to similarly sized bodies. Terrain and
    // differently scaled contacts require independent evidence.
    static bool Similar(ObjectTrack a,ObjectTrack b)=>
        (double)b.Width/a.Width is >=.7 and <=1.4 &&
        (double)b.Height/a.Height is >=.7 and <=1.4 &&
        (double)b.Area/a.Area is >=.5 and <=2;

    internal ImpactPass[] Passages(ImpactProbe other,int end,int? cue,bool motion=false)
    {
        if(anchor==null || anchor!=other.anchor || frames[end-1] is not {} last) return [];
        List<ImpactPass> candidates=[];
        foreach(int color in last.Parts.Select(p=>p.Body.Color).Distinct())
        {
            List<(Frame A,Part X,Frame B,Part Y)> history=[];
            for(int i=end-1;i>=0;i--)
            {
                if(frames[i] is not {} a || other.frames[i] is not {} b) break;
                var left=a.Parts.Where(p=>p.Body.Color==color).ToArray();
                var right=b.Parts.Where(p=>p.Body.Color==color).ToArray();
                if(left.Length!=1 || right.Length!=1) break;
                var x=left[0];var y=right[0];
                static bool Next(ObjectTrack u,ObjectTrack v)=>Similar(u,v) &&
                    Math.Abs(u.X-v.X)<=u.Width/2 && Math.Abs(u.Y-v.Y)<=u.Height/2;
                if(history.Count>0 && (!Next(x.Body,history[^1].X.Body) ||
                   !Next(y.Body,history[^1].Y.Body))) break;
                history.Add((a,x,b,y));
            }
            history.Reverse();
            int start=end-history.Count+1;
            if(history.Count<4 || start>=(cue??end)) continue;
            int low=int.MaxValue,high=int.MaxValue,hit=0,clearHit=0,different=0,closing=0;
            int previous=Gap(history[0].A.Anchor,history[0].X.Body);
            if(previous<3) continue;
            for(int i=0;i<history.Count;i++)
            {
                var (a,x,b,y)=history[i];
                int gap=Gap(a.Anchor,x.Body);
                if(gap<previous) closing++;
                previous=gap;
                low=Math.Min(low,gap);
                high=Math.Min(high,Gap(b.Anchor,y.Body));
                if(hit==0 && x.Edges>0) hit=start+i;
                if(clearHit==0 && y.Edges>0) clearHit=start+i;
                if(different==0 && (a.Anchor!=b.Anchor || x!=y)) different=start+i;
            }
            // Fast approaches may still be a body length away at the
            // observation field. Preserve the existing static proximity gate.
            if(closing<2 || low>Math.Max(anchor.Width,anchor.Height)/(motion ? 1 : 2)) continue;
            candidates.Add(new(anchor.Id,color,start,end,low,high,hit,clearHit,different));
        }
        return candidates.ToArray();
    }
}
