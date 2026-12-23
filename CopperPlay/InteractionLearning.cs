namespace CopperPlay;

// Row order is neither, A alone, B alone, A then B. Every row spends
// exactly the same time in each slot, including the final release.
public sealed record InteractionTrial(InputSegment A,InputSegment B,int[] Fields,int[][][] Frames)
{
    public static InteractionTrial Run(InputSegment a,InputSegment b,
        Func<InputSegment[],int[][]> observe,CancellationToken cancel=default)
    {
        if(a.Fields is <1 or >InputMacro.MaxDuration || b.Fields is <1 or >InputMacro.MaxDuration)
            throw new ArgumentOutOfRangeException();
        int delay=Math.Clamp(a.Fields+b.Fields,24,InputMacro.MaxDuration);
        int[][][] frames=new int[4][][];
        for(int row=0;row<4;row++)
        {
            cancel.ThrowIfCancellationRequested();
            var images=observe([(row&1)!=0 ? a : new([],a.Fields,0,0),
                (row&2)!=0 ? b : new([],b.Fields,0,0),new([],delay,0,0)]);
            if(images.Length!=3 || images.Any(p=>p.Length==0 || p.Length!=(frames[0]??images)[0].Length))
                throw new InvalidDataException("Mismatched interaction observations.");
            frames[row]=images;
        }
        if(!frames[0][0].SequenceEqual(frames[2][0]) || !frames[1][0].SequenceEqual(frames[3][0]))
            throw new InvalidDataException("Identical prefixes disagreed before the second intervention.");
        return new(a,b,[a.Fields,a.Fields+b.Fields,a.Fields+b.Fields+delay],frames);
    }

    // Reject readings inconsistent with duplicate frames. A visual change
    // by itself has no sign and is never used as a reward.
    public bool Consistent(double[] values)
    {
        if(!InteractionEvidence.ValidValues(values)) return false;
        for(int i=0;i<12;i++)
            for(int j=0;j<i;j++)
                if(values[i]!=values[j] && Frames[i/3][i%3].SequenceEqual(Frames[j/3][j%3])) return false;
        return true;
    }

    public int[] Sheet(int width,int height)
    {
        int[] pixels=new int[checked(width*height*12)];
        for(int row=0;row<4;row++)
        for(int col=0;col<3;col++)
        {
            var frame=Frames[row][col];
            if(frame.Length!=width*height) throw new InvalidDataException("Invalid interaction frame.");
            for(int y=0;y<height;y++)
                Array.Copy(frame,y*width,pixels,((row*height+y)*3+col)*width,width);
        }
        return pixels;
    }
}

public sealed record InteractionEffect(double A,double B,double Together,double Extra);
public sealed record InteractionEvidence(string Source,string Scope,double[] Context,InputSegment First,
    InputSegment Second,string Metric,int Direction,double[] Values)
{
    public static bool ValidValues(double[]? v)=>v is {Length:12} && v[0]==v[6] && v[3]==v[9] &&
        v.All(x=>double.IsFinite(x) && Math.Abs(x)<=1e12);

    // Positive means better in the declared metric. Extra is the change in
    // B's effect caused by preceding it with A (difference in differences).
    public InteractionEffect Effect(int column)
    {
        if((uint)column>=3) throw new ArgumentOutOfRangeException(nameof(column));
        double Delta(int row)=>Direction*(Values[row*3+column]-Values[column]);
        return new(Delta(1),Delta(2),Delta(3),Delta(3)-Delta(1)-Delta(2));
    }
}

public sealed record InteractionAdvice(InputSegment First,InputSegment Second,string Metric,int Delay,
    InteractionEffect Immediate,InteractionEffect AfterSecond,InteractionEffect Delayed,
    int Samples,int Helped,int Hurt,int PositiveExtra,int NegativeExtra);

public sealed class InteractionMemory
{
    public const int Limit=12;
    public List<InteractionEvidence> Trials {get;init;}=[];

    public static bool Valid(InteractionEvidence? e)=>e is {Source.Length:64,Scope.Length:64,
        Context.Length:SensoryInput.FeatureCount,First:not null,Second:not null,Metric.Length:>0 and <=100,
        Direction:1 or -1} && e.Source.All(Uri.IsHexDigit) && e.Scope.All(Uri.IsHexDigit) &&
        e.Context.All(x=>double.IsFinite(x) && Math.Abs(x)<=1) &&
        !string.IsNullOrWhiteSpace(e.Metric) && InteractionEvidence.ValidValues(e.Values);

    private static string Key(InputSegment input)=>System.Text.Json.JsonSerializer.Serialize(
        input with {Held=input.Held.Order(StringComparer.Ordinal).ToArray()});

    public void Learn(InteractionEvidence e)
    {
        if(!Valid(e)) throw new InvalidDataException("Invalid interaction evidence.");
        if(!ProgressMeasurement.Separates(e.Values)) return;
        Trials.RemoveAll(t=>!ProgressMeasurement.Separates(t.Values));
        if(Trials.Any(t=>t.Source==e.Source && t.Scope==e.Scope &&
            Key(t.First)==Key(e.First) && Key(t.Second)==Key(e.Second) &&
            string.Equals(t.Metric,e.Metric,StringComparison.OrdinalIgnoreCase))) return;
        Trials.Add(e);
        if(Trials.Count>Limit) Trials.RemoveAt(0);
    }

    public InteractionAdvice[] Recall(string scope,double[] context)
    {
        return Trials.AsEnumerable().Reverse().Where(t=>t.Scope==scope && ProgressMeasurement.Separates(t.Values) && context.Length==t.Context.Length &&
            t.Context.Zip(context,(a,b)=>(a-b)*(a-b)).Average()<=.04*.04)
            .GroupBy(t=>(Key(t.First),Key(t.Second),t.Metric.ToUpperInvariant(),t.Direction))
            .OrderByDescending(g=>g.Count()).Take(3).Select(g=>
            {
                var t=g.First();
                InteractionEffect Mean(int col)
                {
                    var all=g.Select(x=>x.Effect(col)).ToArray();
                    return new(all.Average(x=>x.A),all.Average(x=>x.B),all.Average(x=>x.Together),all.Average(x=>x.Extra));
                }
                var late=g.Select(x=>x.Effect(2)).ToArray();
                return new InteractionAdvice(t.First,t.Second,t.Metric,Math.Clamp(t.First.Fields+t.Second.Fields,24,120),
                    Mean(0),Mean(1),Mean(2),late.Length,late.Count(x=>x.Together>0),late.Count(x=>x.Together<0),
                    late.Count(x=>x.Extra>0),late.Count(x=>x.Extra<0));
            }).ToArray();
    }
}
