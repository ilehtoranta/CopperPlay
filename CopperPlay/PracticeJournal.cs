using System.Text.Json;

namespace CopperPlay;

public sealed record SkillAdvice(InputSegment[]? Suggestion,int? DangerLead,int? RestartIndex,bool Exact)
{
    public int ContrastSupport { get; init; }
}
public sealed record PracticedDecision(SkillAdvice Advice,HorizonPlan? Plan)
{
    public int SkillProbes { get; init; }
    public int SkillVerified { get; init; }
}

/// <summary>Single-writer memory for one edition, control layout, objective and practice origin.
/// Similarity can suggest a probe. No stored action is authorized for playback.</summary>
public sealed partial class PracticeJournal
{
    const int SkillLimit=128, LossLimit=64, MaxBytes=8*1024*1024;
    sealed record Lesson(string Start,string End,byte[][] Context,InputSegment[] Move);
    sealed record Archive(int Version,string Scope,string Objective,PracticePoint Origin,
        int Step,int Margin,Lesson[] Skills,PracticePoint[][] Losses,Match[]? Pairs=null,Winner[]? Routes=null,SearchState? Speed=null);

    readonly string scope,objective;
    readonly PracticePoint origin;
    readonly int step,margin;
    readonly HashSet<string> controls;
    readonly List<Lesson> skills=[];
    readonly List<PracticePoint[]> losses=[];
    DangerMemory danger;
    public int SkillCount=>skills.Count;
    public int LossCount=>losses.Count;

    public PracticeJournal(string scope,string objective,PracticePoint origin,int step,int margin,
        IReadOnlySet<string> controls)
    {
        if (!GameMemoryScope.Valid(scope) || !GameMemoryScope.Valid(objective) || origin==null ||
            origin.Field<0 || !GameMemoryScope.Valid(origin.Anchor) || step<1 || margin<1 ||
            controls==null || controls.Count>256 ||
            controls.Any(c=>string.IsNullOrWhiteSpace(c) || c.Length>64 || c.Any(char.IsControl)))
            throw new ArgumentException("Invalid practice configuration.");
        this.scope=scope;
        this.objective=objective;
        this.origin=origin;
        this.step=step;
        this.margin=margin;
        this.controls=new(controls,StringComparer.Ordinal);
        danger=new(scope,origin,step);
    }

    bool ValidMove(InputSegment[] move)=>InputMacro.Valid(move,controls,8,120) &&
        move.Sum(x=>x.Fields)>=4 && move.All(x=>x.X==0 && x.Y==0);

    bool ValidPath(PracticePoint[] path)=>path is {Length:>0 and <=512} && path[0]==origin &&
        path.Select((p,i)=>p!=null && GameMemoryScope.Valid(p.Anchor) &&
            (i==0 || p.Field>path[i-1].Field)).All(x=>x);

    static bool At(PracticePoint p,PlanningBoundary b)=>p.Anchor==b.State && p.Field==b.Fields;
    static byte[][] Describe(IReadOnlyList<CourseFrame> views)=>views.TakeLast(3).Select(PlaceIndex.Describe).ToArray();

    /// <summary>Report an executed macro only after checking its actual endpoint.
    /// The path must include both boundaries and any later confirmation or loss.</summary>
    public bool Observe(PlanningBoundary start,HorizonPlan choice,PlanningBoundary actual,
        IReadOnlyList<CourseFrame> before,PracticePoint[] path,StrategicRisk outcome,bool advanced)
    {
        if(start==null || !start.Valid() || start.Scope!=scope || actual==null || !actual.Valid() ||
            choice==null || choice.Expected!=actual || actual.Scope!=scope || actual.Revision!=start.Revision ||
            !ValidMove(choice.First) || actual.Fields-start.Fields!=choice.First.Sum(p=>p.Fields) ||
            !Enum.IsDefined(outcome) || !ValidPath(path) || !path.Any(p=>At(p,start)) ||
            !path.Any(p=>At(p,actual))) throw new InvalidDataException("Unverified practice boundaries.");
        if(outcome==StrategicRisk.Loss)
        {
            if(losses.Any(x=>x[^1].Anchor==path[^1].Anchor)) return false;
            losses.Add([..path]);
            if(losses.Count>LossLimit) losses.RemoveAt(0);
            Rebuild();
            return true;
        }
        if(outcome!=StrategicRisk.Safe || !advanced || path[^1].Field-actual.Fields<margin ||
            before.Count<3) return false;
        var lesson=new Lesson(start.State,actual.State,Describe(before),TransitionPlans.Copy(choice.First));
        if(Exposed(lesson)) return false;
        skills.RemoveAll(x=>x.Start==lesson.Start && x.Move.Sum(p=>p.Fields)==actual.Fields-start.Fields && MacroDiversity.Distance(x.Move,lesson.Move)==0);
        skills.Add(lesson);
        if(skills.Count>SkillLimit) skills.RemoveAt(0);
        return true;
    }

    bool Exposed(Lesson skill)=>losses.Any(path=>{
        int cutoff=path[^1].Field-margin;
        int length=skill.Move.Sum(x=>x.Fields);
        return path.Any(p=>p.Anchor==skill.Start && p.Field<=cutoff &&
            (long)cutoff-p.Field<=length+2L*step &&
            path.Any(q=>q.Anchor==skill.End && q.Field-p.Field==length));
    });

    void Rebuild()
    {
        danger=new(scope,origin,step);
        foreach(var path in losses) danger.ObserveVerifiedLoss(scope,path,margin);
        skills.RemoveAll(Exposed);
    }

    public SkillAdvice Recall(PlanningBoundary start,PracticePoint[] path,IReadOnlyList<CourseFrame> views,
        int duration,string[][] legal)
    {
        if(start==null || !start.Valid() || start.Scope!=scope || !ValidPath(path) || !At(path[^1],start))
            throw new ArgumentException("Wrong practice origin or current state.");
        int? lead=danger.EstimateLead(scope,path);
        int? restart=lead.HasValue ? danger.RestartIndex(scope,path) : null;
        var contrast=Contrast(start,views,duration,legal,lead,restart,out var disputed);
        if(contrast!=null) return contrast;
        bool Allowed(Lesson x)=>!disputed(x.Move) && x.Move.Sum(p=>p.Fields)==duration && x.Move.All(p=>
            p.Held.Length==0 || legal.Any(c=>c.Order(StringComparer.Ordinal).SequenceEqual(p.Held.Order(StringComparer.Ordinal))));
        var exact=skills.LastOrDefault(x=>x.Start==start.State && Allowed(x));
        if(exact!=null) return new(TransitionPlans.Copy(exact.Move),lead,restart,true);
        SkillAdvice None()=>new(null,lead,restart,false);
        if(lead!=null || views.Count<3) return None();
        var query=Describe(views);
        if(query[^1].Max()-query[^1].Min()<12 || query.All(x=>PlaceIndex.Distance(x,query[^1])<2)) return None();
        var matches=skills.Where(Allowed).Select(x=>(x.Move,Error:x.Context.Zip(query,PlaceIndex.Distance).Max()))
            .Where(x=>x.Error<=12).OrderBy(x=>x.Error).ToArray();
        if(matches.Length==0 || matches.Skip(1).Any(x=>x.Error-matches[0].Error<3 &&
            MacroDiversity.Distance(x.Move,matches[0].Move)>0)) return None();
        return new(TransitionPlans.Copy(matches[0].Move),null,null,false);
    }

    public PracticedDecision Plan(PlanningBoundary start,PracticePoint[] path,IReadOnlyList<CourseFrame> views,
        string[][] legal,int[] stages,int width,int budget,double separation,int variation,
        Func<PlanningBoundary,InputSegment[],HorizonSample> simulate,CancellationToken cancel=default)
    {
        if(stages is not {Length:>0}) throw new ArgumentException(nameof(stages));
        var advice=Recall(start,path,views,stages[0],legal);
        long minimum=advice.DangerLead is int lead ? (long)lead+margin : 0;
        var plan=AdaptiveContinuation.Search(start,controls,legal,stages,width,budget,separation,
            variation,simulate,advice.Suggestion,cancel,minimum);
        return new(advice,plan);
    }

    public void Save(string file)
    {
        var data=JsonSerializer.SerializeToUtf8Bytes(new Archive(4,scope,objective,origin,step,margin,
            skills.ToArray(),losses.ToArray(),pairs.ToArray(),winners.ToArray(),speed));
        if(data.Length>MaxBytes) throw new InvalidDataException("Practice file too large.");
        string target=Path.GetFullPath(file), temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        var created=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        try
        {
            using(created)
            {
                created.Write(data);
                created.Flush(true);
            }
            File.Move(temp,target,true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    public void Load(string file)
    {
        using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length is <1 or >MaxBytes) throw new InvalidDataException("Invalid practice file size.");
        var data=new byte[(int)stream.Length];
        stream.ReadExactly(data);
        Archive? a;
        try { a=JsonSerializer.Deserialize<Archive>(data); }
        catch(JsonException error) { throw new InvalidDataException("Unreadable practice file.",error); }
        if(a==null || a.Version is not (1 or 2 or 3 or 4) ||
            (a.Speed!=null && (a.Version!=4 || !ValidRoute(a.Speed.Best) || a.Speed.Next is <0 or >3584)) ||
            (a.Version<3 ? a.Routes!=null : a.Routes is not {Length:<=4} ||
                a.Routes.Any(x=>x==null || !ValidRoute(x.Steps) || x.Confirmations is <0 or >1000000)) || a.Scope!=scope || a.Objective!=objective || a.Origin!=origin ||
            (a.Version==1 ? a.Pairs!=null : a.Pairs is not {Length:<=PairLimit} ||
                a.Pairs.Any(x=>!ValidMatch(x)) ||
                a.Pairs.Where((x,i)=>a.Pairs.Take(i).Any(y=>Duplicate(x,y))).Any()) ||
            a.Step!=step || a.Margin!=margin || a.Skills is not {Length:<=SkillLimit} ||
            a.Losses is not {Length:<=LossLimit} ||
            a.Skills.Any(x=>x==null || !GameMemoryScope.Valid(x.Start) || !GameMemoryScope.Valid(x.End) ||
                x.Context is not {Length:3} || x.Context.Any(v=>v is not {Length:216}) || !ValidMove(x.Move)) ||
            a.Losses.Any(p=>!ValidPath(p) || p.Length<2) ||
            a.Losses.DistinctBy(p=>p[^1].Anchor).Count()!=a.Losses.Length)
            throw new InvalidDataException("Invalid or incompatible practice file.");
        speed=a.Speed;
        winners.Clear(); winners.AddRange(a.Routes??[]);
        pairs.Clear(); pairs.AddRange(a.Pairs??[]);
        skills.Clear(); skills.AddRange(a.Skills);
        losses.Clear(); losses.AddRange(a.Losses);
        Rebuild();
    }
}
