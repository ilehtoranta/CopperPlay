namespace CopperPlay;

// Distance is the minimum Chebyshev distance to a pixel of this colour.
// Edges counts actual four-connected pixel boundaries.
public readonly record struct RegionDistance(int Color,int Distance,int Edges)
{
    internal const int Radius=32;

    internal static void Measure(int[] image,int width,int[] starts,ObjectTrack[] raw)
    {
        int height=image.Length/width;
        byte[] field=[];
        var queue=new Queue<int>();
        Dictionary<int,int> edges=[];
        Dictionary<int,int> distances=[];
        for(int i=0;i<starts.Length;i++)
        {
            var part=raw[i];
            if(starts[i]<0) continue;
            int left=Math.Max(0,part.X-(part.Width-1)/2-Radius);
            int top=Math.Max(0,part.Y-(part.Height-1)/2-Radius);
            int right=Math.Min(width-1,part.X+part.Width/2+Radius);
            int bottom=Math.Min(height-1,part.Y+part.Height/2+Radius);
            int stride=right-left+3,size=stride*(bottom-top+3);
            if(field.Length<size) field=new byte[size];
            Array.Fill(field,(byte)(Radius+1),0,size);
            // Count edges from the original flood-fill seed. Other pieces
            // of the same colour inside the rectangle cannot lend a touch.
            edges.Clear();
            void Visit(int k)
            {
                int color=image[k];
                if(color!=part.Color)
                {
                    edges[color]=edges.GetValueOrDefault(color)+1;
                }
                else
                {
                    int index=(k/width-top+1)*stride+k%width-left+1;
                    if(field[index]==0) return;
                    field[index]=0;
                    queue.Enqueue(k);
                }
            }
            Visit(starts[i]);
            while(queue.TryDequeue(out int k))
            {
                int x=k%width,y=k/width;
                if(x>0) Visit(k-1);
                if(x+1<width) Visit(k+1);
                if(k>=width) Visit(k-width);
                if(k+width<image.Length) Visit(k+width);
            }
            // Two passes over a padded patch propagate the exact distance
            // from the connected pixels, including inside hollow shapes.
            for(int y=top;y<=bottom;y++)
            {
                int p=(y-top+1)*stride+1;
                for(int x=left;x<=right;x++,p++)
                    Relax(field,p,-1,-stride);
            }
            distances.Clear();
            for(int y=bottom;y>=top && distances.Count<=64;y--)
            {
                int p=(y-top+1)*stride+stride-2;
                for(int x=right;x>=left;x--,p--)
                {
                    Relax(field,p,1,stride);
                    int color=image[y*width+x],d=field[p];
                    if(color==part.Color || d>Radius) continue;
                    if(!distances.TryGetValue(color,out int old) || d<old) distances[color]=d;
                    if(distances.Count>64) break;
                }
            }
            // Crowded or high-colour captures can abstain. A missing colour
            // is never treated as evidence of empty space.
            if(distances.Count<=64)
                raw[i]=part with {Regions=distances.Select(e=>
                    new RegionDistance(e.Key,e.Value,edges.GetValueOrDefault(e.Key))).ToArray()};
        }
    }

    static void Relax(byte[] field,int p,int step,int row)
    {
        int q=p+row;
        int best=Math.Min(Math.Min(field[p+step],field[q]),Math.Min(field[q-1],field[q+1]));
        if(best+1<field[p]) field[p]=(byte)(best+1);
    }
}
