namespace CopperPlay;

public sealed record SectionAdjustment(int Index,int Observations,int OffsetFields,int Shift,bool Replaced);

// Per-branch state. The reference is known from the original rehearsal.
// Only samples already emitted by this branch may influence the next hold.
public sealed class SectionPilot
{
    readonly InputSegment[] reference,seed;
    readonly PaceObservation[] baseline;
    readonly int[] times;
    readonly int editable;
    readonly PaceTrace gauge;
    readonly AdjustmentSession? learning;
    internal readonly Dictionary<int,AdjustmentContext> Contexts=new();
    public int Support {get;private set;}
    public int Avoided {get;private set;}
    readonly List<SectionAdjustment> changes=[];
    int nextSample=3,nextHold=1;
    public IReadOnlyList<SectionAdjustment> Changes=>changes;

    internal SectionPilot(InputSegment[] reference,InputSegment[] seed,int editable,
        PaceObservation[] baseline,int[] times,PaceTrace gauge,AdjustmentSession? learning=null)
    {
        this.learning=learning;
        this.reference=reference;
        this.seed=seed;
        this.editable=editable;
        this.baseline=baseline;
        this.times=times;
        this.gauge=gauge;
        // Never undo the original experimental edit.
        while(nextHold<editable && SameSlot(nextHold-1)) nextHold++;
    }

    bool SameSlot(int i)=>reference[i].Fields==seed[i].Fields &&
        DemonstrationPolicy.Same(reference[i],seed[i]);

    public void BeforeHold(InputSegment[] plan,int index,IReadOnlyList<double[]> images,
        IReadOnlyList<Indicator[]> bars,Func<InputSegment[],int[],PaceObservation[]>? compare=null)
    {
        int n=images.Count;
        if(index<nextHold || index+1>=editable || n<nextSample || n!=bars.Count ||
           n>times.Length || changes.Count>=6 || !SameSlot(index) || !SameSlot(index+1)) return;
        // Match a sequence rather than one frame. A nearly tied opposite
        // direction is ambiguous even if both beat the nominal position.
        double Error(int end)
        {
            double cost=0;
            for(int k=0;k<3;k++)
            {
                double d=Journey.Error(images[n-1-k],baseline[end-k].Picture);
                if(!(d<=.08)) return double.PositiveInfinity;
                cost+=d*(3-k);
            }
            return cost/6;
        }
        int nominal=n-1;
        double current=Error(nominal);
        if(current<.006 || gauge.Read(bars[nominal]) is not long now) return;
        int first=Math.Max(2,nominal-3),last=Math.Min(times.Length-1,nominal+3);
        int match=nominal;
        double best=current;
        for(int j=first;j<=last;j++)
        {
            double error=Error(j);
            if(error<best) (match,best)=(j,error);
        }
        if(match==nominal || best>.035 || best+.002>=current*.85 ||
           gauge.Values[match] is not long expected || Math.Abs(now-expected)>.25*gauge.Extent) return;
        for(int j=first;j<=last;j++)
            if((j-nominal)*(match-nominal)<0 && Error(j)<=best+.002) return;

        int offset=times[match]-times[nominal];
        var a=plan[index];
        var b=plan[index+1];
        // If a whole slot is displaced, borrow the adjacent demonstrated
        // chord. Otherwise move the next transition within this pair.
        int adjacent=index+Math.Sign(offset);
        bool replace=Math.Abs(offset)>=a.Fields && adjacent<editable && SameSlot(adjacent) &&
            !DemonstrationPolicy.Same(a,reference[adjacent]);
        int shift=0;
        if(replace) plan[index]=a with {Held=reference[adjacent].Held};
        else
        {
            if(DemonstrationPolicy.Same(a,b)) return;
            int bound=offset>0 ? Math.Min(a.Fields/2,InputMacro.MaxDuration-b.Fields)
                               : Math.Min(b.Fields/2,InputMacro.MaxDuration-a.Fields);
            if(bound<=0) return;
            shift=-Math.Sign(offset)*Math.Min(bound,Math.Abs(offset));
            plan[index]=a with {Fields=a.Fields+shift};
            plan[index+1]=b with {Fields=b.Fields-shift};
        }
        if(learning!=null && index+2<plan.Length && gauge.Read(bars[nominal-1]) is long previous &&
           images[nominal].Length==images[nominal-1].Length)
        {
            var following=plan[index+2];
            string controls=System.Text.Json.JsonSerializer.Serialize(new[]{a,b,plan[index],following}
                .Select(p=>p.Held.Order(StringComparer.Ordinal)));
            // A different continuation can reverse a lesson. Keep long-term
            // evidence separate from short probes and from other suffixes.
            if(learning.SectionWide)
            {
                var suffix=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(plan[index..]);
                controls+=(baseline[0].View!=null || baseline[0].GoalDistance!=null ? "|route1|" : "|")+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(suffix));
            }
            var scene=images[nominal];
            var context=new AdjustmentContext(learning.Section,controls,offset,shift,
                a.Fields+b.Fields,(double)now/gauge.Extent,(double)(now-previous)/gauge.Extent,
                scene.ToArray(),scene.Zip(images[nominal-1],(x,y)=>x-y).ToArray());
            int advice=learning.Advice(context);
            if(advice<0)
            {
                plan[index]=a;
                plan[index+1]=b;
                Avoided++;
                return;
            }
            if(advice>0) Support++;
            if(learning.SectionWide) Contexts[index]=context;
            else if(advice==0 && compare!=null)
                learning.Compare(context,gauge,[a,b,following],[plan[index],plan[index+1],following],compare);
        }
        changes.Add(new(index,n,offset,shift,replace));
        nextHold=index+2;
        nextSample=n+3;
    }
}
