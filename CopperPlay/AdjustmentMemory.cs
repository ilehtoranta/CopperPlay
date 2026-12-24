namespace CopperPlay;

// Outcomes are comparisons of one intervention against the same starting
// state and continuation, not labels for all decisions in a section.
public sealed record AdjustmentContext(string Section,string Controls,int Offset,int Shift,
    int Duration,double Level,double Trend,double[] Scene,double[] Motion);
public sealed record AdjustmentLesson(AdjustmentContext Context,double Gain,double Exit,double Separation)
{
    // Zero retains the earlier short-window interpretation of Exit.
    public int RemainingFields {get;init;}
    public int? ProgressVote {get;init;}
    public bool LostRoute {get;init;}
}

public sealed class AdjustmentMemory
{
    public const int Limit=256;
    public List<AdjustmentLesson> Lessons {get;init;}=[];

    static bool Valid(AdjustmentLesson? lesson)=>lesson is
        {Context:{Section.Length:>0 and <=128,Controls.Length:>0 and <=2048,
         Offset:>=-15360 and <=15360 and not 0,Shift:>=-120 and <=120,Duration:>=2 and <=240,
         Level:>=0 and <=1,Trend:>=-1 and <=1,Scene.Length:>0 and <=64,Motion.Length:>0 and <=64} c,
         ProgressVote:null or -1 or 0 or 1,RemainingFields:>=0 and <=15360,Gain:>=-1 and <=1,Exit:>=-1 and <=1,Separation:>=0 and <=1} &&
        c.Scene.Length==c.Motion.Length && c.Scene.All(double.IsFinite) && c.Motion.All(double.IsFinite);

    public bool Valid()=>Lessons is {Count:<=Limit} && Lessons.All(Valid);

    static bool Same(AdjustmentContext a,AdjustmentContext b)=>
        a.Section==b.Section && a.Controls==b.Controls && a.Offset==b.Offset && a.Shift==b.Shift &&
        a.Duration==b.Duration && a.Level==b.Level && a.Trend==b.Trend &&
        a.Scene.SequenceEqual(b.Scene) && a.Motion.SequenceEqual(b.Motion);

    public bool Learn(AdjustmentLesson lesson)
    {
        if(!Valid(lesson) || Lessons.Any(l=>Same(l.Context,lesson.Context))) return false;
        Lessons.Add(lesson);
        if(Lessons.Count>Limit) Lessons.RemoveAt(0);
        return true;
    }

    // One sample can guide an exact replay. Transfer needs corroboration
    // and no contradictory evidence among comparable conditions.
    public int Advice(AdjustmentContext query)
    {
        int count=0,sign=0;
        bool conflict=false;
        foreach(var l in Lessons)
        {
            var c=l.Context;
            if(c.Section!=query.Section || c.Controls!=query.Controls ||
               Math.Sign(c.Offset)!=Math.Sign(query.Offset) || Math.Sign(c.Shift)!=Math.Sign(query.Shift)) continue;
            int vote=l.RemainingFields>0 ? SectionCredit.Vote(l) :
                l.Gain<=-.01 || l.Exit<=-.04 ? -1 :
                l.Gain>=.01 && l.Exit>=0 && l.Separation<=.045 ? 1:0;
            if(Same(c,query)) return vote;
            if(vote==0 || Math.Abs(c.Level-query.Level)>.08 || Math.Abs(c.Trend-query.Trend)>.06 ||
               Math.Abs(c.Offset-query.Offset)>.3*Math.Abs(query.Offset) ||
               Math.Abs(c.Shift-query.Shift)>.25*Math.Abs(query.Shift) ||
               Math.Abs(c.Duration-query.Duration)>.2*query.Duration ||
               Journey.Error(c.Scene,query.Scene)>.025 || Journey.Error(c.Motion,query.Motion)>.025) continue;
            if(sign!=0 && sign!=vote) conflict=true;
            count++;
            sign=vote;
        }
        return count>=2 && !conflict?sign:0;
    }
}

public sealed class AdjustmentSession(string section,AdjustmentMemory memory)
{
    public bool SectionWide {get;init;}
    public string Section=>section;
    public List<AdjustmentLesson> Pending {get;}=[];
    public int Advice(AdjustmentContext c)=>memory.Advice(c);

    // Keep evidence pending until all candidates have been scored. No trial
    // gets to influence its own comparison or another trial in the same pass.
    public void Compare(AdjustmentContext context,PaceTrace gauge,InputSegment[] original,
        InputSegment[] adjusted,Func<InputSegment[],int[],PaceObservation[]> simulate)
    {
        int end=original.Sum(p=>p.Fields);
        if(end<=context.Duration || adjusted.Sum(p=>p.Fields)!=end || context.Duration<3 ||
            gauge.Extent<=0 || Pending.Count>=12) return;
        int[] times=[context.Duration/2,context.Duration,end];
        var a=simulate(original,times);
        var b=simulate(adjusted,times);
        if(a.Length!=times.Length || b.Length!=times.Length) return;
        var delta=new double[times.Length];
        for(int i=0;i<times.Length;i++)
        {
            if(gauge.Read(a[i].Bars) is not long x || gauge.Read(b[i].Bars) is not long y) return;
            delta[i]=(double)(y-x)/gauge.Extent;
        }
        double separation=Journey.Error(a[^1].Picture,b[^1].Picture);
        if(!(separation<=.075)) return;
        double gain=0;
        for(int i=0;i<times.Length;i++)
            gain+=(times[i]-(i>0?times[i-1]:0))*.5*(delta[i]+(i>0?delta[i-1]:0))/end;
        Pending.Add(new(context,gain,delta[^1],separation));
    }
}
