namespace CopperPlay;

// A candidate corridor is a recurring band of similar pixels bounded on
// both sides. Fit its extent and appearance from the observed scene.
public sealed record CourseFrame(int[] Pixels)
{
    internal const int W=96,H=64;
    public static CourseFrame Sample(int[] pixels,int width,int height)
    {
        if(width<=0 || height<=0 || pixels.Length!=checked(width*height))
            throw new ArgumentException("Invalid raster.");
        int left=width,right=-1,top=height,bottom=-1;
        int border=pixels[0]&0xffffff;
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
        {
            if((pixels[y*width+x]&0xffffff)==border) continue;
            left=Math.Min(x,left);right=Math.Max(x,right);
            top=Math.Min(y,top);bottom=Math.Max(y,bottom);
        }
        // Only trim a common outer matte, never zoom to a small moving object.
        if(left==0 || top==0 || right==width-1 || bottom==height-1 || right-left<width/2 || bottom-top<height/2)
            (left,right,top,bottom)=(0,width-1,0,height-1);
        var data=new int[W*H];
        for(int y=0;y<H;y++)
        for(int x=0;x<W;x++)
            data[y*W+x]=pixels[(top+(2*y+1)*(bottom-top+1)/(2*H))*width+left+(2*x+1)*(right-left+1)/(2*W)]&0xffffff;
        return new(data);
    }
}

public sealed record CourseBand(int Color,bool Across,int Start,double[] Widths);
public sealed record CourseLesson(string Source,bool Across,Motor Motor,double Shift);
public sealed record CourseResponse(Motor Motor,double Shift);
public sealed record CourseReading(double Offset,double Coverage,double Flow);
public sealed class CourseTracking
{
    public CourseBand? Band {get;set;}
    public CourseReading? Current {get;set;}
    public List<CourseResponse> Responses {get;init;}=[];
    public List<CourseResponse> ReturnPath {get;init;}=[];
    public List<uint> Patterns {get;init;}=[];
    public int Samples {get;set;}
    public int Missing {get;set;}
    public int Departures {get;set;}
    public int Returns {get;set;}
    public bool Displaced {get;set;}
    public int Aligned {get;set;}
    public int Outside {get;set;}
    public int Corrections {get;set;}
    public int[] Previous {get;set;}=[];
    public double Drift {get;set;}
    public Motor? Correction {get;set;}
    public int Consecutive {get;set;}
    public Motor? PendingCorrection {get;set;}
    private const int W=CourseFrame.W,H=CourseFrame.H;

    private static bool Similar(int a,int b)
    {
        int r=(a>>16)-(b>>16),g=((a>>8)&255)-((b>>8)&255),v=(a&255)-(b&255);
        return r*r+g*g+v*v<=32*32;
    }

    private static (int L,int R,int Count) Extent(int[] image,bool across,int row,int color)
    {
        int size=across ? W : H;
        int l=size,r=-1,count=0;
        for(int i=0;i<size;i++)
        {
            if(!Similar(image[across ? row*W+i : i*W+row],color)) continue;
            l=Math.Min(l,i);r=i;count++;
        }
        return (l,r,count);
    }

    private static CourseBand? Fit(int[] image)
    {
        CourseBand? found=null;
        double best=0;
        foreach(bool across in new[]{true,false})
        {
            int length=across ? H : W,size=across ? W : H;
            int span=length/6;
            foreach(int color in image.GroupBy(p=>p).OrderByDescending(g=>g.Count()).Take(16).Select(g=>g.Key))
            {
                var lines=Enumerable.Range(0,length).Select(i=>Extent(image,across,i,color)).ToArray();
                for(int start=0;start+span<=length;start++)
                {
                    double score=0;
                    var widths=new double[span];
                    int valid=0;
                    for(int i=0;i<span;i++)
                    {
                        var (l,r,count)=lines[start+i];
                        double width=r-l+1;
                        if(l<1 || r>=size-1 || width<size*.18 || count<width*.5 ||
                            Math.Abs(l+r+1-size)>.36*size) continue;
                        widths[i]=width;
                        valid++;
                        score+=width/size*(1-Math.Abs(l+r+1-size)/(double)size);
                    }
                    if(valid<span*.8) continue;
                    // Prefer a coherent taper over scattered foreground patches.
                    double taper=Math.Abs(widths.Take(span/3).Where(x=>x>0).DefaultIfEmpty().Average()-
                        widths.TakeLast(span/3).Where(x=>x>0).DefaultIfEmpty().Average())/size;
                    score=score/span*(1+taper);
                    if(score>best) { best=score; found=new(color,across,start,widths); }
                }
            }
        }
        return found;
    }

    public void See(CourseFrame frame,Motor? input,SkillMemory? memory=null,string? source=null)
    {
        var issued=PendingCorrection;
        PendingCorrection=null;
        var image=frame.Pixels;
        if(image.Length!=W*H) throw new InvalidDataException("Invalid route image.");
        if(Band==null && Samples%8==0) Band=Fit(image);
        Samples++;
        if(Band is not {} band) return;
        int size=band.Across ? W : H;
        var offsets=new List<double>();
        int changed=0,area=0;
        uint pattern=2166136261;
        for(int i=0;i<band.Widths.Length;i++)
        {
            double width=band.Widths[i];
            if(width<=0) continue;
            int row=band.Start+i;
            var (l,r,count)=Extent(image,band.Across,row,band.Color);
            if(count<width*.2 || r-l+1>width*1.6 || l==0 && r==size-1) continue;
            double center=l==0 ? r+1-width/2 : r==size-1 ? l+width/2 : (l+r+1)/2.0;
            offsets.Add((center-size/2.0)/width);
            for(int j=l;j<=r;j++)
            {
                int k=band.Across ? row*W+j : j*W+row;
                // Interior structure ignores uniform palette cycling.
                pattern=unchecked((pattern^(Similar(image[k],band.Color) ? 1u : 0u))*16777619);
                if(Previous.Length==image.Length && image[k]!=Previous[k]) changed++;
                area++;
            }
        }
        Previous=image;
        if(offsets.Count<band.Widths.Length*.5)
        {
            Current=null;
            Outside=Aligned=0;
            Patterns.Clear();
            if(++Missing>=10) { Band=null; Displaced=false; Responses.Clear(); Drift=0; }
            return;
        }
        Missing=0;
        double offset=ControlKnowledge.Median(offsets);
        var next=new CourseReading(offset,offsets.Count/(double)band.Widths.Length,changed/(double)area);
        if(Current is {} prior && input!=null)
        {
            double delta=offset-prior.Offset;
            Drift=.5*Drift+.5*delta;
            if(Math.Abs(delta)<.3)
            {
                Responses.Add(new(input,delta));
                if(Displaced && input==issued && Math.Abs(offset)<Math.Abs(prior.Offset))
                {
                    ReturnPath.Add(new(input,delta));
                    if(ReturnPath.Count>64) ReturnPath.RemoveAt(0);
                }
                if(Responses.Count>256) Responses.RemoveAt(0);
            }
        }
        Current=next;
        Outside=Math.Abs(offset)>.38 ? Outside+1 : 0;
        if(!Displaced && Outside>=3) { Displaced=true; Departures++; ReturnPath.Clear(); }
        Aligned=Math.Abs(offset)<.23 && Math.Abs(Drift)<.06 && next.Flow>.01 ? Aligned+1 : 0;
        if(Aligned==0) Patterns.Clear();
        else
        {
            Patterns.Add(pattern);
            if(Patterns.Count>6) Patterns.RemoveAt(0);
        }
        if(Displaced && Aligned>=5 && Patterns.Distinct().Count()>=4)
        {
            Displaced=false;
            Returns++;
            // Transfer only repeated corrective effects, never an old route,
            // palette, position or a claim that the objective was reached.
            if(memory==null || source==null) return;
            foreach(var group in ReturnPath.GroupBy(x=>x.Motor))
            {
                double shift=group.Average(x=>x.Shift);
                if(group.Count()<3 || Math.Abs(shift)<.003 ||
                   memory.CourseLessons.Any(x=>x.Source==source && x.Motor==group.Key)) continue;
                memory.CourseLessons.Add(new(source,band.Across,group.Key,shift));
                if(memory.CourseLessons.Count>64) memory.CourseLessons.RemoveAt(0);
            }
        }
    }

    public Motor? Select(Motor[] menu,SkillMemory? memory=null)
    {
        PendingCorrection=null;
        if(Current is not {} view || !Displaced || Math.Abs(view.Offset+2*Drift)<.12 ||
           view.Offset*Drift<0 && Math.Abs(Drift)>.035)
        {
            Consecutive=0;
            return null;
        }
        double sign=Math.Sign(view.Offset);
        var action=Responses.GroupBy(x=>x.Motor)
            .Where(g=>g.Count()>=3 && menu.Contains(g.Key))
            .Select(g=>new {Motor=g.Key,Gain=g.TakeLast(24).Sum(x=>-sign*x.Shift)/(2+Math.Min(24,g.Count()))})
            .Where(x=>x.Gain>.003).OrderByDescending(x=>x.Gain).FirstOrDefault();
        // A transferred effect is tentative. Stop using it as soon as
        // repeated local observations can settle its direction.
        var motor=action?.Motor ?? memory?.CourseLessons.LastOrDefault(x=>x.Across==Band?.Across &&
            menu.Contains(x.Motor) && sign*x.Shift<0 && Responses.Count(r=>r.Motor==x.Motor)<3)?.Motor;
        if(motor==null) return null;
        if(motor!=Correction) { Correction=motor; Consecutive=0; }
        // Interleave with the movement policy so correction cannot starve propulsion.
        if(++Consecutive>2) { Consecutive=0; return null; }
        Corrections++;
        PendingCorrection=Correction;
        return Correction;
    }
}