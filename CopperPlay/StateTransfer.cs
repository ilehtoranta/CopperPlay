namespace CopperPlay;

// One prediction made before incorporating a fresh target outcome.
// LocalLower is a paired baseline fitted without any source lessons.
public readonly record struct StateTrial(string Status,bool? BorrowedLower=null,bool? LocalLower=null,bool? ActualLower=null)
{
    public bool? AveragedFallback {get;init;}
    public ControlTiming? Timing {get;init;}
    public SwitchWindow? Window {get;init;}
    public bool? PredictedLower=>BorrowedLower??Window?.Lower??AveragedFallback??LocalLower??Timing?.Lower;
}

public readonly record struct StateAverage(int Models,double HigherFraction)
{
    public bool? Lower=>Math.Abs(HigherFraction-.5)<1e-9 ? null : HigherFraction<.5;
}

// Support for the higher outcome among compatible thresholds. This
// measures sensitivity to the model, not an outcome probability.
public readonly record struct StateProjection(ResponseEstimate Direct,int Alternatives,double HigherFraction)
{
    public bool? Lower=>Math.Abs(HigherFraction-.5)<1e-9 ? null : HigherFraction<.5;
}

// One private fork, including the four calibration paths. No references
// to the donor memory or its game state survive calibration.
public sealed partial class StateTransfer
{
    readonly PhysicalResponseProbe.StateCheck check;
    readonly List<StateTrial> trials=[];
    public int Through=>check.Through;
    public int InitialRules {get;}
    public int RemainingRules=>check.Remaining;
    public IReadOnlyList<StateTrial> Trials {get;}

    internal StateTransfer(PhysicalResponseProbe.StateCheck check)
    {
        this.check=check;
        InitialRules=check.Remaining;
        Trials=trials.AsReadOnly();
    }

    // Only the prefix at this fork is needed. This method never trains.
    public bool? PredictLower(PhysicalResponseProbe probe,InputSegment[] plan)=>check.Forecast(probe,plan);

    // Paired target-only baseline, available even after all sources retire.
    public StateAverage? LocalAverage(PhysicalResponseProbe probe,InputSegment[] plan)=>check.LocalAverage(probe,plan);

    // Keep direct estimates inspectable alongside any adjustment.
    public ResponseEstimate[] BorrowedEstimates(PhysicalResponseProbe probe,InputSegment[] plan)=>
        Project(probe,plan).Select(p=>p.Direct).ToArray();

    public StateProjection[] Project(PhysicalResponseProbe probe,InputSegment[] plan)=>
        check.Projections(probe,plan);

    // Score completed private trials, then update the local evidence.
    public StateTrial Observe(PhysicalResponseProbe probe,InputSegment[] plan)=>
        Record(probe,plan,check.Recognized(probe));

    internal StateTrial Record(PhysicalResponseProbe probe,InputSegment[] plan,int recognized)
    {
        var result=check.Add(probe,plan,recognized:recognized);
        trials.Add(result);
        return result;
    }
}

public sealed partial class EncounterMemory
{
    // Use when only the reference experiment is available. The caller
    // can predict on unseen prefixes before running their continuations.
    public StateTransfer? BeginStateTransfer(PlaceEffect target,
        Func<InputSegment[],int[],PhysicalResponseProbe> sample,CancellationToken cancel=default)=>
        Study(target,sample,cancel,true).Transfer;

    // Run the existing private experiment with transfer in parallel with
    // local fitting. Borrowed predictions never become training labels.
    public (PhysicalResponse? Response,StateTransfer? Transfer) StudyResponse(PlaceEffect target,
        Func<InputSegment[],int[],PhysicalResponseProbe> sample,CancellationToken cancel=default)=>
        Study(target,sample,cancel,false);

    ResponseState[] StateSources(PlaceEffect target)=>
        Places.Where(p=>p.Section==target.Section && p.Source!=target.Source &&
            p.Timing?.Response?.State is {Correct:>=2} s && s.Correct>s.Wrong && Valid(p) &&
            (DemonstrationPolicy.Same(p.First,target.First) && DemonstrationPolicy.Same(p.Second,target.Second) ||
             DemonstrationPolicy.Same(p.First,target.Second) && DemonstrationPolicy.Same(p.Second,target.First)))
            .Select(p=>p.Timing!.Response!.State!).ToArray();

    (PhysicalResponse? Response,StateTransfer? Transfer) Study(PlaceEffect target,
        Func<InputSegment[],int[],PhysicalResponseProbe> sample,CancellationToken cancel,bool referencesOnly)
    {
        if(target.Timing is not {} timing || !Valid(target)) return default;
        var donors=StateSources(target);
        if(referencesOnly && donors.Length==0) return default;
        StateTransfer? session=null;
        var response=ObjectAttribution.StudyResponseCore(timing with {Response=null},target.First,target.Second,
            sample,cancel,check=>session=check.Transfer(donors),referencesOnly);
        return (response,session);
    }
}

public sealed partial class PhysicalResponseProbe
{
    internal sealed partial class StateCheck
    {
        internal int Through=>end;
        internal int Remaining=>models.Remaining;

        internal StateTransfer? Transfer(ResponseState[] sources)
        {
            models.Calibrate(sources,Convert.ToHexString(first));
            return Remaining==0 ? null : new(this);
        }

        internal StateAverage? LocalAverage(PhysicalResponseProbe probe,InputSegment[] plan)=>
            Read(probe,plan) is {} input ? models.Fit(input.Code,input.Motion).Average : null;

        internal bool? Forecast(PhysicalResponseProbe probe,InputSegment[] plan)
        {
            if(models.Inconsistent || Read(probe,plan) is not {} input) return null;
            return models.Decide(input.Code,input.Motion).PredictedLower;
        }

        internal StateProjection[] Projections(PhysicalResponseProbe probe,InputSegment[] plan)
        {
            if(Remaining==0 || Read(probe,plan) is not {} input) return [];
            return models.Projections(input.Code,input.Motion);
        }

        internal int Recognized(PhysicalResponseProbe probe)
        {
            if(eventAudio==null || probe.Count<eventGap-1) return 0;
            return probe.sound.FirstMatch(eventGap-1,Convert.FromHexString(eventAudio.Signature),
                eventAudio.Texture==null ? null : Convert.FromHexString(eventAudio.Texture));
        }
    }
}
