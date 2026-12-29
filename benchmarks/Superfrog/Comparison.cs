using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Independent evaluator. The reference never enters CopperPlay. The key
// measures changes between neighboring pixels so palette differences
// between an emulator and a published PNG don't require color calibration.
internal sealed class Comparison
{
    readonly Dictionary<uint,int> unique=[];
    public int Width { get; }
    public int Height { get; }

    public Comparison(string path)
    {
        using var bitmap=new Bitmap(path);
        Width=bitmap.Width;
        Height=bitmap.Height;
        var pixels=new int[checked(Width*Height)];
        var data=bitmap.LockBits(new(0,0,Width,Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try { Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
        finally { bitmap.UnlockBits(data); }
        for(int y=4;y<Height-5;y++)
        for(int x=4;x<Width-5;x++)
        {
            int i=y*Width+x;
            if(pixels[i]==pixels[i+1] && pixels[i]==pixels[i+Width]) continue;
            uint key=Pattern(pixels,i,Width);
            if(!unique.TryAdd(key,i)) unique[key]=-1;
        }
    }

    static uint Pattern(int[] p,int i,int stride)
    {
        uint key=2166136261;
        for(int y=-4;y<=4;y+=2)
        for(int x=-4;x<=4;x+=2)
        {
            int j=i+y*stride+x,c=p[j];
            int value=(c==p[j+1]?0:1)+(c==p[j+stride]?0:2)+(c==p[j+stride+1]?0:4);
            key=unchecked((key^(uint)value)*16777619);
        }
        return key;
    }

    public (int X,int Y,int Hits)? Locate(int[] scene,int width,int height)
    {
        var votes=new Dictionary<(int X,int Y),int>();
        for(int y=4;y<height-5;y+=2)
        for(int x=4;x<width-5;x+=2)
        {
            int i=y*width+x;
            if(scene[i]==scene[i+1] && scene[i]==scene[i+width]) continue;
            if(!unique.TryGetValue(Pattern(scene,i,width),out int at) || at<0) continue;
            var delta=(at%Width-x,at/Width-y);
            votes[delta]=votes.GetValueOrDefault(delta)+1;
        }
        var best=votes.OrderByDescending(v=>v.Value).Take(2).ToArray();
        if(best.Length==0 || best[0].Value<10 || best.Length==2 && best[0].Value<best[1].Value*2)
            return null;
        return (best[0].Key.X,best[0].Key.Y,best[0].Value);
    }
}
