namespace CopperPlay;

// Bounds are numbers of fields on the first control for an uninterrupted
// switch at this horizon. Either observed response may lie inside.
public readonly record struct SwitchWindow(int EarliestPossible,int FirstSupported,int LastSupported,
    int LatestPossible,bool InsideLower,int SwitchAfter,bool FitsElapsed,bool FitsHeld)
{
    public bool FromExtendedPractice {get;init;}
    public bool? InterruptionTolerated {get;init;}
    public bool? Lower=>SwitchAfter>=FirstSupported && SwitchAfter<=LastSupported ? InsideLower :
        SwitchAfter<EarliestPossible || SwitchAfter>LatestPossible ? !InsideLower : null;
}

internal sealed partial class StateModels
{
    readonly record struct Exposure(int First,int Elapsed,int Held,bool Lower);

    // Keep the control order, direct transition and terminal input fixed.
    // A delayed start changes the first dose. A gap after the switch
    // separates elapsed time from time actually holding the second set.
    static Exposure? ExposureOf(Sample sample,char first,char second)
    {
        string code=sample.Code;
        if(code[^1]!=second) return null;
        int start=code[0]=='-' ? RunEnd(code,0) : 0;
        if(code[start]!=first) return null;
        int edge=RunEnd(code,start);
        if(code[edge]!=second) return null;
        int held=0;
        foreach(char c in code.AsSpan(edge))
        {
            if(c==second) held++;
            else if(c!='-') return null;
        }
        return new(edge-start,code.Length-edge,held,sample.Lower);
    }

    SwitchWindow? Window(string target)
    {
        if(target[0]=='-' || target[^1]=='-' || target[0]==target[^1]) return null;
        int edge=RunEnd(target,0);
        if(RunEnd(target,edge)!=target.Length) return null;
        List<Exposure> rows=[];
        foreach(var sample in samples)
            if(ExposureOf(sample,target[0],target[^1]) is {} row) rows.Add(row);
        if(rows.Count<3) return null;

        // A response needs BOTH sufficient initial exposure and sufficient
        // follow-through. The minima over positive examples are the most
        // restrictive compatible cutoffs. Each needs a failure
        // with the other constraint met. Such a failure bounds the window
        // without guessing where a cutoff lies inside an unobserved gap.
        SwitchWindow? result=null;
        for(int hypothesis=0;hypothesis<4;hypothesis++)
        {
            bool inside=(hypothesis&1)!=0,elapsed=(hypothesis&2)!=0;
            int After(Exposure row)=>elapsed ? row.Elapsed : row.Held;
            int first=int.MaxValue,second=int.MaxValue;
            foreach(var row in rows)
                if(row.Lower==inside)
                {
                    first=Math.Min(first,row.First);
                    second=Math.Min(second,After(row));
                }
            if(first==int.MaxValue) continue;
            int left=0,right=0;
            bool contradiction=false;
            foreach(var row in rows)
            {
                if(row.Lower==inside) continue;
                int after=After(row);
                if(row.First>=first && after>=second) contradiction=true;
                if(after>=second) left=Math.Max(left,row.First);
                if(row.First>=first) right=Math.Max(right,after);
            }
            if(contradiction || left==0 || right==0) continue;
            int latest=target.Length-second;
            if(result is {} prior && prior.InsideLower!=inside) return null;
            // Keep the intersection of supported timings and the union
            // of possible timings when both clocks still fit.
            result=new(Math.Min(left+1,result?.EarliestPossible ?? first),first,Math.Min(latest,result?.LastSupported ?? latest),
                Math.Max(target.Length-right-1,result?.LatestPossible ?? 0),
                inside,edge,elapsed || result?.FitsElapsed==true,!elapsed || result?.FitsHeld==true);
        }
        return result;
    }
}
