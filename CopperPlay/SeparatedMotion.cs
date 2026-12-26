namespace CopperPlay;

// A comparison of two simultaneous, uninterrupted approach histories.
// This establishes relative travel only, never contact or a bypass.
public sealed record MotionDivergence(int LeftPath,int ReferenceId,bool Vertical,
    int StartField,int EndField,int Advances,double EdgeSeparation);

public static partial class ObjectAttribution
{
    readonly record struct MeasuredPair(int Field,ObjectTrack A,ObjectTrack B)
    {
        public ObjectTrack Reference(bool swap)=>swap ? B : A;
        public ObjectTrack Other(bool swap)=>swap ? A : B;
        public int Position(bool vertical)=>vertical ? A.Y-B.Y : A.X-B.X;
    }

    static MotionDivergence? Divergence(List<MeasuredPair>[] paths,out int clearSamples,out int peakAdvances)
    {
        clearSamples=peakAdvances=0;
        MotionDivergence? best=null;
        for(int index=0;index<4;index+=2)
        {
            var left=paths[index];var right=paths[index+1];
            int length=Math.Min(left.Count,right.Count);
            int clear=0;
            while(clear<length)
            {
                var a=left[clear];var b=right[clear];
                if(a.Field!=b.Field || Gap(a.A,a.B)<1.25 || Gap(b.A,b.B)<1.25) break;
                clear++;
            }
            clearSamples=Math.Max(clearSamples,clear);
            if(clear<4) continue;
            for(int axis=0;axis<2;axis++)
            for(int reference=0;reference<2;reference++)
            {
                bool vertical=axis!=0,swap=reference!=0;
                int Extent(ObjectTrack p)=>vertical ? p.Height : p.Width;
                int Delta(int k)=>left[k].Position(vertical)-right[k].Position(vertical);
                bool Stable(MeasuredPair prev,MeasuredPair now)
                {
                    var x=prev.Reference(swap);var y=now.Reference(swap);
                    if(x.Width!=y.Width || x.Height!=y.Height || x.Shape!=y.Shape || x.Color!=y.Color)
                        return false;
                    var a=prev.Other(swap);var b=now.Other(swap);
                    // Reject sudden replacements and large association jumps.
                    return a.Color==b.Color && Math.Max(a.Area,b.Area)<=3L*Math.Min(a.Area,b.Area) &&
                        Math.Abs(prev.Position(vertical)-now.Position(vertical))*2<=Extent(a)+Extent(b);
                }
                int start=-1,advances=0,stepsLeft=0,stepsRight=0;
                double last=0;
                for(int k=0;k<clear;k++)
                {
                    var a=left[k];var b=right[k];
                    if(start<0 || !Stable(left[k-1],a) || !Stable(right[k-1],b))
                    {
                        start=Math.Abs(Delta(k))<=2 ? k : -1;
                        advances=stepsLeft=stepsRight=0;
                        last=0;
                        continue;
                    }
                    if(a.Position(vertical)!=left[k-1].Position(vertical)) stepsLeft++;
                    if(b.Position(vertical)!=right[k-1].Position(vertical)) stepsRight++;
                    // A change in one edge alone can shift the centre of a
                    // growing box. Subtract the entire differential growth.
                    int SizeDelta(int i)=>Extent(left[i].Other(swap))-Extent(right[i].Other(swap));
                    int shift=Delta(k)-Delta(start);
                    double margin=Math.Abs(shift)-Math.Abs(SizeDelta(k)-SizeDelta(start))*.5;
                    if(margin<=0 && last==0) continue;
                    if(margin<Math.Abs(last) || last!=0 && Math.Sign(shift)!=Math.Sign(last))
                    {
                        start=-1;
                        continue;
                    }
                    if(margin==Math.Abs(last)) continue;
                    last=Math.CopySign(margin,shift);
                    advances++;
                    peakAdvances=Math.Max(peakAdvances,advances);
                    if(advances<3 || Math.Min(stepsLeft,stepsRight)<2 ||
                       margin<Math.Max(6,Math.Min(Extent(a.Other(swap)),Extent(b.Other(swap)))*.25)) continue;
                    if(best==null || margin>best.EdgeSeparation)
                        best=new(index,a.Reference(swap).Id,vertical,left[start].Field,a.Field,advances,margin);
                }
            }
        }
        return best;
    }
}