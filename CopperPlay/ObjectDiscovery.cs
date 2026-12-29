using System.Runtime.InteropServices;

namespace CopperPlay;

// Exact, compact visual hypotheses. Position is the centre of the patch,
// rounded towards the top left. Shape includes the dimensions and colours.
public sealed record ObjectPatch(PixelPoint Position,int Width,int Height,string Shape);

public static class ObjectDiscovery
{
    // Apply to a cropped inventory slot. A fingerprint identifies an
    // appearance only. Give separate slots distinct names in the fact set.
    public static string Slot(int[] pixels,int width)
    {
        if(width<1 || pixels.Length==0 || pixels.Length%width!=0)
            throw new ArgumentException("Expected a complete inventory slot.");
        return Digest(pixels,width);
    }

    internal static string Digest(int[] pixels,int width)=>
        GameMemoryScope.Fingerprint($"object/raster/v1/{width}",MemoryMarshal.AsBytes(pixels.AsSpan()));

    internal static string? Patch(int[] pixels,int width,PixelPoint center,int w,int h)
    {
        int left=center.X-(w-1)/2,top=center.Y-(h-1)/2;
        if(left<0 || top<0 || left>width-w || top>pixels.Length/width-h) return null;
        int[] data=new int[w*h];
        for(int y=0;y<h;y++) Array.Copy(pixels,(top+y)*width+left,data,y*w,w);
        return Digest(data,w);
    }

    // A small multicolour sprite may have no individual component large
    // enough for a motion track. Group neighbouring uncommon colours first.
    // Require the whole patch to survive a second aligned observation.
    public static ObjectPatch[] Find(int[] scene,int[] later,int width)
    {
        if(width<16 || scene.Length%width!=0 || scene.Length/width<16 || later.Length!=scene.Length)
            throw new ArgumentException("Expected two aligned scene crops.");
        int height=scene.Length/width;
        var counts=new Dictionary<int,int>();
        foreach(int pixel in scene) counts[pixel]=counts.GetValueOrDefault(pixel)+1;
        int limit=Math.Max(16,scene.Length/100);
        var pending=scene.Select(c=>counts[c]<=limit).ToArray();
        var found=new List<(ObjectPatch Patch,double Score)>();
        var queue=new Queue<int>();
        for(int start=0;start<pending.Length;start++)
        {
            if(!pending[start]) continue;
            int left=start%width,right=left,top=start/width,bottom=top,size=0;
            double rarity=0;
            pending[start]=false;
            queue.Enqueue(start);
            while(queue.TryDequeue(out int i))
            {
                int x=i%width,y=i/width;
                left=Math.Min(left,x); right=Math.Max(right,x);
                top=Math.Min(top,y); bottom=Math.Max(bottom,y);
                size++;
                rarity+=1.0/counts[scene[i]];
                for(int v=Math.Max(0,y-2);v<=Math.Min(height-1,y+2);v++)
                for(int u=Math.Max(0,x-2);u<=Math.Min(width-1,x+2);u++)
                {
                    int k=v*width+u;
                    if(!pending[k]) continue;
                    pending[k]=false;
                    queue.Enqueue(k);
                }
            }
            int w=right-left+1,h=bottom-top+1;
            if(size<6 || w<2 || h<2 || left==0 || top==0 || right==width-1 || bottom==height-1 ||
                w>width/4 || h>height/4 || size*4L<(long)w*h) continue;
            PixelPoint at=new(left+(w-1)/2,top+(h-1)/2);
            var shape=Patch(scene,width,at,w,h)!;
            if(Patch(later,width,at,w,h)!=shape) continue;
            found.Add((new(at,w,h,shape),rarity*size/(w*h)));
        }
        var repeats=found.GroupBy(o=>o.Patch.Shape).ToDictionary(g=>g.Key,g=>g.Count());
        return found.OrderByDescending(o=>o.Score/repeats[o.Patch.Shape]).Take(32).Select(o=>o.Patch).ToArray();
    }
}
