namespace CopperPlay;

/// <summary>Whole-segment risk and an absolute, comparable endpoint value.</summary>
public sealed record HorizonSample(PlanningBoundary Start, PlanningBoundary End,
    StrategicRisk Risk, double Value, bool Stable);
public sealed record HorizonPlan(InputSegment[] First, PlanningBoundary Expected, int Depth,
    int Trials, int SimulatedFields, string Stop);

/// <summary>Bounded receding-horizon search over host-approved digital inputs.
/// The host supplies isolated simulation and retains checkpoints until search returns.</summary>
public static class AdaptiveContinuation
{
    sealed record Branch(InputSegment[] First, PlanningBoundary Expected, HorizonSample Last);

    public static HorizonPlan? Plan(PlanningBoundary start, IReadOnlySet<string> controls,
        string[][] legal, int[] stages, int width, int fieldBudget, double margin, int variation,
        Func<PlanningBoundary,InputSegment[],HorizonSample> simulate,
        InputSegment[]? preferred = null, CancellationToken cancel = default) =>
        Search(start,controls,legal,stages,width,fieldBudget,margin,variation,simulate,preferred,cancel,0);

    internal static HorizonPlan? Search(PlanningBoundary start, IReadOnlySet<string> controls,
        string[][] legal, int[] stages, int width, int fieldBudget, double margin, int variation,
        Func<PlanningBoundary,InputSegment[],HorizonSample> simulate,
        InputSegment[]? preferred, CancellationToken cancel, long minimum)
    {
        if (start == null || !start.Valid() || stages == null || stages.Length is <1 or >8 ||
            stages.Any(x=>x is <4 or >120) || width is <2 or >8 || variation<0 ||
            !double.IsFinite(margin) || margin<=0 || fieldBudget<0 ||
            controls==null || legal==null || legal.Length is <1 or >32)
            throw new ArgumentException("Invalid horizon configuration.");
        ArgumentNullException.ThrowIfNull(simulate);
        var spans = stages.ToArray();
        var menu = legal.Select(x=>x?.ToArray() ?? throw new ArgumentException(nameof(legal))).ToArray();
        int calls=0, fields=0;
        InputSegment[][] Generate(int depth)
        {
            int offset=(variation%menu.Length+depth)%menu.Length;
            var rotated=menu.Skip(offset).Concat(menu.Take(offset)).ToArray();
            // Phase changes provide alternatives even if holding an input is ineffective.
            var seed=depth==0 && preferred!=null ? preferred : new InputSegment[]{
                new(rotated[0],spans[depth]/2,0,0),
                new(rotated[rotated.Length/2],spans[depth]-spans[depth]/2,0,0)};
            return MacroDiversity.Create(controls,rotated,[seed],[],spans[depth],width);
        }

        HorizonSample Run(PlanningBoundary origin, InputSegment[] plan,int duration)
        {
            cancel.ThrowIfCancellationRequested();
            var copy=TransitionPlans.Copy(plan);
            var result=simulate(origin,copy);
            cancel.ThrowIfCancellationRequested();
            if (!TransitionPlans.Unchanged(plan,copy) || result==null || result.Start!=origin ||
                result.End==null || !result.End.Valid() || result.End.Scope!=origin.Scope ||
                result.End.Revision!=origin.Revision || result.End.Fields!=checked(origin.Fields+duration) ||
                !Enum.IsDefined(result.Risk) || !double.IsFinite(result.Value))
                throw new InvalidDataException("Invalid private simulation result.");
            fields+=duration;
            calls++;
            return result;
        }

        var roots=Generate(0);
        if(roots.Length<2 || roots.Length*spans[0]>fieldBudget) return null;
        var active=new List<Branch>();
        foreach(var plan in roots)
        {
            var sample=Run(start,plan,spans[0]);
            if(sample.Risk==StrategicRisk.Safe) active.Add(new(plan,sample.End,sample));
        }
        for(int depth=1;active.Count>0;depth++)
        {
            var ranked=active.OrderByDescending(x=>x.Last.Value).ToArray();
            var best=ranked[0];
            HorizonPlan Pick(string reason)=>new(TransitionPlans.Copy(best.First),best.Expected,
                depth,calls,fields,reason);
            bool covered=best.Last.End.Fields-start.Fields>=minimum;
            if(covered && best.Last.Stable && (ranked.Length==1 || best.Last.Value-ranked[1].Last.Value>=margin))
                return Pick("stable");
            if(depth==spans.Length) return covered ? Pick("limit") : null;
            if(fields+active.Count*spans[depth]>fieldBudget) return covered ? Pick("budget") : null;

            // A common generated suffix isolates the effect of the first decision.
            // Compare only complete waves of equal elapsed guest time.
            var suffix=Generate(depth)[0];
            var next=new List<Branch>();
            foreach(var branch in active)
            {
                var sample=Run(branch.Last.End,suffix,spans[depth]);
                if(sample.Risk==StrategicRisk.Safe) next.Add(branch with {Last=sample});
            }
            if(next.Count==0) return null;
            active=next;
        }
        return null;
    }
}
