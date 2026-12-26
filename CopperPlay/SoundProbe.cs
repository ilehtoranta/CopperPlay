namespace CopperPlay;

// Field is one-based. Shared events may be important, but cannot be
// attributed to the input. No PCM is retained in the search tree.
public sealed record SoundCue(string Signature,int Field,bool Shared)
{
    public SoundCheck? FollowUp { get; init; }
    public static bool Valid(SoundCue[]? cues,int fields) => cues is {Length:<=4} &&
        cues.All(c=>c!=null && c.Field>0 && c.Field<=fields &&
            c.Signature is {Length:16} && c.Signature.All(char.IsAsciiHexDigit) &&
            (c.FollowUp==null || c.FollowUp.Field>=c.Field && c.FollowUp.Field<=fields &&
                c.FollowUp.ChangedPixels>=0 && c.FollowUp.Counters is {Length:<=256}));
}

public sealed record SoundCheck(int Field,int ChangedPixels,string Counters);

public sealed partial class SoundProbe
{
    private readonly List<double[]> frames=[];

    // Stereo Haar detail energy at seven scales plus the low-pass residual.
    // Keep channels separate until after squaring to preserve panned effects.
    internal static readonly double[] Missing=new double[8];

    public void Add(ReadOnlySpan<short> stereo)=>frames.Add(Features(stereo));

    internal static double[] Features(ReadOnlySpan<short> stereo)
    {
        if(stereo.Length%2!=0) throw new ArgumentException("Expected interleaved stereo.");
        if(stereo.Length<256) return Missing;
        var energy=new double[8];
        Span<double> block=stackalloc double[128];
        int blocks=stereo.Length/256;
        for(int b=0;b<blocks;b++)
        for(int ch=0;ch<2;ch++)
        {
            for(int i=0;i<128;i++) block[i]=stereo[b*256+2*i+ch];
            for(int band=0,size=64;size>0;size/=2,band++)
            {
                double sum=0;
                for(int i=0;i<size;i++)
                {
                    double a=block[2*i],d=block[2*i+1];
                    block[i]=(a+d)*.5;
                    sum+=(a-d)*(a-d);
                }
                energy[band]+=sum/(4*size);
            }
            energy[7]+=block[0]*block[0];
        }
        for(int j=0;j<8;j++) energy[j]=Math.Sqrt(energy[j]/(blocks*2));
        return energy;
    }

    public SoundCue[] Compare(params SoundProbe[] omissions)
    {
        if(omissions.Length==0 || omissions.Any(o=>o.frames.Count!=frames.Count))
            throw new ArgumentException("Each comparison needs an aligned reference.");
        var cues=new List<SoundCue>();
        int count=frames.Count;
        var delta=new double[count,8];
        for(int t=0;t<count;t++)
        for(int j=0;j<8;j++)
        {
            double baseline=0;
            foreach(var o in omissions) baseline=Math.Max(baseline,o.frames[t][j]);
            delta[t,j]=Math.Max(0,frames[t][j]-baseline);
        }
        // A short positive spectral flux followed by a decay. A steady
        // engine note, constant gain change or sustained tone is insufficient.
        foreach(bool shared in new[]{false,true})
        {
            double Level(int t,int j)=>shared ? frames[t][j] : delta[t,j];
            for(int t=shared ? 2 : 0;t+3<count;t++)
            {
                var shape=new double[8];
                double peak=0,tail=0,floor=0,total=0,flux=0;
                for(int j=0;j<8;j++)
                {
                    double prior=0;
                    double ambient=0;
                    for(int k=Math.Max(0,t-4);k<t;k++)
                    {
                        prior=Math.Max(prior,Level(k,j));
                        ambient=Math.Max(ambient,frames[k][j]);
                    }
                    double high=Level(t,j);
                    double rise=Math.Max(0,high-prior);
                    shape[j]=rise;
                    peak+=rise;
                    total+=frames[t][j];
                    flux+=Math.Max(0,frames[t][j]-ambient);
                    floor+=prior;
                    double low=high;
                    for(int k=t+3;k<Math.Min(count,t+21);k++) low=Math.Min(low,Level(k,j));
                    tail+=Math.Max(0,low-prior);
                }
                // A dip in the omission alone must not create a sound.
                if(peak<100 || peak<floor*.55 || tail>peak*.65 ||
                    peak<total*.16 || flux<peak*.35) continue;
                if(shared && (cues.Any(c=>Math.Abs(c.Field-t-1)<4) ||
                    omissions.Any(o=>Enumerable.Range(0,8).Sum(j=>Math.Abs(o.frames[t][j]-frames[t][j]))>peak*.25))) continue;
                var key=Convert.ToHexString(shape.Select(x=>(byte)Math.Round(255*x/peak)).ToArray());
                cues.Add(new(key,t+1,shared));
                if(cues.Count==4) return cues.ToArray();
                t+=5;
            }
        }
        return cues.ToArray();
    }
}
