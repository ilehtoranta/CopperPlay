namespace CopperPlay;

public sealed record IndicatorDelta(string Kind,int X,int Y,long Actual,long Idle);
public sealed record TrackDelta(int Id,int Dx,int Dy);

public sealed record Indicator(string Kind,int X,int Y,int Width,int Height,long Value,
    int Samples=1,int Changes=0,int Missing=0);
public sealed record ObjectTrack(int Id,int Color,int X,int Y,int Width,int Height,int Area,
    int Dx=0,int Dy=0,int Samples=1,int Missing=0)
{
    public int? FirstColor {get;init;}
    public int? PreviousColor {get;init;}
    public ushort Shape {get;init;}
    // Dense raw measurements only. Never part of an assigned identity.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RegionDistance[]? Regions {get;init;}
    internal ObjectTrack WithoutRegions()=>Regions==null ? this : this with {Regions=null};
    // Segments outside the normal size range are only evidence for an
    // established identity in a dense comparison. Never seed a new track.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RecoveryOnly {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Detached {get;init;}
    internal bool Continues(ObjectTrack prior)=>Id==prior.Id && Missing==0 &&
        (Color==prior.Color || (FirstColor??Color)==(prior.FirstColor??prior.Color));
}
public sealed record VisualMemory(Indicator[] Indicators,ObjectTrack[] Objects,int NextId)
{
    public ObjectGroup[] Groups {get;init;}=[];
    public ComponentLink[] Links {get;init;}=[];
    // A separate bounded reserve keeps established tracks across crowding.
    public ObjectTrack[] Reserve {get;init;}=[];
    // Dense comparisons retain one frame of pre-assignment components.
    // An unassigned neighbour is still evidence against an identity swap.
    private List<ObjectTrack>? PreviousParts {get;init;}
    public ObjectTrack[] MeasuredReserve()=>Reserve.Where(o=>o.Missing==0).ToArray();

    public static VisualMemory Empty { get; }=new([],[],1);

    public ControlPreview Compare(ControlPreview preview,VisualMemory actual,VisualMemory idle)
    {
        var indicators=from f in Indicators where f.Samples>=2 && f.Missing==0
            from a in actual.Indicators where a.Missing==0 && SameField(f,a)
            from b in idle.Indicators where b.Missing==0 && SameField(f,b) && a.Value!=b.Value
            select new IndicatorDelta(f.Kind,f.X,f.Y,a.Value,b.Value);
        var objects=from f in this.ForMotion() where f.Samples>=2 && f.Missing==0
            join a in actual.ForMotion() on f.Id equals a.Id
            join b in idle.ForMotion() on f.Id equals b.Id
            where a.Missing==0 && b.Missing==0 && (a.Dx!=b.Dx || a.Dy!=b.Dy)
            select new TrackDelta(f.Id,a.Dx-b.Dx,a.Dy-b.Dy);
        return preview with {Indicators=indicators.Take(6).ToArray(),Objects=ComponentGroups.DistinctMotion(Groups,actual,idle,objects).Take(6).ToArray()};
    }

    // Look for framed strips in either orientation. Measure occupied length
    // relative to the surrounding colour, allowing multicolour fills.
    private static IEnumerable<Indicator> Bars(int[] image,int width,int height,bool vertical)
    {
        int w=vertical?height:width,h=vertical?width:height;
        int At(int x,int y)=>image[vertical ? x*width+y : y*width+x];
        for(int y=1;y<h-4;y++)
        for(int x=1;x<w-10;x++)
        {
            int edge=At(x,y);
            if(At(x-1,y)==edge || At(x,y-1)==edge) continue;
            int right=x;
            while(right+1<w && At(right+1,y)==edge) right++;
            if(right-x<10 || right==w-1) continue;
            int row=y+1,mid=(right+x)/2;
            while(row<h && At(mid,row)==edge && row-y<5) row++;
            int start=row;
            while(row<h && row-y<=(right-x)/2 && At(x,row)==edge && At(right,row)==edge)
            {
                if(At(mid,row)==edge && Enumerable.Range(x,right-x+1).All(i=>At(i,row)==edge)) break;
                row++;
            }
            if(row>=h || row-start<2 || row-y>(right-x)/2 || At(mid,row)!=edge ||
                !Enumerable.Range(x,right-x+1).All(i=>At(i,row)==edge)) continue;
            int background=At(x-1,start);
            if(background==edge || At(right+1,start)!=background) continue;
            int filled=0,columns=0,transitions=0;
            bool previous=false;
            for(int i=x+1;i<right;i++)
            {
                int sample=At(i,(row+start)/2);
                if(sample==edge) continue;
                if(At(i,start)!=sample || At(i,row-1)!=sample){ columns=0; break; }
                bool on=sample!=background;
                if(columns++>0 && previous!=on) transitions++;
                if(on) filled++;
                previous=on;
            }
            if(columns<8 || transitions>1) continue;
            yield return new(vertical?"vertical":"horizontal",vertical?y:x,vertical?x:y,
                vertical?row-y+1:right-x+1,vertical?right-x+1:row-y+1,filled);
        }
    }

    public static Indicator[] ReadBars(int[] image,int width)
    {
        if(width<=0 || image.Length==0 || image.Length%width!=0) throw new ArgumentException();
        int height=image.Length/width;
        return Bars(image,width,height,false).Concat(Bars(image,width,height,true)).Take(16).ToArray();
    }

    // Motion is stored in pixels per observation. Rescale the prediction
    // when a rollout switches from input-length observations to dense ones.
    public VisualMemory AtInterval(int prior,int next)
    {
        if(prior<=0 || next<=0 || prior==next) return this;
        int Scale(int value)=>(int)Math.Round(value*(double)next/prior);
        ObjectTrack Adjust(ObjectTrack o)=>o with {Dx=Scale(o.Dx),Dy=Scale(o.Dy)};
        return this with {Objects=Objects.Select(Adjust).ToArray(),Reserve=Reserve.Select(Adjust).ToArray(),
            Groups=Groups.Select(g=>g.SplitFrom is {} a ? g with {SplitFrom=Adjust(a)} : g).ToArray()};
    }

    public VisualMemory Observe(int[] image,int width,IEnumerable<Indicator>? numbers=null,
        CameraMotion camera=default)=>ObserveCore(image,width,numbers,camera,null);

    public VisualMemory ObserveWithDetections(int[] image,int width,Action<ObjectTrack[]> capture)=>
        ObserveCore(image,width,null,default,capture,true);

    internal VisualMemory ObserveComponents(int[] image,int width,Action<ObjectTrack[]> capture)=>
        ObserveCore(image,width,null,default,capture);

    private VisualMemory ObserveCore(int[] image,int width,IEnumerable<Indicator>? numbers,
        CameraMotion camera,Action<ObjectTrack[]>? capture,bool regions=false)
    {
        if(width<=0 || image.Length==0 || image.Length%width!=0) throw new ArgumentException();
        int height=image.Length/width;
        var readings=ReadBars(image,width).Concat((numbers??[]).Take(24)).ToList();
        var fields=new List<Indicator>();
        foreach(var old in Indicators)
        {
            int k=readings.FindIndex(f=>SameField(old,f));
            if(k<0)
            {
                if(old.Missing<2) fields.Add(old with {Missing=old.Missing+1});
                continue;
            }
            var hit=readings[k];
            readings.RemoveAt(k);
            fields.Add(hit with {Samples=old.Samples+1,Changes=old.Changes+(old.Value!=hit.Value?1:0)});
        }
        fields.AddRange(readings);
        Dictionary<ObjectTrack,int>? seeds=regions ? [] : null;
        var candidates=Components(image,width,height,fields,capture==null ? 64 : 192,seeds);
        if(seeds!=null)
        {
            var starts=candidates.TakeWhile(o=>!o.RecoveryOnly).Take(64).Select(o=>seeds[o]).ToArray();
            var save=capture!;
            capture=raw=>
            {
                RegionDistance.Measure(image,width,starts,raw);
                save(raw);
            };
        }
        for(int i=0;i<candidates.Count;i++) candidates[i]=WithShape(candidates[i],image,width);
        return AssociateFrame(fields,candidates,camera,image,width,capture);
    }

    static ObjectTrack WithShape(ObjectTrack part,int[] image,int width)
    {
        int left=part.X-(part.Width-1)/2,top=part.Y-(part.Height-1)/2;
        int bits=0;
        for(int y=0;y<4;y++)
        for(int x=0;x<4;x++)
            if(image[(top+(2*y+1)*part.Height/8)*width+left+(2*x+1)*part.Width/8]==part.Color)
                bits|=1<<(4*y+x);
        return part with {Shape=(ushort)bits};
    }

    internal VisualMemory AssociateFrame(List<Indicator> fields,List<ObjectTrack> candidates,CameraMotion camera,
        int[]? pixels=null,int width=0,Action<ObjectTrack[]>? capture=null)
    {
        var ordinary=candidates.Count==0 || !candidates[^1].RecoveryOnly ? candidates :
            candidates.Where(o=>!o.RecoveryOnly).ToList();
        var after=Associate(fields,ordinary.Count>64 ? ordinary.GetRange(0,64) : ordinary,camera,
            capture!=null || pixels==null);
        var contours=pixels==null ? candidates.Where(o=>o.Detached).ToArray() :
            ComponentContours.Find(pixels,width,fields,after).Distinct().Take(16)
                .Select(o=>WithShape(o,pixels,width)).ToArray();
        capture?.Invoke([..candidates,..contours]);
        after=ComponentContours.Restore(this,after,contours,camera);
        return ComponentGroups.Update(this,after,ordinary,camera);
    }

    // A compact object can extend along one axis without scaling along
    // the other. Require agreement of the two stable edges, the projected
    // centre or one end, and the relative pixel occupancy.
    static bool Deforms(ObjectTrack a,ObjectTrack b,double dx,double dy)
    {
        if(a.Color!=b.Color || a.Samples<3 || a.Missing>1 ||
           Math.Min(Math.Min(a.Width,a.Height),Math.Min(b.Width,b.Height))<4 ||
           a.Shape==0 || b.Shape==0 ||
           System.Numerics.BitOperations.PopCount((uint)(a.Shape^b.Shape))>3) return false;
        double f1=(double)a.Area/(a.Width*a.Height),f2=(double)b.Area/(b.Width*b.Height);
        // Sparse silhouettes need a stronger normalized mask match.
        if(Math.Abs(f1-f2)>.12 || Math.Min(f1,f2)<.65 &&
            (a.Shape!=b.Shape || Math.Min(f1,f2)<.25 || Math.Abs(f1-f2)>.04)) return false;
        bool Axis(int length,int next,int breadth,int other,double along,double across)
        {
            double ratio=(double)next/length;
            return ratio is >=.24 and <=4.2 && (ratio<.65 || ratio>1.55) &&
                Math.Abs(breadth-other)<=Math.Max(1,breadth/10) && Math.Abs(across)<=1.5 &&
                (Math.Abs(along)<=1.5 ||
                 Math.Abs(Math.Abs(along)-Math.Abs(next-length)*.5)<=1);
        }
        return Axis(a.Width,b.Width,a.Height,b.Height,dx,dy) ||
               Axis(a.Height,b.Height,a.Width,b.Width,dx,dy);
    }

    // A component splitting or rejoining moves its centroid along its long
    // axis. Do not follow that velocity onto a wider neighbouring row when
    // both transverse edges and most of the original span are still visible.
    static bool Aligned(ObjectTrack a,ObjectTrack part)
    {
        bool horizontal=a.Width>a.Height;
        int length=horizontal ? a.Width : a.Height;
        int next=horizontal ? part.Width : part.Height;
        int along=horizontal ? part.X-a.X : part.Y-a.Y;
        int across=horizontal ? part.Y-a.Y : part.X-a.X;
        int change=horizontal ? part.Height-a.Height : part.Width-a.Width;
        if(part.Color!=a.Color || Math.Abs(across)>1 || Math.Abs(change)>1 ||
           next<length*.75 || next>2*length || 2*Math.Abs(along)>next-length*.5) return false;
        double fill=(double)part.Area/a.Area*a.Width*a.Height/(part.Width*part.Height);
        return fill is >=.75 and <=1.33;
    }

    static bool CrossesRival(ObjectTrack a,ObjectTrack b,List<ObjectTrack> previous,List<ObjectTrack> candidates)
    {
        if(a.Samples<4 || a.Missing!=0 || a.Color!=b.Color) return false;
        bool horizontal=a.Width>a.Height;
        int Length(ObjectTrack o)=>horizontal ? o.Width : o.Height;
        int Breadth(ObjectTrack o)=>horizontal ? o.Height : o.Width;
        int Along(ObjectTrack o)=>horizontal ? o.X : o.Y;
        int Across(ObjectTrack o)=>horizontal ? o.Y : o.X;
        int length=Length(a),breadth=Breadth(a);
        int centre=Along(a),level=Across(a);
        if(breadth<4 || length<2*breadth || Breadth(b)<breadth*1.5 ||
           Math.Abs(Across(b)-level)<breadth*.5 ||
           Math.Abs(horizontal ? a.Dy : a.Dx)>1 || Math.Abs(Along(b)-centre)<length*.5) return false;
        // The rival was visible alongside the track, even if it did not
        // win an ID. A change in scale or direction alone is insufficient.
        if(!previous.Exists(o=>o.Color==b.Color && Math.Abs(o.X-b.X)<=Math.Max(2,b.Width/8) &&
            Math.Abs(o.Y-b.Y)<=Math.Max(2,b.Height/8) &&
            Math.Abs(o.Width-b.Width)<=b.Width/8 && Math.Abs(o.Height-b.Height)<=b.Height/8 &&
            Math.Abs(o.Area-b.Area)<=b.Area/5)) return false;
        return candidates.Exists(part=>Aligned(a,part));
    }

    private VisualMemory Associate(List<Indicator> fields,List<ObjectTrack> candidates,CameraMotion camera,bool dense)
    {
        var prior=Objects.Concat(Reserve).ToArray();
        var result=new List<ObjectTrack>();
        int next=NextId;
        // Mutual nearest matches only. Missing predictions never count as observations.
        var pairs=new List<(int prior,int current,double cost)>();
        for(int i=0;i<prior.Length;i++)
        for(int j=0;j<candidates.Count;j++)
        {
            var a=prior[i];var b=candidates[j];
            bool change=a.Color!=b.Color;
            bool resize=Math.Max(a.Area,b.Area)>3L*Math.Min(a.Area,b.Area);
            if(a.Samples<2 && (resize || change && (a.Shape!=b.Shape || a.Width!=b.Width ||
                a.Height!=b.Height || a.Area!=b.Area || a.Missing>0))) continue;
            double dx=b.X-(double)a.X-camera.X-a.Dx*(1d+a.Missing);
            double dy=b.Y-(double)a.Y-camera.Y-a.Dy*(1d+a.Missing);
            double distance=Math.Sqrt(dx*dx+dy*dy);
            int span=Math.Max(a.Width,a.Height);
            if((resize || a.Missing>0) && Deforms(a,b,dx,dy) &&
               // Another fragment in the previous footprint makes an
               // apparent contraction ambiguous. Check the reverse for growth.
               !candidates.Any(t=>t!=b && t.Color==a.Color && t.Area>=a.Area*.1 &&
                   2*Math.Abs(t.X-a.X-camera.X-a.Dx)<a.Width+t.Width &&
                   2*Math.Abs(t.Y-a.Y-camera.Y-a.Dy)<a.Height+t.Height) &&
               !prior.Any(t=>t.Id!=a.Id && t.Missing==0 && t.Color==a.Color &&
                   2*Math.Abs(t.X+camera.X+t.Dx-b.X)<t.Width+b.Width &&
                   2*Math.Abs(t.Y+camera.Y+t.Dy-b.Y)<t.Height+b.Height))
            {
                // Prefer a regular continuation when one is available.
                pairs.Add((i,j,10+distance));
                continue;
            }
            if(distance>Math.Max(12,span)*Math.Min(2,1+a.Missing)) continue;
            // A strip that grows past the foreground cutoff can leave a
            // much shorter same-colour fragment as its only candidate.
            // Its long axis gives a large search radius. A contraction
            // must still overlap the predicted or paused footprint.
            if(!change && a.Missing==0 && a.Samples>=2 && span>4*Math.Min(a.Width,a.Height))
            {
                bool horizontal=a.Width>a.Height;
                int length=horizontal ? b.Width : b.Height;
                double predicted=horizontal ? dx : dy;
                double paused=predicted+(horizontal ? a.Dx : a.Dy);
                if(length<span*.65 && 2*Math.Min(Math.Abs(predicted),Math.Abs(paused))>=span+length)
                    continue;
            }
            // A crowded frame can push the true continuation out of the
            // foreground list. Do not hand its identity to a dissimilar
            // silhouette that barely overlaps either expected footprint.
            if(candidates.Count==64 && a.Area<=candidates[^1].Area*1.25 &&
               a.Samples>=3 && !change && a.Missing==0 && a.Shape!=0 && b.Shape!=0 &&
               (Math.Abs(b.Width-a.Width)>a.Width*.25 || Math.Abs(b.Height-a.Height)>a.Height*.25) &&
               System.Numerics.BitOperations.PopCount((uint)(a.Shape^b.Shape))>3 &&
               (Math.Min(Math.Abs(dx),Math.Abs(dx+a.Dx))>=.4*(a.Width+b.Width) ||
                Math.Min(Math.Abs(dy),Math.Abs(dy+a.Dy))>=.4*(a.Height+b.Height))) continue;
            double cost=distance+Math.Abs(a.Width-b.Width)+Math.Abs(a.Height-b.Height);
            if(change || resize || a.Missing>0)
            {
                double sx=(double)b.Width/a.Width,sy=(double)b.Height/a.Height;
                double fill=(double)b.Area/a.Area/(sx*sy);
                bool familiar=!change || b.Color==a.PreviousColor || b.Color==a.FirstColor;
                double radius=Math.Clamp(span*.35,3,12)+Math.Min(a.Missing,3);
                // A long thin component gives little latitude across its narrow
                // axis. A previously unseen colour also needs convincing shape
                // agreement, especially with legacy tracks lacking a mask.
                if(Math.Abs(dx)>Math.Max(2,a.Width*.55) || Math.Abs(dy)>Math.Max(2,a.Height*.55)) continue;
                if(!familiar)
                {
                    radius=Math.Min(4,radius);
                    if(sx/sy is <.84 or >1.19 || fill is <.8 or >1.25) continue;
                    if(Math.Min(a.Width,a.Height)*4<span &&
                       (Math.Abs(dx)>1 || Math.Abs(dy)>1 || sx/sy is <.95 or >1.05)) continue;
                }
                if(distance>radius || sx is <.4 or >2.5 || sy is <.4 or >2.5 ||
                   sx/sy is <.66 or >1.52 || fill is <.63 or >1.6 ||
                   System.Numerics.BitOperations.PopCount((uint)(a.Shape^b.Shape))>(familiar?6:3)) continue;
                // Penalize changes in proportions more than uniform growth.
                cost=distance+4*Math.Abs(Math.Log(sx/sy))+2*Math.Abs(Math.Log(fill))+
                    Math.Abs(Math.Log(sx*sy))+a.Missing+(change ? familiar?1:3 : 0);
            }
            pairs.Add((i,j,cost));
        }
        // A paused animation can leave a predicted centre over its neighbour.
        // Preserve a nearby same-colour continuation with stable geometry
        // before considering a palette change on either side of the match.
        var established=new HashSet<int>();
        var claimed=new HashSet<int>();
        foreach(var pair in pairs)
        {
            var a=prior[pair.prior];var b=candidates[pair.current];
            if(a.Color!=b.Color || a.Missing!=0 ||
               Math.Abs(a.Width-b.Width)>Math.Max(1,a.Width/8) ||
               Math.Abs(a.Height-b.Height)>Math.Max(1,a.Height/8) ||
               Math.Abs(a.Area-b.Area)>a.Area/4) continue;
            if(pair.cost>6 && (Math.Abs(b.X-a.X-camera.X)>2 || Math.Abs(b.Y-a.Y-camera.Y)>2)) continue;
            established.Add(pair.prior);
            claimed.Add(pair.current);
        }
        pairs.RemoveAll(p=>prior[p.prior].Color!=candidates[p.current].Color &&
            (established.Contains(p.prior) || claimed.Contains(p.current)));
        var used=new HashSet<int>();
        var byOld=pairs.ToLookup(p=>p.prior);
        var byNew=pairs.ToLookup(p=>p.current);
        for(int i=0;i<prior.Length;i++)
        {
            var old=prior[i];
            var options=byOld[i];
            var match=options.OrderBy(p=>p.cost).FirstOrDefault();
            bool Unique()=>options.Any() && options.Count(p=>p.cost<=match.cost+1)==1 &&
                !byNew[match.current].Any(p=>p.prior!=i && p.cost<=match.cost+1);
            bool matched=Unique();
            if(matched && dense && PreviousParts is {} previous &&
               CrossesRival(old,candidates[match.current],previous,candidates))
            {
                // Recheck both directions. Removing an unused alternative
                // from the global pool would affect other tracks and IDs.
                options=options.Where(p=>!CrossesRival(old,candidates[p.current],previous,candidates));
                match=options.OrderBy(p=>p.cost).FirstOrDefault();
                matched=Unique() && Aligned(old,candidates[match.current]);
            }
            if(matched)
            {
                var b=candidates[match.current];
                used.Add(match.current);
                result.Add(b with {Id=old.Id,Samples=old.Samples+1,
                    FirstColor=old.FirstColor??old.Color,
                    PreviousColor=old.Color==b.Color ? old.PreviousColor : old.Color,
                    Dx=(b.X-old.X-camera.X)/(old.Missing+1),Dy=(b.Y-old.Y-camera.Y)/(old.Missing+1)});
            }
            else if(old.Missing<(old.Samples>=4 ? 6 : 2))
                result.Add(old with {Missing=old.Missing+1,X=old.X+camera.X,Y=old.Y+camera.Y});
        }
        for(int i=0;i<candidates.Count;i++)
            if(!used.Contains(i) && !byNew[i].Any()) result.Add(candidates[i] with {Id=next++});
        var ordered=result.OrderBy(t=>t.Missing).ThenByDescending(t=>t.Samples).ToArray();
        return new(fields.OrderBy(f=>f.Missing).ThenByDescending(f=>f.Samples).Take(32).ToArray(),
            ordered.Take(32).ToArray(),next)
        {
            Reserve=ordered.Skip(32).Where(t=>t.Samples>=2).Take(32).ToArray(),
            PreviousParts=dense ? candidates : null
        };
    }

    public static bool SameField(Indicator a,Indicator b)=>a.Kind==b.Kind &&
        Math.Abs((long)a.Y-b.Y)<=2 && Math.Abs((long)a.Height-b.Height)<=2 &&
        (a.Kind=="number" ? Math.Min(Math.Abs((long)a.X-b.X),Math.Abs((long)a.X+a.Width-b.X-b.Width))<=2 :
        a.X==b.X && a.Width==b.Width);

    internal static List<ObjectTrack> ImpactParts(int[] pixels,int width,Dictionary<ObjectTrack,int> seeds)=>
        Empty.Components(pixels,width,pixels.Length/width,ReadBars(pixels,width).ToList(),64,seeds);

    private List<ObjectTrack> Components(int[] image,int w,int h,List<Indicator> fields,int limit,
        Dictionary<ObjectTrack,int>? seeds)
    {
        var seen=new bool[image.Length];
        var queue=new Queue<int>();
        var parts=new List<ObjectTrack>();
        List<ObjectTrack>? details=limit>64 ? [] : null;
        for(int i=0;i<image.Length;i++)
        {
            if(seen[i]) continue;
            int color=image[i],l=i%w,r=l,t=i/w,b=t,count=0;
            void Visit(int k)
            {
                if(!seen[k] && image[k]==color){seen[k]=true;queue.Enqueue(k);}
            }
            Visit(i);
            while(queue.TryDequeue(out int k))
            {
                int x=k%w,y=k/w;
                l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);count++;
                if(x>0) Visit(k-1);
                if(x+1<w) Visit(k+1);
                if(y>0) Visit(k-w);
                if(y+1<h) Visit(k+w);
            }
            bool detail=count<12 || r-l<2 || b-t<2 || r-l>w/3 || b-t>h/3;
            if(detail && (details==null || count<8 || r-l>w/2 || b-t>h/2)) continue;
            if(fields.Any(f=>l<f.X+f.Width && r>=f.X && t<f.Y+f.Height && b>=f.Y)) continue;
            var part=new ObjectTrack(0,color,(l+r)/2,(t+b)/2,r-l+1,b-t+1,count){RecoveryOnly=detail};
            (detail ? details! : parts).Add(part);
            if(!detail && seeds!=null && !seeds.TryAdd(part,i)) seeds[part]=-1;
        }
        var selected=parts.OrderByDescending(p=>p.Area).Take(limit).ToList();
        if(details!=null)
        {
            // Reserve spare capture slots for edge-on strips. Never evict
            // a two-dimensional component or change foreground detection.
            var ranked=details.OrderBy(p=>p.Width==1 || p.Height==1)
                .ThenByDescending(p=>p.Area).ToArray();
            var retained=ranked.Take(32);
            if(ranked.Length>32 || parts.Count>limit)
            {
                // In clutter, area alone can suppress every measurement of
                // a shrinking object. Keep nearby alternatives for matching,
                // without assigning a track or removing competing regions.
                var anchors=Objects.Concat(Reserve).Where(o=>o.Samples>=3 && o.Missing<=1)
                    .ToLookup(o=>o.Color);
                bool Nearby(ObjectTrack p)=>anchors[p.Color].Any(o=>
                    p.Area*4L>=o.Area && p.Area<=o.Area*3L &&
                    Math.Abs(p.X-o.X)<=Math.Clamp(o.Width/2,8,32)+Math.Min(16,Math.Abs((long)o.Dx)) &&
                    Math.Abs(p.Y-o.Y)<=Math.Clamp(o.Height/2,8,32)+Math.Min(16,Math.Abs((long)o.Dy)));
                var overflow=ranked.Skip(32).Concat(parts.OrderByDescending(p=>p.Area).Skip(limit))
                    .Where(Nearby).OrderByDescending(p=>p.Area).Take(16);
                retained=retained.Concat(overflow.Select(p=>p with {RecoveryOnly=true}));
            }
            selected.AddRange(retained.OrderByDescending(p=>p.Area));
        }
        return selected;
    }
}
