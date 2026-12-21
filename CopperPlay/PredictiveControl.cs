namespace CopperPlay;

// Displacements in raster pixels per simulation field, not physical units.
public sealed record MotionEstimate(double Speed,double X,double Y,double Stability,int Tracks)
{
    public bool Reliable => Tracks>=4;
    public bool Scrolling { get; init; }
    public bool BroadFlow { get; init; }
    internal Dictionary<uint,(double X,double Y,double Stability)>? Flow { get; init; }
    public MotionEstimate Summary()=>this with {Flow=null};
}

public sealed record ControlPreview(string Control,string Target,int Fields,MotionEstimate Motion,
    double Advantage,int Feedback)
{
    public int Matched { get; init; }
    public double ForwardGain { get; init; }
    public double Drift { get; init; }
    public string Assessment { get; init; }="unknown";
    public IndicatorDelta[] Indicators { get; init; }=[];
    public TrackDelta[] Objects { get; init; }=[];
    public SoundCue[] Sounds { get; init; }=[];
}

public static class PredictiveControl
{
    // Match distinctive patches in three frames. Reject repeated texture,
    // stationary overlays and displacements too large for a local track.
    public static MotionEstimate Measure(int[] first,int[] middle,int[] last,int width,int interval)
    {
        if(width<=0 || interval<=0 || first.Length%width!=0 ||
            first.Length!=middle.Length || first.Length!=last.Length) throw new ArgumentException();
        int height=first.Length/width;
        Dictionary<uint,int> Features(int[] pixels)
        {
            var result=new Dictionary<uint,int>();
            for(int y=2;y<height-2;y++)
            for(int x=2;x<width-2;x++)
            {
                int i=y*width+x;
                if(pixels[i]==pixels[i+2] && pixels[i]==pixels[i+2*width]) continue;
                uint key=2166136261;
                for(int v=-2;v<=2;v+=2)
                for(int u=-2;u<=2;u+=2)
                    key=unchecked((key^(uint)pixels[i+v*width+u])*16777619);
                if(!result.TryAdd(key,i)) result[key]=-1;
            }
            return result;
        }
        var a=Features(first);
        var b=Features(middle);
        var c=Features(last);
        // A translation must span a broad area. A single moving object
        // against a uniform background must retain its own displacement.
        CameraMotion Pan(Dictionary<uint,int> other)
        {
            var votes=b.Where(p=>p.Value>=0 && other.TryGetValue(p.Key,out int q) && q>=0 && q!=p.Value)
                .GroupBy(p=>new CameraMotion(other[p.Key]%width-p.Value%width,
                    other[p.Key]/width-p.Value/width)).ToArray();
            var best=votes.MaxBy(g=>g.Count());
            if(best==null || best.Count()<12 || best.Count()*2<=votes.Sum(g=>g.Count())) return default;
            int dx=best.Max(p=>p.Value%width)-best.Min(p=>p.Value%width);
            int dy=best.Max(p=>p.Value/width)-best.Min(p=>p.Value/width);
            return dx>=width/2 || dy>=height*2/3 ? best.Key : default;
        }
        var back=Pan(a);
        var ahead=Pan(c);
        bool scrolling=back!=default || ahead!=default;
        var flow=new Dictionary<uint,(double X,double Y,double Stability)>();
        int left=width,right=0,top=height,bottom=0;
        var tracks=new List<(double speed,double x,double y,double stability)>();
        static double Length(double x,double y)=>Math.Sqrt(x*x+y*y);
        foreach(var (key,j) in b)
        {
            if(j<0 || !a.TryGetValue(key,out int i) || i<0 || !c.TryGetValue(key,out int k) || k<0) continue;
            double x=j%width-i%width,y=j/width-i/width,u=k%width-j%width,v=k/width-j/width;
            if(i==j && k==j) continue;
            x+=back.X; y+=back.Y; u-=ahead.X; v-=ahead.Y;
            double distance=Length(x,y)+Length(u,v);
            if(distance==0 || distance>Math.Min(width,height)/2.0) continue;
            double consistency=1-Length(u-x,v-y)/distance;
            flow[key]=(u/interval,v/interval,consistency);
            left=Math.Min(left,j%width); right=Math.Max(right,j%width);
            top=Math.Min(top,j/width); bottom=Math.Max(bottom,j/width);
            tracks.Add((distance/2/interval,u/interval,v/interval,consistency));
        }
        if(tracks.Count==0) return new(0,0,0,0,0){Scrolling=scrolling,Flow=flow};
        double Median(Func<(double speed,double x,double y,double stability),double> f)=>
            tracks.Select(f).Order().ElementAt(tracks.Count/2);
        return new(Median(t=>t.speed),Median(t=>t.x),Median(t=>t.y),
            tracks.Average(t=>t.stability),tracks.Count){Scrolling=scrolling,Flow=flow,
                BroadFlow=right-left>=width/2 || bottom-top>=height*2/3};
    }

    // Compare against inaction over the same horizon. If a desired direction
    // is unknown prefer continuity, never assume a particular screen axis.
    public static ControlPreview Evaluate(string control,string target,int fields,MotionEstimate motion,
        MotionEstimate idle,PixelPoint? direction=null)
    {
        if(fields<1) throw new ArgumentOutOfRangeException(nameof(fields));
        double Heading(MotionEstimate m)
        {
            if(direction==null && (!idle.Reliable || idle.Stability<.5)) return 0;
            double x=direction?.X ?? idle.X,y=direction?.Y ?? idle.Y;
            double scale=Math.Sqrt((x*x+y*y)*(m.X*m.X+m.Y*m.Y));
            return scale<1e-8 ? 0 : (x*m.X+y*m.Y)/scale;
        }
        double score=0;
        bool risky=false;
        if(motion.Reliable)
        {
            double baseline=idle.Reliable ? idle.Speed : 0;
            double gain=(motion.Speed-baseline)/Math.Max(.01,motion.Speed+baseline);
            double heading=Heading(motion);
            double minimum=idle.Reliable ? Math.Clamp(idle.Stability*.8,.25,.55) : .55;
            risky=motion.Stability<minimum || heading<-.25 || gain<-.3;
            score=2*gain+2*(motion.Stability-(idle.Reliable ? idle.Stability : .5))
                +heading-(idle.Reliable ? Heading(idle) : 0);
        }
        int matched=0;
        double forward=0,drift=0,stability=0;
        string assessment="unknown";
        if(motion.Flow!=null && idle.Flow!=null && direction==null)
        {
            // Project each patch on its own idle heading. Opposite sides
            // of an expanding scene need not travel in the same direction.
            foreach(var (key,v) in motion.Flow)
            {
                if(!idle.Flow.TryGetValue(key,out var b)) continue;
                double speed=Math.Sqrt(b.X*b.X+b.Y*b.Y);
                if(speed==0 || b.Stability<.2) continue;
                double scale=speed*(speed+Math.Sqrt(v.X*v.X+v.Y*v.Y));
                forward+=(v.X*b.X+v.Y*b.Y-speed*speed)/scale;
                drift+=Math.Abs(v.X*b.Y-v.Y*b.X)/scale;
                stability+=v.Stability-b.Stability;
                matched++;
            }
            // A few survivors among hundreds of changing features cannot
            // justify a reversal or acceleration verdict for the scene.
            if(matched>=4 && matched*20L>=Math.Max(motion.Tracks,idle.Tracks))
            {
                forward/=matched; drift/=matched; stability/=matched;
                bool lost=idle.Tracks>=16 && motion.Tracks<idle.Tracks*.6 && motion.Stability<idle.Stability-.1;
                bool unstable=drift>.28 || stability<-.25 || forward<-.25 || lost;
                risky=unstable || motion.Stability<.25;
                // Parallax and animated backgrounds can move as a wide band
                // without a single majority shift. Require local evidence.
                bool broad=motion.BroadFlow || idle.BroadFlow;
                bool gain=!broad && !risky && forward>.04 && drift<.18 && stability>=-.1;
                assessment=unstable ? "unstable" : broad ? "background" : gain ? "aligned gain" : "neutral";
                score=Math.Min(gain ? 3 : 0,4*forward+2*stability-3*drift);
                if(unstable) score=Math.Min(-1,score);
            }
            else
            {
                forward=drift=0;
                // Incomparable features cannot establish acceleration.
                score=0;
                assessment=motion.Scrolling && !motion.Reliable ? "scroll only" : "unmatched";
            }
        }
        if(motion.Scrolling && !motion.Reliable) assessment="scroll only";
        return new(control,target,fields,motion.Summary(),Math.Clamp(score,-3,3),
            risky || !motion.Reliable ? Math.Max(1,fields/3) : fields)
            {Matched=matched,ForwardGain=forward,Drift=drift,Assessment=assessment};
    }
}
