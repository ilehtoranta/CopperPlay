namespace CopperPlay;

// Local to a response study. Lower refers to the measured indicator only.
// The two reference continuations are discovery data, never validation votes.
public sealed record InteractionAudio(string Signature,int Onset,bool Lower)
{
    public AudioTrials? Trials {get;init;}
    public string? Texture {get;init;}

    internal bool Valid(int gap)=>Onset>=4 && Onset<gap-1 &&
        (Texture==null || AudioTexture.Valid(Texture)) &&
        Signature is {Length:32} && Signature.All(char.IsAsciiHexDigit) &&
        AudioWindow.Distinctive(Convert.FromHexString(Signature)) && (Trials==null || Trials.Valid(gap));

    public InteractionListener Listen()=>new(this);

    internal static InteractionAudio? Discover(SoundProbe[] arms,int before)
    {
        if(before<=5 || arms.Any(a=>!a.Complete(before-1))) return null;
        var candidates=arms.Select(a=>a.Events(before-1).ToArray()).ToArray();
        InteractionAudio? selected=null;
        foreach(int side in new[]{0,2})
        foreach(var (field,candidate) in candidates[side])
        {
            var shape=candidate.Shape??candidate.Aligned!;
            // Require one recognizable onset on both continuations. A sound
            // on either opposite arm at ANY time is a confounder.
            var matches=candidates.Select(events=>events.Where(e=>e.Candidate.Matches(shape))
                .Select(e=>e.Field).ToArray()).ToArray();
            // Adjacent windows share a field. Count the first report of
            // each run, as the streaming listener does.
            static bool Single(int[] fields)=>fields.Length>0 && fields[^1]-fields[0]+1==fields.Length;
            if(!Single(matches[side]) || matches[side][0]!=field || !Single(matches[side+1]) ||
                Math.Abs(matches[side+1][0]-field)>1 ||
                matches[2-side].Length!=0 || matches[3-side].Length!=0) continue;
            if(selected!=null) return null;
            var texture=AudioTexture.Learn(arms[side].Texture(field),arms[side+1].Texture(matches[side+1][0]));
            if(texture!=null)
            {
                // Check the final detector, including masked onsets, against
                // all controls before associating it with a response.
                var key=Convert.FromHexString(texture);
                if(arms[side].FirstMatch(before-1,shape,key)!=field ||
                    arms[side+1].FirstMatch(before-1,shape,key)!=matches[side+1][0] ||
                    arms[2-side].FirstMatch(before-1,shape,key)!=0 ||
                    arms[3-side].FirstMatch(before-1,shape,key)!=0) continue;
            }
            selected=new(Convert.ToHexString(shape),field-1,side==2){Texture=texture};
        }
        return selected;
    }
}

public sealed record AudioTrials(int Hits,int Misses,int FalseAlarms,int Quiet,int Unknown,
    int MinimumLead,int MaximumLead)
{
    internal bool Valid(int gap)=>Hits>=0 && Misses>=0 && FalseAlarms>=0 && Quiet>=0 && Unknown>=0 &&
        (long)Hits+Misses+FalseAlarms+Quiet+Unknown is >0 and <=13 &&
        (Hits==0 ? MinimumLead==0 && MaximumLead==0 :
            MinimumLead>=1 && MinimumLead<=MaximumLead && MaximumLead<=gap-5);
}

public sealed record AudioRecognition(string Signature,int Onset,int Recognized,bool Lower);

// One listener per continuous stream. Start a new listener after a rewind.
// No gauge, screen, input, absolute timing hint or comparison branch is used.
public sealed class InteractionListener
{
    readonly AudioWindow window=new();
    readonly InteractionAudio learned;
    readonly byte[] shape;
    readonly byte[]? texture;
    double[]? prior,background;
    int continuous;
    int field;
    bool matching;
    internal InteractionListener(InteractionAudio audio)
    {
        if(!audio.Valid(int.MaxValue)) throw new ArgumentException("Invalid audio event.");
        learned=audio;
        shape=Convert.FromHexString(audio.Signature);
        if(audio.Texture!=null) texture=Convert.FromHexString(audio.Texture);
    }

    public AudioRecognition? Add(ReadOnlySpan<short> stereo)
    {
        var energy=SoundProbe.Features(stereo);
        field++;
        bool previous=matching;
        bool rise=window.Push(energy).Matches(shape);
        var now=texture==null ? null : AudioTexture.Measure(stereo);
        continuous=energy==SoundProbe.Missing ? 0 : continuous+1;
        matching=continuous>=5 && AudioTexture.Match(texture,rise,now,prior,background);
        background=prior;
        prior=now;
        return matching && !previous ? new(learned.Signature,field-1,field,learned.Lower) : null;
    }
}

// Autocorrelation of sample differences captures short-range waveform
// structure independently of volume, absolute phase and stereo placement.
// Sum channel products, never the channels themselves. No raw PCM survives.
internal static class AudioTexture
{
    const int Lags=16;

    internal static double[]? Measure(ReadOnlySpan<short> stereo)
    {
        if(stereo.Length<256) return null;
        double[] sums=new double[Lags+1];
        for(int i=2*(Lags+1);i<stereo.Length;i++)
        {
            double delta=stereo[i]-stereo[i-2];
            for(int k=0;k<=Lags;k++)
                sums[k]+=delta*(stereo[i-2*k]-stereo[i-2*k-2]);
        }
        for(int k=0;k<=Lags;k++) sums[k]/=stereo.Length;
        return sums;
    }

    internal static string? Learn(double[]? first,double[]? second)
    {
        if(first==null || second==null) return null;
        double norm=0;
        for(int i=1;i<=Lags;i++) norm+=first[i]*first[i];
        norm=Math.Sqrt(norm);
        if(first[0]<=0 || norm<.2*first[0]) return null;
        byte[] key=new byte[Lags];
        for(int i=0;i<Lags;i++) key[i]=(byte)(128+Math.Round(127*first[i+1]/norm));
        return Similarity(key,second)>=.8 ? Convert.ToHexString(key) : null;
    }

    internal static bool Valid(string signature)
    {
        if(signature.Length!=2*Lags || !signature.All(char.IsAsciiHexDigit)) return false;
        int norm=Convert.FromHexString(signature).Sum(x=>(x-128)*(x-128));
        return norm is >=125*125 and <=129*129;
    }

    static double Similarity(byte[] key,double[] frame,double[]? background=null)
    {
        double dot=0,left=0,right=0;
        for(int i=1;i<=Lags;i++)
        {
            double x=key[i-1]-128,y=frame[i]-(background?[i]??0);
            dot+=x*y;
            left+=x*x;
            right+=y*y;
        }
        return right>0 ? dot/Math.Sqrt(left*right) : 0;
    }

    internal static bool Match(byte[]? key,bool rise,double[]? now,double[]? prior,double[]? background)
    {
        if(key==null) return rise;
        if(now==null) return false;
        double similarity=Similarity(key,now);
        if(rise && similarity>=.8) return true;
        // A competing sound can mask the onset in the broad energy bands.
        // Require two increases, a different background and a matching
        // added component. A gain change alone must not trigger this path.
        return background!=null && prior!=null && background[0]>0 &&
            prior[0]>=1.1*background[0] && now[0]>prior[0] &&
            now[0]>=1.5*background[0] && now[0]<=5*background[0] && similarity>=.5 &&
            Similarity(key,background)<.5 && Similarity(key,now,background)>=.8;
    }
}

internal readonly record struct AudioCandidate(byte[]? Shape,byte[]? Aligned)
{
    internal bool Matches(byte[] learned)=>
        Shape!=null && AudioWindow.Same(learned,Shape) || Aligned!=null && AudioWindow.Same(learned,Aligned);
}

internal sealed class AudioWindow
{
    readonly double[][] history=new double[6][];
    int count;

    // Always compare two complete observations with the same background.
    // If an attack straddles a field boundary the last background sample
    // can itself contain a weaker version of the event. In that case also
    // test the previous three-field baseline, without looking ahead.
    public AudioCandidate Push(double[] energy)
    {
        if(energy==SoundProbe.Missing) {count=0;return default;}
        Array.Copy(history,1,history,0,5);
        history[5]=energy;
        if(count<6) count++;
        if(count<5) return default;
        var normal=Measure(1);
        var aligned=count==6 ? Measure(0) : null;
        return new(normal,aligned);
    }

    byte[]? Measure(int start)
    {
        Span<double> ambient=stackalloc double[8];
        for(int j=0;j<8;j++)
            ambient[j]=Math.Max(history[start][j],Math.Max(history[start+1][j],history[start+2][j]));
        Span<byte> shape=stackalloc byte[16];
        Rise(history[4],ambient,shape[..8]);
        Rise(history[5],ambient,shape[8..]);
        if(!Distinctive(shape)) return null;
        if(start==0)
        {
            Span<byte> partial=stackalloc byte[8];
            Rise(history[3],ambient,partial);
            double dot=0,prior=0,attack=0;
            for(int j=0;j<8;j++)
            {
                dot+=partial[j]*shape[j];
                prior+=partial[j]*partial[j];
                attack+=shape[j]*shape[j];
            }
            // Flat, unrelated or already full-strength audio cannot
            // excuse a contaminated baseline.
            if(prior*64<attack || prior*16>=9*attack || dot<.85*Math.Sqrt(prior*attack)) return null;
        }
        return shape.ToArray();
    }

    static void Rise(double[] frame,ReadOnlySpan<double> ambient,Span<byte> result)
    {
        double common=double.PositiveInfinity;
        for(int j=0;j<8;j++)
            common=Math.Min(common,(frame[j]+32)/(ambient[j]+32));
        common=Math.Max(1,common);
        for(int j=0;j<8;j++)
        {
            double rise=Math.Log2((frame[j]+32)/((ambient[j]+32)*common));
            result[j]=(byte)Math.Clamp(Math.Round(48*rise),0,255);
        }
    }

    internal static bool Distinctive(ReadOnlySpan<byte> shape)
    {
        for(int i=0;i<16;i+=8)
        {
            int peak=0,min=255;
            for(int j=i;j<i+8;j++)
            {
                peak=Math.Max(peak,(int)shape[j]);
                min=Math.Min(min,(int)shape[j]);
            }
            if(peak<40 || min!=0) return false;
        }
        return true;
    }

    internal static bool Same(byte[] a,byte[] b)
    {
        for(int i=0;i<16;i+=8)
        {
            double dot=0,left=0,right=0;
            for(int j=i;j<i+8;j++)
            {
                dot+=a[j]*b[j];
                left+=a[j]*a[j];
                right+=b[j]*b[j];
            }
            if(dot<.94*Math.Sqrt(left*right) || Math.Max(left,right)>4*Math.Min(left,right)) return false;
        }
        return true;
    }
}

public sealed partial class SoundProbe
{
    readonly List<double[]?> textures=[];

    internal void AddInteraction(ReadOnlySpan<short> stereo)
    {
        Add(stereo);
        textures.Add(AudioTexture.Measure(stereo));
    }

    internal double[]? Texture(int field)=>field>0 && field<=textures.Count ? textures[field-1] : null;

    internal int FirstMatch(int fields,byte[] shape,byte[]? texture)
    {
        var window=new AudioWindow();
        int continuous=0;
        for(int i=0;i<fields;i++)
        {
            bool rise=window.Push(frames[i]).Matches(shape);
            continuous=frames[i]==Missing ? 0 : continuous+1;
            if(continuous>=5 && AudioTexture.Match(texture,rise,Texture(i+1),Texture(i),Texture(i-1)))
                return i+1;
        }
        return 0;
    }

    internal bool Complete(int fields)=>frames.Count>=fields && !frames.Take(fields).Contains(Missing);

    internal IEnumerable<(int Field,AudioCandidate Candidate)> Events(int fields)
    {
        var window=new AudioWindow();
        for(int i=0;i<fields;i++)
        {
            var next=window.Push(frames[i]);
            if(next!=default) yield return (i+1,next);
        }
    }
}

public sealed partial class PhysicalResponseProbe
{
    internal sealed class AudioCheck(InteractionAudio audio,int gap,ResponseTiming timing,PhysicalResponseProbe[] arms)
    {
        int hits,misses,falseAlarms,quiet,unknown,min,max;
        readonly byte[] shape=Convert.FromHexString(audio.Signature);
        readonly byte[]? texture=audio.Texture==null ? null : Convert.FromHexString(audio.Texture);
        readonly SourceCheck? source=SourceCheck.Discover(audio,arms,gap);
        public AudioSourceEvidence? Source(MechanismStudy? study,InteractionAudio learned)=>
            source?.Result(arms,study,learned);

        public AudioTrials? Result()=>hits+misses+falseAlarms+quiet+unknown==0 ? null :
            new(hits,misses,falseAlarms,quiet,unknown,min,max);

        public int Recognition(PhysicalResponseProbe trial)=>trial.sound.FirstMatch(gap-1,shape,texture);

        public void Observe(PhysicalResponseProbe trial,int at)
        {
            var path=source?.Measure(trial);
            bool Fits(int side)
            {
                for(int i=0;i<timing.Confirmation;i++)
                    if(Math.Abs(trial.pace[i]-arms[side].pace[i])>=.025 ||
                        Math.Abs(trial.pace[i]-arms[side+1].pace[i])>=.025) return false;
                return true;
            }
            bool high=Fits(0),low=Fits(2);
            if(!trial.sound.Complete(gap-1) || trial.pace.Take(timing.Confirmation).Any(v=>v is not (>=0 and <=1)) ||
                high==low) {unknown++;source?.Observe(null,at);return;}
            source?.Observe((low==audio.Lower)==(at>0) ? path : null,at);
            if(low!=audio.Lower)
            {
                if(at>0) falseAlarms++; else quiet++;
            }
            else if(at==0) misses++;
            else
            {
                min=hits==0 ? gap-at : Math.Min(min,gap-at);
                max=Math.Max(max,gap-at);
                hits++;
            }
        }
    }
}
