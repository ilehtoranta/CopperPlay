namespace CopperPlay;

// Each count is a number of compatible explanations, not independent
// observations. A verdict requires the same majority in every explanation.
public readonly record struct ControlTiming(int SwitchModels,int ReleaseModels,int ResumeModels,int NeutralModels,
    double MinimumHigher,double MaximumHigher)
{
    public bool? Lower=>SwitchModels+ReleaseModels+ResumeModels+NeutralModels==0 ? null :
        MinimumHigher>.5+1e-9 ? false : MaximumHigher<.5-1e-9 ? true : null;
}

internal sealed partial class StateModels
{
    // One trace per event and decay. Reset on the actual field where the
    // held control changes, independent of how a macro was segmented.
    const int Channels=4;
    static void Features(string code,double motion,double[,] rows,int row)
    {
        rows[row,0]=motion;
        for(int i=0;i<Retentions.Length;i++)
        {
            double r=Retentions[i];
            rows[row,i+1]=ResponseState.Estimate(code,motion,r,0,0).Travel;
            double change=0,release=0,resume=0,neutral=0,total=0;
            char previous=code[0];
            foreach(char current in code)
            {
                bool edge=current!=previous;
                change=edge && current!='-' && previous!='-' ? 1 : r*change;
                release=edge && current=='-' ? 1 : r*release;
                resume=edge && previous=='-' ? 1 : r*resume;
                neutral=r*neutral+(current=='-' ? 1 : 0);
                total=r*total+1;
                previous=current;
            }
            int offset=Retentions.Length+1+i*Channels;
            rows[row,offset]=change;
            rows[row,offset+1]=release;
            rows[row,offset+2]=resume;
            rows[row,offset+3]=neutral/total;
        }
    }

    // A model combines one motion or travel score x with one timing
    // feature y. For a higher observation, (1-w)x + wy >= cutoff.
    // Each measured outcome therefore clips the unit square of possible
    // (weight, cutoff) values by a half plane. Keep both timing polarities.
    readonly record struct Point(double Weight,double Cutoff);
    static int Clip(Point[] input,int count,Point[] output,double x,double y,bool lower)
    {
        double Side(Point p)=>(x+p.Weight*(y-x)-p.Cutoff)*(lower ? -1 : 1);
        int n=0;
        var a=input[count-1];
        double u=Side(a);
        for(int i=0;i<count;i++)
        {
            var b=input[i];
            double v=Side(b);
            if(u>0 && v<0 || u<0 && v>0)
            {
                double f=u/(u-v);
                output[n++]=new(a.Weight+f*(b.Weight-a.Weight),a.Cutoff+f*(b.Cutoff-a.Cutoff));
            }
            if(v>=0) output[n++]=b;
            a=b;
            u=v;
        }
        return n;
    }

    static double Area(Point[] points,int count)
    {
        double sum=0;
        for(int i=1;i+1<count;i++)
            sum+=(points[i].Weight-points[0].Weight)*(points[i+1].Cutoff-points[0].Cutoff)
                -(points[i].Cutoff-points[0].Cutoff)*(points[i+1].Weight-points[0].Weight);
        return Math.Abs(sum)*.5;
    }

    // A switch and a release need not have the same effect together as
    // either has alone. Before generalizing to new timing, require actual
    // timing variation or a matched reversal with the same measured result.
    readonly record struct Events(int Switch,int Release,int Resume,int Neutral)
    {
        internal bool SameKinds(Events other)=>
            (Switch>0)==(other.Switch>0) && (Release>0)==(other.Release>0) && (Resume>0)==(other.Resume>0);

        internal static Events Read(string code)
        {
            int change=0,release=0,resume=0,neutral=0;
            for(int i=0;i<code.Length;i++)
            {
                if(code[i]=='-') neutral++;
                if(i==0 || code[i]==code[i-1]) continue;
                if(code[i]=='-') release=i;
                else if(code[i-1]=='-') resume=i;
                else change=i;
            }
            return new(change,release,resume,neutral);
        }
    }

    static bool Reversed(string a,string b)
    {
        for(int i=0;i<a.Length;i++)
        {
            if(a[i]=='-' || b[i]=='-')
            {
                if(a[i]!=b[i]) return false;
            }
            else if(a[i]==b[i]) return false;
        }
        return true;
    }

    bool SupportedTiming(string code)
    {
        var query=Events.Read(code);
        Events? seen=null;
        for(int i=0;i<samples.Count;i++)
        {
            var sample=samples[i];
            var events=Events.Read(sample.Code);
            if(!events.SameKinds(query)) continue;
            if(events==query || seen!=null && events!=seen) return true;
            // Opposite holds with identical event times can isolate a
            // shared response to switching. This only admits the timing
            // test. Its models must still agree on the new query.
            for(int j=0;j<i;j++)
                if(samples[j].Lower==sample.Lower && Reversed(sample.Code,samples[j].Code)) return true;
            seen=events;
        }
        return false;
    }

    // Only try the extra degree of freedom after the simpler filter grid
    // has failed. No measured prefix may be contradicted. The query clips
    // a separate buffer and never supplies a label.
    ControlTiming? Timing(string code,double motion)
    {
        int n=samples.Count;
        if(Inconsistent || n<4) return null;
        int lower=samples.Count(s=>s.Lower);
        if(lower<2 || n-lower<2 || !SupportedTiming(code)) return null;
        int start=Retentions.Length+1;
        var rows=new double[n+1,start+Channels*Retentions.Length];
        for(int i=0;i<n;i++) Features(samples[i].Code,samples[i].Motion,rows,i);
        Features(code,motion,rows,n);

        // A convex polygon gains at most one vertex per clip.
        Point[] input=new Point[n+5],output=new Point[n+5];
        int[] counts=new int[Channels];
        double min=1,max=0;
        for(int j=start;j<rows.GetLength(1);j++)
        {
            int k=1;
            while(k<n && rows[k,j]==rows[0,j]) k++;
            if(k==n) continue;
            for(int i=visual ? 0 : 1;i<start;i++)
            for(int sign=0;sign<2;sign++)
            {
                double Y(int row)=>sign==0 ? rows[row,j] : 1-rows[row,j];
                input[0]=new(0,0);
                input[1]=new(1,0);
                input[2]=new(1,1);
                input[3]=new(0,1);
                int count=4;
                for(int s=0;s<n && count>=3;s++)
                {
                    count=Clip(input,count,output,rows[s,i],Y(s),samples[s].Lower);
                    (input,output)=(output,input);
                }
                double area=Area(input,count);
                if(area<=1e-9) continue;
                int high=Clip(input,count,output,rows[n,i],Y(n),false);
                double fraction=Math.Clamp(Area(output,high)/area,0,1);
                min=Math.Min(min,fraction);
                max=Math.Max(max,fraction);
                counts[(j-start)%Channels]++;
            }
        }
        return min>max ? null : new(counts[0],counts[1],counts[2],counts[3],min,max);
    }
}
