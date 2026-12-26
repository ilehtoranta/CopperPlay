namespace CopperPlay;

// Distance is a lower bound on pixel separation, exact within two pixels.
// Edges counts actual four-connected pixel boundaries.
public readonly record struct RegionDistance(int Color,int Distance,int Edges)
{
    internal const int Radius=32;

    internal static void Measure(int[] image,int width,int[] starts,ObjectTrack[] raw)
    {
        int height=image.Length/width;
        var seen=new bool[image.Length];
        var queue=new Queue<int>();
        Dictionary<int,int> edges=[];
        Dictionary<int,int> near=[];
        Dictionary<int,int> distances=[];
        for(int i=0;i<starts.Length;i++)
        {
            var part=raw[i];
            if(starts[i]<0) continue;
            int left=part.X-(part.Width-1)/2,top=part.Y-(part.Height-1)/2;
            int right=left+part.Width-1,bottom=top+part.Height-1;
            distances.Clear();
            for(int y=Math.Max(top-Radius,0);y<=Math.Min(bottom+Radius,height-1);y++)
            {
                int dy=Math.Max(0,Math.Max(top-y,y-bottom));
                for(int x=Math.Max(left-Radius,0);x<=Math.Min(right+Radius,width-1);x++)
                {
                    int color=image[y*width+x];
                    if(color==part.Color) continue;
                    int d=Math.Max(dy,Math.Max(left-x,x-right));
                    if(!distances.TryGetValue(color,out int old) || d<old) distances[color]=d;
                }
            }
            // Count edges from the original flood-fill seed. Other pieces
            // of the same colour inside the rectangle cannot lend a touch.
            edges.Clear();
            near.Clear();
            bool boundary=false;
            void Visit(int k)
            {
                int color=image[k];
                if(color!=part.Color)
                {
                    boundary=true;
                    edges[color]=edges.GetValueOrDefault(color)+1;
                }
                else if(!seen[k]) {seen[k]=true;queue.Enqueue(k);}
            }
            Visit(starts[i]);
            while(queue.TryDequeue(out int k))
            {
                int x=k%width,y=k/width;
                boundary=false;
                if(x>0) Visit(k-1);
                if(x+1<width) Visit(k+1);
                if(k>=width) Visit(k-width);
                if(k+width<image.Length) Visit(k+width);
                if(!boundary) continue;
                // A hollow component can enclose unrelated pixels. Measure
                // the guard around its own boundary, including diagonals.
                for(int dy=Math.Max(-2,-y);dy<=Math.Min(2,height-1-y);dy++)
                for(int dx=Math.Max(-2,-x);dx<=Math.Min(2,width-1-x);dx++)
                {
                    int color=image[k+dy*width+dx];
                    if(color==part.Color) continue;
                    int d=Math.Max(Math.Abs(dx),Math.Abs(dy));
                    if(!near.TryGetValue(color,out int old) || d<old) near[color]=d;
                }
            }
            // Crowded or high-colour captures can abstain. A missing colour
            // is never treated as evidence of empty space.
            if(distances.Count<=64)
                raw[i]=part with {Regions=distances.Select(e=>
                    new RegionDistance(e.Key,near.GetValueOrDefault(e.Key,Math.Max(3,e.Value)),
                        edges.GetValueOrDefault(e.Key))).ToArray()};
        }
    }
}
