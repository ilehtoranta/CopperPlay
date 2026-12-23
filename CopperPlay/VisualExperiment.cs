namespace CopperPlay;

public sealed record VisualRow(InputSegment Input,double[] Difference);
public sealed record VisualComparison(int[] Fields,VisualRow[] Rows,int[] Pixels,int Width,int Height);

public static class VisualExperiment
{
    // One callback per row. The host owns the snapshot and returns RGB frames
    // sampled from the same origin at the requested field offsets.
    public static VisualComparison Compare(InputSegment[] alternatives,int width,int height,
        Func<InputSegment,int[],int[][]> observe)
    {
        if(alternatives.Length is <1 or >3 || width<=0 || height<=0 ||
            alternatives.Any(a=>a.Fields!=alternatives[0].Fields || a.Fields is <1 or >InputMacro.MaxDuration))
            throw new ArgumentException("Expected one to three equal-duration alternatives.");
        int end=alternatives[0].Fields;
        int[] times=new[]{1,Math.Max(1,end/2),end}.Distinct().ToArray();
        InputSegment[] inputs=[new([],end,0,0),..alternatives];
        int stride=checked(width*times.Length);
        int[] pixels=new int[checked(stride*height*inputs.Length)];
        var rows=new VisualRow[inputs.Length];
        for(int r=0;r<inputs.Length;r++)
        {
            var frames=observe(inputs[r],times.ToArray());
            if(frames.Length!=times.Length || frames.Any(f=>f.Length!=width*height))
                throw new InvalidDataException("Inconsistent experiment geometry.");
            var difference=new double[times.Length];
            for(int c=0;c<times.Length;c++)
            {
                int changed=0;
                for(int y=0;y<height;y++)
                {
                    int column=y*stride+c*width;
                    int target=r*height*stride+column;
                    for(int x=0;x<width;x++)
                    {
                        int color=frames[c][y*width+x];
                        pixels[target+x]=color;
                        if(((pixels[column+x]^color)&0xffffff)!=0) changed++;
                    }
                }
                difference[c]=(double)changed/(width*height);
            }
            rows[r]=new(inputs[r],difference);
        }
        return new(times,rows,pixels,stride,height*inputs.Length);
    }
}

public sealed record SemanticEvidence(string Source,string Claim,string Observation,bool Supports,
    InputSegment Input,double[] Difference);
public sealed record SemanticBelief(string Claim,int Support,int Contradictions,double Confidence,SemanticEvidence Latest);

public sealed class SemanticMemory
{
    public const int Limit=24;
    public InteractionMemory Interactions {get;init;}=new();
    public List<SemanticEvidence> Evidence {get;init;}=[];

    public void Remember(SemanticEvidence item)
    {
        if(string.IsNullOrWhiteSpace(item.Source) || string.IsNullOrWhiteSpace(item.Claim) ||
            string.IsNullOrWhiteSpace(item.Observation) || item.Difference.Length is <1 or >3 ||
            item.Difference.Any(d=>!double.IsFinite(d) || d<0 || d>1))
            throw new InvalidDataException("Invalid semantic evidence.");
        if(Evidence.Any(e=>e.Source==item.Source)) return;
        Evidence.Add(item with {Claim=item.Claim.Trim()});
        if(Evidence.Count>Limit) Evidence.RemoveAt(0);
    }

    public SemanticBelief[] Recall()=>Evidence.AsEnumerable().Reverse()
        .GroupBy(e=>e.Claim,StringComparer.OrdinalIgnoreCase).Select(g=>
        {
            int yes=g.Count(e=>e.Supports),total=g.Count();
            return new SemanticBelief(g.Key,yes,total-yes,(yes+1d)/(total+2),g.First());
        }).Take(8).ToArray();
}