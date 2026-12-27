namespace CopperPlay;

/// <summary>One verified intervention followed by a fixed, timed suffix.
/// Risk covers the entire comparison interval.</summary>
public sealed record PracticeArm(PlanningBoundary Start,InputSegment[] Move,PlanningBoundary Join,
    string Suffix,PlanningBoundary End,StrategicRisk Risk);

public sealed partial class PracticeJournal
{
    const int PairLimit=64;
    sealed record Match(PracticeArm Survivor,PracticeArm Loss,byte[][] Context);
    readonly List<Match> pairs=[];
    public int ContrastCount=>pairs.Count;

    static bool Same(InputSegment[] a,InputSegment[] b)=>
        a.Sum(x=>x.Fields)==b.Sum(x=>x.Fields) && MacroDiversity.Distance(a,b)==0;

    bool ValidArm(PracticeArm a)=>a!=null && a.Start!=null && a.Start.Valid() &&
        a.Start.Scope==scope && a.Start.Fields>=origin.Field && ValidMove(a.Move) &&
        a.Join!=null && a.Join.Valid() && a.Join.Scope==scope && a.Join.Revision==a.Start.Revision &&
        a.Join.Fields-a.Start.Fields==a.Move.Sum(p=>p.Fields) &&
        a.End!=null && a.End.Valid() && a.End.Scope==scope && a.End.Revision==a.Start.Revision &&
        a.End.Fields-a.Join.Fields>=margin && GameMemoryScope.Valid(a.Suffix) && Enum.IsDefined(a.Risk);

    bool Comparable(PracticeArm a,PracticeArm b)=>ValidArm(a) && ValidArm(b) &&
        a.Start==b.Start && a.Join.Fields==b.Join.Fields && a.End.Fields==b.End.Fields &&
        a.Suffix==b.Suffix && !Same(a.Move,b.Move);

    bool ValidMatch(Match m)=>m!=null && Comparable(m.Survivor,m.Loss) &&
        m.Survivor.Risk==StrategicRisk.Safe && m.Loss.Risk==StrategicRisk.Loss &&
        m.Survivor.Join!=m.Loss.Join && m.Context is {Length:3} &&
        m.Context.All(x=>x is {Length:216});

    static bool Duplicate(Match a,Match b)=>a.Survivor.Start.State==b.Survivor.Start.State &&
        a.Survivor.Suffix==b.Survivor.Suffix &&
        a.Survivor.End.Fields-a.Survivor.Start.Fields==b.Survivor.End.Fields-b.Survivor.Start.Fields &&
        Same(a.Survivor.Move,b.Survivor.Move) && Same(a.Loss.Move,b.Loss.Move);

    public bool Compare(PracticePoint[] prefix,IReadOnlyList<CourseFrame> before,
        PracticeArm first,PracticeArm second)
    {
        if(!Comparable(first,second) || !ValidPath(prefix) || !At(prefix[^1],first.Start))
            throw new InvalidDataException("Expected matched interventions from one checkpoint.");
        if(first.Risk==second.Risk || first.Risk==StrategicRisk.Unknown ||
            second.Risk==StrategicRisk.Unknown || before.Count<3) return false;
        static PracticeArm Copy(PracticeArm a)=>a with {Move=TransitionPlans.Copy(a.Move)};
        var match=first.Risk==StrategicRisk.Safe
            ? new Match(Copy(first),Copy(second),Describe(before))
            : new Match(Copy(second),Copy(first),Describe(before));
        if(!ValidMatch(match)) throw new InvalidDataException("Contradictory checkpoint evidence.");
        if(pairs.Any(x=>Duplicate(x,match))) return false;
        pairs.Add(match);
        if(pairs.Count>PairLimit) pairs.RemoveAt(0);
        return true;
    }

    // Only recommend an undefeated survival example. A reversed result
    // under another continuation removes the unconditional preference.
    SkillAdvice? Contrast(PlanningBoundary start,IReadOnlyList<CourseFrame> views,int duration,
        string[][] legal,int? lead,int? restart,out Func<InputSegment[],bool> disputed)
    {
        var related=pairs.Where(x=>x.Survivor.Join.Fields-x.Survivor.Start.Fields==duration).ToArray();
        var local=related.Where(x=>x.Survivor.Start.State==start.State).ToArray();
        bool exact=local.Length>0;
        if(!exact && views.Count>=3 && related.Length>0)
        {
            var query=Describe(views);
            if(query[^1].Max()-query[^1].Min()>=12 && query.Any(x=>PlaceIndex.Distance(x,query[^1])>=2))
                local=related.Where(x=>x.Context.Zip(query,PlaceIndex.Distance).Max()<=12).ToArray();
        }
        bool Lost(InputSegment[] move)=>local.Any(x=>Same(x.Loss.Move,move));
        disputed=exact ? Lost : _=>false;
        var winners=local.Where(x=>!Lost(x.Survivor.Move) && x.Survivor.Move.All(p=>
            p.Held.Length==0 || legal.Any(c=>c.Order(StringComparer.Ordinal).SequenceEqual(p.Held.Order(StringComparer.Ordinal))))).ToArray();
        if(winners.Length==0 || winners.Any(x=>!Same(x.Survivor.Move,winners[0].Survivor.Move)) ||
            !exact && winners.Select(x=>x.Survivor.Start.State).Distinct().Count()<2) return null;
        return new SkillAdvice(TransitionPlans.Copy(winners[0].Survivor.Move),lead,restart,exact)
            { ContrastSupport=winners.Length };
    }
}
