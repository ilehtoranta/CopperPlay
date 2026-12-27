namespace CopperPlay;

// Offset from the reference to the other centre, in capture pixels.
// Velocity is relative to that same reference, in pixels per field.
public readonly record struct RelativeApproach(int Anchor,int Color,int Field,
    double X,double Y,double Vx,double Vy)
{
    public double Speed=>Math.Sqrt(Vx*Vx+Vy*Vy);
    public double Distance=>Math.Sqrt(X*X+Y*Y);
    public double ClosingSpeed=>-(X*Vx+Y*Vy)/Distance;
    // Signed deviation from a direct approach. The screen y-axis points down.
    public double AngleDegrees=>Math.Atan2(Y*Vx-X*Vy,-(X*Vx+Y*Vy))*180/Math.PI;

    public double ClosestDistance(int horizon)
    {
        double squared=Vx*Vx+Vy*Vy;
        double time=squared==0 ? 0 : Math.Clamp(-(X*Vx+Y*Vy)/squared,0,horizon);
        double x=X+Vx*time,y=Y+Vy*time;
        return Math.Sqrt(x*x+y*y);
    }
}

public sealed record MotionBoundary(int Anchor,int Color,int Field,int Horizon,
    double LargestLossDistance,double SmallestClearDistance)
{
    public bool? Predict(RelativeApproach approach)
    {
        if(approach.Anchor!=Anchor || approach.Color!=Color || approach.Field!=Field ||
           !(approach.Speed>0) || !double.IsFinite(approach.Speed) ||
           !double.IsFinite(approach.ClosingSpeed)) return null;
        double distance=approach.ClosestDistance(Horizon);
        if(distance>=SmallestClearDistance) return false;
        if(approach.ClosingSpeed>0 && distance<=LargestLossDistance) return true;
        return null;
    }
}

// Keep the adjacent losing and clear starts for inspection even when
// evidence from the whole sweep rejects a projected collision radius.
public sealed record MotionComparison(int Duration,int LastLossStart,
    RelativeApproach[] Losing,RelativeApproach[] Clear);

public sealed record MotionStudy(int Field,int CueField,int Horizon,int Measured,int TooLate,
    int Competing,MotionComparison[] Comparisons,MotionBoundary? Boundary)
{
    // Each observed colour occurs at most once per arm. Require equality
    // of the complete set of vectors, independently of component ranking.
    public bool ConflictingApproaches=>Comparisons.Any(a=>a.Losing.Length>0 &&
        Comparisons.Any(b=>a.Losing.Length==b.Clear.Length && a.Losing.All(b.Clear.Contains)));
}

public sealed partial class ImpactProbe
{
    internal RelativeApproach[] Approaches(ImpactProbe reference,int field,int cue)
    {
        List<RelativeApproach> result=[];
        foreach(var p in Passages(reference,field,cue,motion:true))
        {
            if(p.LosingGap<=1 || p.ClearGap<=1 || p.LosingTouch!=0 || p.ClearTouch!=0 ||
               p.FirstPoseDifference!=0 && p.FirstPoseDifference<p.FromField+2) continue;

            // Passages requires four consecutive observations and a unique
            // component of this colour throughout both histories. Repeated
            // images still consume fields. Subtract camera/reference motion
            // before fitting the least-squares slope over the last four.
            double x=0,y=0,vx=0,vy=0;
            int changes=0;
            for(int i=0;i<4;i++)
            {
                var frame=frames[field-4+i]!;
                var part=frame.Parts.Single(o=>o.Body.Color==p.Color).Body;
                var a=frame.Anchor;
                double dx=part.X-a.X+((part.Width+1)%2-(a.Width+1)%2)*.5;
                double dy=part.Y-a.Y+((part.Height+1)%2-(a.Height+1)%2)*.5;
                if(i>0 && (dx!=x || dy!=y)) changes++;
                x=dx;y=dy;
                vx+=(2*i-3)*x;
                vy+=(2*i-3)*y;
            }
            if(changes<2 || vx==0 && vy==0) continue;
            result.Add(new(p.Anchor,p.Color,field,x,y,vx/10,vy/10));
        }
        return result.ToArray();
    }
}

public static partial class ObjectAttribution
{
    static MotionStudy FitMotion(List<BoundarySweep> training,ImpactProbe reference,int field,int cue,int horizon)
    {
        var empty=new MotionStudy(field,cue,horizon,0,0,0,[],null);
        return MeasureMotion(empty,training,reference,true);
    }

    static MotionStudy VerifyMotion(MotionStudy fit,List<BoundarySweep> sweeps,ImpactProbe reference,bool aligned)
    {
        var result=MeasureMotion(fit,sweeps.Skip(2),reference,false);
        return aligned ? result : result with {Boundary=null};
    }

    static MotionStudy MeasureMotion(MotionStudy study,IEnumerable<BoundarySweep> sweeps,
        ImpactProbe reference,bool training)
    {
        List<MotionComparison> comparisons=[..study.Comparisons];
        int measured=study.Measured,late=study.TooLate,competing=study.Competing;
        int field=study.Field,horizon=study.Horizon;
        double low=0,high=double.PositiveInfinity;
        RelativeApproach? first=null;
        bool valid=true;
        foreach(var sweep in sweeps)
        {
            RelativeApproach[] losing=[],clear=[];
            for(int i=0;i<sweep.Arms.Length;i++)
            {
                var arm=sweep.Arms[i];
                bool lost=arm.Loss>0;
                if(lost && arm.Loss<=field)
                {
                    late++;
                    valid=false;
                    continue;
                }
                var candidates=arm.Probe.Approaches(reference,field,study.CueField);
                if(i==sweep.LastLoss-1) losing=candidates;
                if(i==sweep.LastLoss) clear=candidates;
                if(candidates.Length>0) measured++;
                if(candidates.Length>1) competing++;
                if(candidates is not [var approach] || lost && arm.Cue!=study.CueField)
                {
                    valid=false;
                    continue;
                }
                if(!training)
                {
                    // The validation labels never adjust either bound.
                    if(study.Boundary?.Predict(approach)!=lost) valid=false;
                    continue;
                }
                first??=approach;
                if(first.Value.Anchor!=approach.Anchor || first.Value.Color!=approach.Color ||
                   lost && approach.ClosingSpeed<=0) valid=false;
                double distance=approach.ClosestDistance(horizon);
                if(lost) low=Math.Max(low,distance);
                else high=Math.Min(high,distance);
            }
            comparisons.Add(new(sweep.Duration,sweep.LastLoss,losing,clear));
        }
        MotionBoundary? boundary=study.Boundary;
        if(training && first is {} f && high-low>=2 && double.IsFinite(high))
            boundary=new(f.Anchor,f.Color,field,horizon,low,high);
        return study with {Measured=measured,TooLate=late,Competing=competing,
            Comparisons=comparisons.ToArray(),Boundary=valid ? boundary : null};
    }
}
