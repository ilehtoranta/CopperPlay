namespace CopperPlay;

// All rates are in picture-feature units per emulated field. The model
// estimates visual motion. It has no access to the guest's physical state.
public sealed class MotionTrace
{
    internal readonly double[] Fast,Slow,Previous;
    internal readonly Dictionary<string,(int Dwell,double Trace)> Controls=new(StringComparer.Ordinal);
    internal double PointerX,PointerY;
    public int Fields {get;private set;}

    public MotionTrace(int dimensions)
    {
        Fast=new double[dimensions];
        Slow=new double[dimensions];
        Previous=new double[dimensions];
    }

    public void Observe(double[] before,InputSegment input,double[] after)
    {
        int n=input.Fields;
        if(n<1 || before.Length<Fast.Length || after.Length!=Fast.Length) throw new ArgumentException();
        double quick=Math.Exp(-n/12d),slow=Math.Exp(-n/60d);
        for(int i=0;i<Fast.Length;i++)
        {
            double rate=(after[i]-before[i])/n;
            Previous[i]=after[i]-before[i];
            Fast[i]=quick*Fast[i]+(1-quick)*rate;
            Slow[i]=slow*Slow[i]+(1-slow)*rate;
        }
        foreach(string name in Controls.Keys.Union(input.Held).ToArray())
        {
            var old=Controls.GetValueOrDefault(name);
            bool down=input.Held.Contains(name);
            double trace=slow*old.Trace+(down ? 1-slow : 0);
            if(!down && trace<.001) Controls.Remove(name);
            else Controls[name]=(down ? old.Dwell+n : 0,trace);
        }
        // Relative motion is a single impulse at the beginning of a hold.
        PointerX=slow*(PointerX+input.X);
        PointerY=slow*(PointerY+input.Y);
        Fields+=n;
    }

    // Never infer a control across a gap in a sampled run.
    public static MotionTrace Before(PaceAnchor[] route,int index)
    {
        var trace=new MotionTrace(route[index].Picture.Length);
        int start=index;
        while(start>0 && route[start-1].Fields+route[start-1].Input.Fields==route[start].Fields) start--;
        for(int i=start;i<index;i++)
            trace.Observe(route[i].Picture,route[i].Input,route[i+1].Picture);
        return trace;
    }

    public static MotionTrace From(IReadOnlyList<ControlTransition> history,int dimensions)
    {
        var trace=new MotionTrace(dimensions);
        foreach(var step in history) trace.Observe(step.State,step.Input,step.Next);
        return trace;
    }
}

public sealed class MotionModel
{
    private readonly string[] controls;
    private readonly int dimensions;
    private readonly bool dynamicState;
    private readonly double[,] weights;
    private readonly double[] center,scale;
    private readonly HashSet<string> actions=[];
    public int Samples {get;}
    private static string Key(InputSegment input)=>System.Text.Json.JsonSerializer.Serialize(input.Held.Order(StringComparer.Ordinal));

    private double[] Encode(double[] picture,MotionTrace trace,InputSegment action)
    {
        List<double> x=[1,action.Fields/30d,action.X/100d,action.Y/100d];
        x.AddRange(picture);
        x.AddRange(trace.Previous);
        if(dynamicState)
        {
            x.AddRange(trace.Fast.Select(v=>30*v));
            x.AddRange(trace.Slow.Select(v=>30*v));
            x.AddRange(trace.Fast.Zip(trace.Slow,(a,b)=>30*(a-b)));
            x.Add(trace.PointerX/100);
            x.Add(trace.PointerY/100);
        }
        foreach(var key in controls)
        {
            bool next=action.Held.Contains(key);
            x.Add(next ? action.Fields/30d : 0);
            if(!dynamicState) continue;
            var (dwell,lag)=trace.Controls.GetValueOrDefault(key);
            x.Add(Math.Min(1,dwell/60d));
            x.Add(lag);
            x.Add(next && dwell==0 ? 1 : !next && dwell>0 ? -1 : 0);
        }
        return x.ToArray();
    }

    // Fit a regularized linear model of the next displacement. Each row
    // uses only observations completed before the candidate control.
    public MotionModel(IEnumerable<PaceRun> runs,int dimensions,bool dynamicState=true)
    {
        this.dimensions=dimensions;
        this.dynamicState=dynamicState;
        var data=runs.DistinctBy(r=>r.Id).Take(PartialProgress.Limit).ToArray();
        controls=data.SelectMany(r=>r.Anchors).SelectMany(a=>a.Input.Held)
            .GroupBy(k=>k).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.Ordinal)
            .Take(16).Select(g=>g.Key).ToArray();
        List<(double[] X,double[] Y)> rows=[];
        foreach(var run in data)
        {
            var trace=new MotionTrace(dimensions);
            var anchors=run.Anchors;
            for(int i=0;i+1<anchors.Length;i++)
            {
                var a=anchors[i];
                var b=anchors[i+1];
                if(a.Picture.Length!=dimensions || b.Picture.Length!=dimensions ||
                    b.Fields-a.Fields!=a.Input.Fields)
                {
                    trace=new(dimensions);
                    continue;
                }
                if(trace.Fields>0)
                {
                    actions.Add(Key(a.Input));
                    rows.Add((Encode(a.Picture,trace,a.Input),b.Picture.Zip(a.Picture,(v,u)=>v-u).ToArray()));
                }
                trace.Observe(a.Picture,a.Input,b.Picture);
            }
        }
        Samples=rows.Count;
        int n=rows.Count==0 ? 0 : rows[0].X.Length;
        center=new double[n];
        scale=new double[n];
        weights=new double[n,dimensions];
        if(n==0) return;
        scale[0]=1;
        for(int j=1;j<n;j++)
        {
            center[j]=rows.Average(r=>r.X[j]);
            scale[j]=Math.Max(.01,Math.Sqrt(rows.Average(r=>Math.Pow(r.X[j]-center[j],2))));
        }
        var gram=new double[n,n];
        foreach(var (x,y) in rows)
        {
            Normalize(x);
            for(int j=0;j<n;j++)
            {
                for(int k=0;k<=j;k++) gram[j,k]+=x[j]*x[k];
                for(int k=0;k<dimensions;k++) weights[j,k]+=x[j]*y[k];
            }
        }
        // Cholesky factorization, with one solve per output feature.
        for(int j=0;j<n;j++)
        {
            gram[j,j]+=j==0 ? 1 : Math.Max(10,Samples*.15);
            for(int k=0;k<=j;k++)
            {
                for(int l=0;l<k;l++) gram[j,k]-=gram[j,l]*gram[k,l];
                gram[j,k]=k==j ? Math.Sqrt(gram[j,j]) : gram[j,k]/gram[k,k];
            }
            for(int d=0;d<dimensions;d++)
            {
                for(int k=0;k<j;k++) weights[j,d]-=gram[j,k]*weights[k,d];
                weights[j,d]/=gram[j,j];
            }
        }
        for(int j=n-1;j>=0;j--)
        for(int d=0;d<dimensions;d++)
        {
            for(int k=j+1;k<n;k++) weights[j,d]-=gram[k,j]*weights[k,d];
            weights[j,d]/=gram[j,j];
        }
    }

    private void Normalize(double[] x)
    {
        for(int j=1;j<x.Length;j++) x[j]=Math.Clamp((x[j]-center[j])/scale[j],-4,4);
    }

    // Evaluate the same candidate input and picture twice so this distance
    // measures differences in history, including momentum and button state.
    public double Difference(double[] picture,MotionTrace a,MotionTrace b,InputSegment input)
    {
        var x=Predict(picture,a,input);
        var y=Predict(picture,b,input);
        if(x==null || y==null) return 0;
        return ControlKnowledge.Change(x,y)/Math.Sqrt(x.Length);
    }

    public double[]? Predict(double[] picture,MotionTrace trace,InputSegment action)
    {
        if(Samples<24 || trace.Fields==0 || picture.Length!=dimensions || trace.Fast.Length!=dimensions ||
            action.X!=0 || action.Y!=0 || !actions.Contains(Key(action))) return null;
        var x=Encode(picture,trace,action);
        Normalize(x);
        var delta=new double[dimensions];
        for(int j=0;j<x.Length;j++)
        for(int d=0;d<dimensions;d++) delta[d]+=x[j]*weights[j,d];
        return delta;
    }
}
