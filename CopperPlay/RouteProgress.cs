namespace CopperPlay;

// Positive lead means that the candidate reached a later part of the
// reference trajectory earlier. This is not a completion detector.
public sealed record RouteProgress(int Matches,int LeadFields,bool Aligned,double? DistanceGain=null)
{
    // Practice only. A transient advantage can justify another experiment.
    public int FrontierFields {get;init;}
    public double FrontierGain {get;init;}
    public double? FinishError {get;init;}
    public bool Advances=>Aligned && (DistanceGain is double gain ? gain>0 : LeadFields>0);

    const int Columns=24,Rows=16,Size=Columns*Rows*3;

    // Spatial colour averages preserve local deviations that can disappear
    // in the global motion descriptor. No object, palette or HUD locations.
    public static byte[] Encode(int[] pixels,int width,int height)
    {
        if(width<Columns || height<Rows || pixels.Length!=checked(width*height))
            throw new ArgumentException("Invalid route image.");
        var view=new byte[Size];
        int i=0;
        for(int y=0;y<Rows;y++)
        for(int x=0;x<Columns;x++)
        {
            int r=0,g=0,b=0;
            for(int j=0;j<4;j++)
            for(int k=0;k<4;k++)
            {
                int p=pixels[((8*y+2*j+1)*height/(8*Rows))*width+(8*x+2*k+1)*width/(8*Columns)];
                r+=(p>>16)&255;
                g+=(p>>8)&255;
                b+=p&255;
            }
            view[i++]=(byte)(r/16);
            view[i++]=(byte)(g/16);
            view[i++]=(byte)(b/16);
        }
        return view;
    }

    static double Error(byte[] a,byte[] b)
    {
        long sum=0;
        for(int i=0;i<Size;i++)
        {
            int d=a[i]-b[i];
            sum+=d*d;
        }
        return Math.Sqrt((double)sum/Size)/255;
    }

    // The global descriptor can hide a large disagreement in one part of
    // the display. Compare overlapping regions without assuming where the
    // controlled object, goal or terrain should be. Average absolute per-channel
    // changes before combining channels so a displaced edge cannot cancel out.
    static double FinishDifference(byte[] a,byte[] b)
    {
        const int size=3;
        double worst=0;
        for(int y=0;y<=Rows-size;y++)
        for(int x=0;x<=Columns-size;x++)
        {
            int r=0,g=0,blue=0;
            for(int j=y;j<y+size;j++)
            for(int i=x;i<x+size;i++)
            {
                int p=3*(j*Columns+i);
                r+=Math.Abs(a[p]-b[p]);
                g+=Math.Abs(a[p+1]-b[p+1]);
                blue+=Math.Abs(a[p+2]-b[p+2]);
            }
            worst=Math.Max(worst,r*r+g*g+blue*blue);
        }
        return Math.Sqrt(worst/3)/(size*size*255);
    }

    public static RouteProgress? Measure(PaceObservation[] reference,PaceObservation[] candidate,int[] times,int start=0)
    {
        int n=times.Length;
        if(reference.Length!=n || candidate.Length!=n || n<3) return new(0,0,false);
        if(reference.Any(o=>o.GoalDistance!=null) || candidate.Any(o=>o.GoalDistance!=null))
        {
            // Distances must refer to the same objective and coordinate system.
            // Demand a sustained advantage and approach from the shared start.
            var tail=Enumerable.Range(n-3,3).ToArray();
            if(reference[0].GoalDistance is not double initial || !double.IsFinite(initial) ||
               tail.Any(i=>times[i]<=start || reference[i].GoalDistance is not (>=0 and <double.PositiveInfinity) ||
                   candidate[i].GoalDistance is not (>=0 and <double.PositiveInfinity))) return new(0,0,false);
            double gain=tail.Min(i=>Math.Min(initial,reference[i].GoalDistance!.Value)-candidate[i].GoalDistance!.Value);
            int frontier=0;
            double advantage=0;
            for(int i=2;i<n;i++)
            {
                double margin=double.PositiveInfinity;
                for(int k=i-2;k<=i;k++)
                {
                    if(times[k]<=start || reference[k].GoalDistance is not (>=0 and <double.PositiveInfinity) ||
                        candidate[k].GoalDistance is not (>=0 and <double.PositiveInfinity)) {margin=0;break;}
                    margin=Math.Min(margin,Math.Min(initial,reference[k].GoalDistance!.Value)-candidate[k].GoalDistance!.Value);
                }
                if(margin>0) (frontier,advantage)=(times[i],margin);
            }
            return new(0,0,true,gain) {FrontierFields=frontier,FrontierGain=advantage};
        }
        if(!reference.Any(o=>o.View!=null) && !candidate.Any(o=>o.View!=null)) return null;
        if(reference.Any(o=>o.View?.Length!=Size) || candidate.Any(o=>o.View?.Length!=Size)) return new(0,0,false);

        // Mutual distinctive matches in a bounded window. Repeated scenery,
        // static displays and ambiguous nearest neighbours get no vote.
        int radius=Math.Clamp(n/10,3,12);
        var errors=new double[n,2*radius+1];
        for(int i=0;i<n;i++)
        for(int j=Math.Max(0,i-radius);j<=Math.Min(n-1,i+radius);j++)
            errors[i,j-i+radius]=Error(candidate[i].View!,reference[j].View!);
        int Nearest(int i,bool reverse,out double best)
        {
            best=double.PositiveInfinity;
            double second=best;
            int at=-1;
            for(int j=Math.Max(0,i-radius);j<=Math.Min(n-1,i+radius);j++)
            {
                double d=reverse?errors[j,i-j+radius]:errors[i,j-i+radius];
                if(d<best) (second,best,at)=(best,d,j);
                else second=Math.Min(second,d);
            }
            return best<=.065 && best+.002<second*.9 ? at : -1;
        }
        List<int> leads=[];
        int reached=0,marginFields=0,previous=-1,streak=0;
        int last=-1,tailMatches=0,tailMisses=0;
        for(int i=0;i<n;i++)
        {
            if(times[i]<=start) continue;
            int j=Nearest(i,false,out double error);
            if(i>=n-3 && error>.065) tailMisses++;
            if(j<=last || Nearest(j,true,out _)!=i) continue;
            last=j;
            if(i>=n-Math.Max(5,n/5)) tailMatches++;
            leads.Add(times[j]-times[i]);
            streak=j<=i ? 0 : previous>=i-2 ? streak+1 : 1;
            previous=i;
            if(streak>=3)
                (reached,marginFields)=(times[i],Math.Min(leads[^1],Math.Min(leads[^2],leads[^3])));
        }
        int[] late=leads.TakeLast(7).Order().ToArray();
        int lead=late.Length>=3 ? late[late.Length/2] : 0;
        bool aligned=tailMisses<2 && tailMatches>=2 && last>=n-Math.Max(3,n/10);
        // A lead may bring the reference handoff into view early. Require
        // spatial agreement there and at the actual end of the candidate.
        int arrival=n-1;
        if(lead>0) while(arrival>0 && times[arrival-1]>=times[^1]-lead) arrival--;
        double finish=FinishDifference(reference[^1].View!,candidate[^1].View!);
        if(arrival<n-1) finish=Math.Max(finish,FinishDifference(reference[^1].View!,candidate[arrival].View!));
        return new(leads.Count,lead,aligned && finish<=.08) {FinishError=finish,FrontierFields=reached,FrontierGain=marginFields};
    }
}
