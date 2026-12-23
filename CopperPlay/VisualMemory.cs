namespace CopperPlay;

public sealed record IndicatorDelta(string Kind,int X,int Y,long Actual,long Idle);
public sealed record TrackDelta(int Id,int Dx,int Dy);

public sealed record Indicator(string Kind,int X,int Y,int Width,int Height,long Value,
    int Samples=1,int Changes=0,int Missing=0);
public sealed record ObjectTrack(int Id,int Color,int X,int Y,int Width,int Height,int Area,
    int Dx=0,int Dy=0,int Samples=1,int Missing=0);
public sealed record VisualMemory(Indicator[] Indicators,ObjectTrack[] Objects,int NextId)
{
    public static VisualMemory Empty { get; }=new([],[],1);

    public ControlPreview Compare(ControlPreview preview,VisualMemory actual,VisualMemory idle)
    {
        var indicators=from f in Indicators where f.Samples>=2 && f.Missing==0
            from a in actual.Indicators where a.Missing==0 && SameField(f,a)
            from b in idle.Indicators where b.Missing==0 && SameField(f,b) && a.Value!=b.Value
            select new IndicatorDelta(f.Kind,f.X,f.Y,a.Value,b.Value);
        var objects=from f in Objects where f.Samples>=2 && f.Missing==0
            join a in actual.Objects on f.Id equals a.Id
            join b in idle.Objects on f.Id equals b.Id
            where a.Missing==0 && b.Missing==0 && (a.Dx!=b.Dx || a.Dy!=b.Dy)
            select new TrackDelta(f.Id,a.Dx-b.Dx,a.Dy-b.Dy);
        return preview with {Indicators=indicators.Take(6).ToArray(),Objects=objects.Take(6).ToArray()};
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

    public VisualMemory Observe(int[] image,int width,IEnumerable<Indicator>? numbers=null,
        CameraMotion camera=default)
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
        var candidates=Components(image,width,height,fields);
        var result=new List<ObjectTrack>();
        int next=NextId;
        // Mutual nearest matches only. Keep an unmatched prediction for
        // two observations and never use a missing track as measured motion.
        var pairs=new List<(int prior,int current,double cost)>();
        for(int i=0;i<Objects.Length;i++)
        for(int j=0;j<candidates.Count;j++)
        {
            var a=Objects[i];var b=candidates[j];
            if(a.Color!=b.Color || Math.Max(a.Area,b.Area)>3L*Math.Min(a.Area,b.Area)) continue;
            double dx=b.X-(double)a.X-camera.X-a.Dx*(1d+a.Missing);
            double dy=b.Y-(double)a.Y-camera.Y-a.Dy*(1d+a.Missing);
            double distance=Math.Sqrt(dx*dx+dy*dy);
            if(distance>Math.Max(12,Math.Max(a.Width,a.Height))*(1+a.Missing)) continue;
            pairs.Add((i,j,distance+Math.Abs(a.Width-b.Width)+Math.Abs(a.Height-b.Height)));
        }
        var used=new HashSet<int>();
        var byOld=pairs.ToLookup(p=>p.prior);
        var byNew=pairs.ToLookup(p=>p.current);
        for(int i=0;i<Objects.Length;i++)
        {
            var old=Objects[i];
            var match=byOld[i].OrderBy(p=>p.cost).FirstOrDefault();
            if(byOld[i].Any() && byOld[i].Count(p=>p.cost<=match.cost+1)==1 &&
                !byNew[match.current].Any(p=>p.prior!=i && p.cost<=match.cost+1))
            {
                var b=candidates[match.current];
                used.Add(match.current);
                result.Add(b with {Id=old.Id,Samples=old.Samples+1,
                    Dx=(b.X-old.X-camera.X)/(old.Missing+1),Dy=(b.Y-old.Y-camera.Y)/(old.Missing+1)});
            }
            else if(old.Missing<2)
                result.Add(old with {Missing=old.Missing+1,X=old.X+camera.X,Y=old.Y+camera.Y});
        }
        for(int i=0;i<candidates.Count;i++)
            if(!used.Contains(i) && !byNew[i].Any()) result.Add(candidates[i] with {Id=next++});
        return new(fields.OrderBy(f=>f.Missing).ThenByDescending(f=>f.Samples).Take(32).ToArray(),
            result.OrderBy(t=>t.Missing).ThenByDescending(t=>t.Samples).Take(32).ToArray(),next);
    }

    public static bool SameField(Indicator a,Indicator b)=>a.Kind==b.Kind &&
        Math.Abs((long)a.Y-b.Y)<=2 && Math.Abs((long)a.Height-b.Height)<=2 &&
        (a.Kind=="number" ? Math.Min(Math.Abs((long)a.X-b.X),Math.Abs((long)a.X+a.Width-b.X-b.Width))<=2 :
        a.X==b.X && a.Width==b.Width);

    private static List<ObjectTrack> Components(int[] image,int w,int h,List<Indicator> fields)
    {
        var seen=new bool[image.Length];
        var queue=new Queue<int>();
        var parts=new List<ObjectTrack>();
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
            if(count<12 || r-l<2 || b-t<2 || r-l>w/3 || b-t>h/3 ||
                fields.Any(f=>l<f.X+f.Width && r>=f.X && t<f.Y+f.Height && b>=f.Y)) continue;
            parts.Add(new(0,color,(l+r)/2,(t+b)/2,r-l+1,b-t+1,count));
        }
        return parts.OrderByDescending(p=>p.Area).Take(64).ToList();
    }
}
