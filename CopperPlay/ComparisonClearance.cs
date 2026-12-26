namespace CopperPlay;

public static partial class ObjectAttribution
{
    // An identity can drop out of the foreground while a component is
    // still visible. These measurements are for separation only. They
    // never receive an ID and cannot contribute a contact or camera vote.
    static ObjectTrack? VisiblePart(EncounterSample sample,ObjectTrack anchor)=>
        sample.Objects.FirstOrDefault(o=>o.Continues(anchor)) ??
        sample.Additional.FirstOrDefault(o=>o.Continues(anchor));

    static bool SimilarPart(ObjectTrack anchor,ObjectTrack part)
    {
        if(part.Color!=anchor.Color || part.Missing!=0 || part.Shape==0) return false;
        double x=(double)part.Width/anchor.Width,y=(double)part.Height/anchor.Height;
        return x is >=.6 and <=1.65 && y is >=.6 and <=1.65 &&
            part.Area/(anchor.Area*x*y) is >=.65 and <=1.55 &&
            System.Numerics.BitOperations.PopCount((uint)(part.Shape^anchor.Shape))<=5;
    }

    // Propagate the footprint only along an unbroken run of unique raw
    // measurements. Require agreement with both the last measurement and
    // the original silhouette so small changes cannot accumulate freely.
    static ObjectTrack? NextPart(EncounterSample raw,ObjectTrack anchor,ObjectTrack last)
    {
        if(raw.ClearanceDetections==null) return null;
        ObjectTrack? match=null;
        foreach(var part in raw.ClearanceDetections)
        {
            if(part.Color!=anchor.Color || part.Missing!=0 ||
               Math.Abs(part.X-last.X)>Math.Clamp(last.Width*.5,4,24) ||
               Math.Abs(part.Y-last.Y)>Math.Clamp(last.Height*.5,4,24)) continue;
            if(part.Width<last.Width*.5 || part.Height<last.Height*.5 ||
               part.Width>last.Width*2 || part.Height>last.Height*2) continue;
            if(match!=null || part.Detached || part.Id!=0 ||
               !SimilarPart(anchor,part) || !SimilarPart(last,part)) return null;
            match=part;
        }
        return match;
    }

    // Both endpoints are established measurements. Look beyond onset to
    // verify the return, but never use a later outcome to select a part.
    static ObjectTrack[]? Bridge(EncounterSample[] path,EncounterSample[] raw,int first,ObjectTrack anchor)
    {
        if(first<2 || anchor.Samples<3 || anchor.Shape==0 || anchor.Detached ||
           VisiblePart(path[first-2],anchor) is not {} prior || !SimilarPart(anchor,prior)) return null;
        int end=first;
        while(end<path.Length && end-first<MaxPairGap && VisiblePart(path[end],anchor)==null) end++;
        if(end+1>=path.Length ||
           VisiblePart(path[end],anchor) is not {} back || back.Samples<=anchor.Samples ||
           VisiblePart(path[end+1],anchor) is not {} after || after.Samples<=back.Samples ||
           !SimilarPart(anchor,back) || !SimilarPart(back,after)) return null;

        var parts=new ObjectTrack[end-first];
        var last=anchor;
        for(int i=first;i<=end;i++)
        {
            var part=NextPart(raw[i],anchor,last);
            if(part==null) return null;
            if(i==end) return SamePart(part,back) ? parts : null;
            if(raw[i].Objects.Any(Assigned) || raw[i].Additional.Any(Assigned)) return null;
            bool Assigned(ObjectTrack o)=>o.Missing==0 && SamePart(part,o);
            parts[i-first]=part;
            last=part;
        }
        return null;
    }

    static bool SamePart(ObjectTrack a,ObjectTrack b)=>a.Color==b.Color && a.X==b.X && a.Y==b.Y &&
        a.Width==b.Width && a.Height==b.Height && a.Area==b.Area;

    // When a long narrow component breaks into collinear pieces there is
    // no reliable centre along its length. Track only its transverse band.
    // Require overlapping measured support at every step and two later
    // near-full observations or a confirmed return. No piece inherits an ID.
    static int BandEnd(EncounterSample[] path,EncounterSample[] raw,int first,int onset,ObjectTrack a)
    {
        bool horizontal=a.Width>a.Height;
        int Along(ObjectTrack o)=>horizontal ? o.X : o.Y;
        int Across(ObjectTrack o)=>horizontal ? o.Y : o.X;
        int Length(ObjectTrack o)=>horizontal ? o.Width : o.Height;
        int Depth(ObjectTrack o)=>horizontal ? o.Height : o.Width;
        int length=Length(a),depth=Depth(a);
        if(first<2 || a.Samples<3 || a.Shape==0 || a.Detached || depth<2 || length<=4*depth ||
           VisiblePart(path[first-2],a) is not {} prior || prior.Color!=a.Color ||
           Across(prior)!=Across(a) || Depth(prior)!=depth || !SimilarPart(a,prior)) return 0;

        int left=Along(a)-(length-1)/2,right=left+length;
        int top=Across(a)-(depth-1)/2;
        // A region can steadily disappear at a fixed edge. Its centre
        // and mask then change even though the transverse band is intact.
        // Establish the edge from three observations before the loss.
        int side=Math.Sign(Along(a)-Along(prior));
        int Edge(ObjectTrack o)=>2*Along(o)+side*Length(o);
        bool Shrinks(ObjectTrack older,ObjectTrack newer)=>
            newer.Color==a.Color && Across(newer)==Across(a) && Depth(newer)==depth &&
            Math.Abs(Edge(newer)-Edge(a))<=1 && Length(newer)<Length(older) &&
            Length(newer)*4>=3*Length(older) && side*(Along(newer)-Along(older))>0;
        bool clipped=side!=0 && first>=3 && VisiblePart(path[first-3],a) is {} previous &&
            SimilarPart(prior,previous) && Math.Abs(Edge(previous)-Edge(a))<=1 &&
            Across(previous)==Across(a) && Depth(previous)==depth &&
            Shrinks(previous,prior) && Shrinks(prior,a);
        var last=a;
        ObjectTrack? confirmed=null;
        for(int i=first;i<path.Length && i<=first+MaxPairGap+1;i++)
        {
            if(VisiblePart(path[i],a) is {} back)
            {
                if(i+1>=path.Length || back.Samples<=a.Samples ||
                   VisiblePart(path[i+1],a) is not {} next || next.Samples<=back.Samples ||
                   !SimilarPart(a,back) || !SimilarPart(back,next) ||
                   Across(back)!=Across(a) || Depth(back)!=depth ||
                   Math.Abs(2*Along(back)-left-right)>length/2) return 0;
                return i;
            }
            if(raw[i].ClearanceDetections is not {} parts) return 0;
            bool Inside(ObjectTrack part)
            {
                int edge=Across(part)-(Depth(part)-1)/2;
                return part.Color==a.Color && !part.Detached && part.Missing==0 &&
                    edge>=top && edge+Depth(part)<=top+depth;
            }
            foreach(var group in path[i].Groups)
                if(group.SplitFrom?.Id==a.Id && (group.Missing!=0 || group.Parts.Length<2 ||
                   group.Parts.Any(o=>!Inside(o) || !parts.Any(p=>Inside(p) && SamePart(p,o))))) return 0;
            int lo=int.MaxValue,hi=int.MinValue,area=0,span=0;
            List<(int Start,int Stop)> occupied=[];
            ObjectTrack? whole=null,support=null;
            foreach(var part in parts)
            {
                if(part.Color!=a.Color || part.Missing!=0 || Math.Abs(Across(part)-Across(a))>depth) continue;
                int width=Length(part),start=Along(part)-(width-1)/2,stop=start+width;
                int overlap=Math.Min(stop,right)-Math.Max(start,left);
                if(overlap<=0) continue;
                if(part.Id!=0 || !Inside(part) ||
                   raw[i].Objects.Any(Assigned) || raw[i].Additional.Any(Assigned)) return 0;
                bool Assigned(ObjectTrack o)=>o.Missing==0 && SamePart(part,o);
                if(overlap*4<Math.Min(length,width)) {clipped=false;continue;}
                // Do not count the same support twice, even if a duplicate
                // detection arrived with a different extent or mask.
                if(occupied.Any(interval=>start<interval.Stop && stop>interval.Start)) return 0;
                occupied.Add((start,stop));
                support=part;
                lo=Math.Min(lo,start);hi=Math.Max(hi,stop);
                area+=part.Area;span+=width;
                if(width>=length*.75 && SimilarPart(a,part)) whole=part;
            }
            // A disappearing end can shift the centroid abruptly. Require
            // overlap of the shorter footprint and stable pixel density.
            if(span<length*.4 || span>length*1.5 || hi-lo>length*1.5 ||
               Math.Min(hi,right)-Math.Max(lo,left)<.5*Math.Min(hi-lo,right-left) ||
               (double)area*length/(a.Area*span) is <.65 or >1.5) return 0;
            left=lo;right=hi;
            if(clipped)
            {
                if(occupied.Count!=1 || support==null || !Shrinks(last,support) ||
                   path[i].Groups.Any(g=>g.SplitFrom?.Id==a.Id)) clipped=false;
                else last=support;
            }
            if(i<=onset) continue;
            // Both later measurements must independently continue the
            // contraction. Only the band through onset can be certified.
            if(clipped && i>=onset+2) return onset+1;
            if(confirmed!=null && whole!=null && !SamePart(confirmed,whole)) return onset+1;
            confirmed=whole;
        }
        return 0;
    }

    static double BandGap(ObjectTrack band,ObjectTrack before,ObjectTrack after)
    {
        double Signed(ObjectTrack o)=>band.Width>band.Height ?
            2d*(o.Y-band.Y)/(band.Height+o.Height) : 2d*(o.X-band.X)/(band.Width+o.Width);
        double x=Signed(before),y=Signed(after);
        return x*y<=0 ? 0 : Math.Min(Math.Abs(x),Math.Abs(y));
    }

    // Check both paths independently. A real hole, crossing or ambiguous
    // continuation prevents proof, even if the endpoints clear.
    static bool SeparatedThrough(EncounterSample[] path,EncounterSample[] raw,int first,int onset,
        ObjectTrack a,ObjectTrack b,out double min)
    {
        min=double.PositiveInfinity;
        var left=a;var right=b;
        ObjectTrack[]? pieces=null;
        int start=0,hidden=0,bandEnd=0;
        for(int i=first;i<=onset;i++)
        {
            var x=VisiblePart(path[i],a);
            var y=VisiblePart(path[i],b);
            bool Split(int id)=>path[i].Groups.Any(g=>g.SplitFrom?.Id==id);
            if(x!=null && Split(a.Id) || y!=null && Split(b.Id)) return false;
            if(bandEnd>0 && i==bandEnd)
            {
                // The returning measurement must still clear on the short
                // axis. The last hidden longitudinal position is unknown.
                if(x==null || y==null) return false;
                double gap=hidden==a.Id ? BandGap(left,right,y) : BandGap(right,left,x);
                if(gap<1.25) return false;
                min=Math.Min(min,gap);
            }
            if(x==null || y==null)
            {
                if(x==null && y==null) return false;
                int id=x==null ? a.Id : b.Id;
                if(i>=bandEnd && (pieces==null || i>=start+pieces.Length))
                {
                    var anchor=x==null ? left : right;
                    // Group identifiers are local to the capture. Do not
                    // use an unmapped split to verify a late arrival.
                    if(i==0 || VisiblePart(raw[i-1],anchor) is not {} local ||
                       !SamePart(local,anchor) ||
                       path[i-1].Groups.Any(g=>g.SplitFrom?.Id==anchor.Id)) return false;
                    bandEnd=BandEnd(path,raw,i,onset,anchor);
                    pieces=null;
                    if(bandEnd==0)
                    {
                        if(Math.Max(anchor.Width,anchor.Height)>4*Math.Min(anchor.Width,anchor.Height))
                            return false;
                        pieces=Bridge(path,raw,i,anchor);
                        if(pieces==null) return false;
                    }
                    hidden=id;
                    start=i;
                }
                if(id!=hidden) return false;
                if(i<bandEnd)
                {
                    double gap=x==null ? BandGap(left,right,y!) : BandGap(right,left,x);
                    if(gap<1.25) return false;
                    min=Math.Min(min,gap);
                    left=x??left;right=y??right;
                    continue;
                }
                if(Split(hidden)) return false;
                if(x==null) x=pieces![i-start];
                else y=pieces![i-start];
            }
            if(!StillApart(left,right,x!,y!)) return false;
            min=Math.Min(min,Interval(left,right,x!,y!));
            left=x!;right=y!;
        }
        return true;
    }
}
