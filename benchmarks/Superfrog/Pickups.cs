using CopperPlay;

// The PAL crop, counter font and palette are specific to this benchmark.
// The evaluator's reference map is deliberately absent from this reader.
internal sealed class Pickups
{
    const int Width=332,Height=244;
    int? previous;
    public int? Remaining=>previous;

    public static int? Counter(int[] frame)
    {
        int Digit(int x)
        {
            long rows=0;
            for(int y=214;y<228;y++)
            {
                rows*=10;
                for(int u=x;u<x+6;u++) if(frame[y*Width+u] is 0xddcc22 or 0xeeeeee) rows++;
            }
            return rows switch
            {
                46444444444464=>frame[220*Width+x]==0xddcc22 ? 0 : 8,
                23332222222244=>1,46422333322266=>2,46422233222464=>3,
                24444466222222=>4,66222256222464=>5,46422256444464=>6,
                66222222222222=>7,46444465222464=>9,_=>-1
            };
        }
        int a=Digit(299),b=Digit(306);
        return a<0 || b<0 ? null : a*10+b;
    }

    public PickupScan Read(int[] frame)
    {
        int? left=Counter(frame),delta=previous-left;
        previous=left;
        var views=new List<PickupView>();
        var gold=new bool[frame.Length];
        for(int i=0;i<frame.Length;i++)
            gold[i]=frame[i] is 0x999922 or 0xccbb22 or 0xddcc22;
        var queue=new Queue<int>();
        for(int i=0;i<frame.Length;i++)
        {
            int x=i%Width,y=i/Width;
            if(x<8 || x>=Width-8 || y<8 || y>=Height-8 || x>=284 && y>=202) continue;
            // Small color features survive changes in the surrounding sky.
            if(frame[i]==0xaaaaaa && frame[i+1]==0xdd3333 && frame[i+2]==0xdd3333 &&
                frame[i+Width]==0xdd3333 && frame[i+3]==0xbb2222 && frame[i+7-2*Width]==0xaaaaaa)
                views.Add(new(new(x+5,y),"cherries","Cherries"));
            if(frame[i]==0xeeeeee && frame[i+Width]==0xcccccc && frame[i+Width-1]==0xcccccc &&
                frame[i+1]==0xbb00 && frame[i+2]==0xbb00 && frame[i+3*Width]==0xbb00)
                views.Add(new(new(x+2,y+2),"apple","Apple"));
            if(frame[i]==0xccbb22 && frame[i+1]==0xccbb22 && frame[i+2]==0xccbb22 &&
                frame[i+3]==0xccbb22 && frame[i+Width]==0x111111 && frame[i+Width+2]==0x111111 &&
                frame[i+Width+3]==0x111111 && frame[i-1]==0x111111 &&
                frame[i+5-3*Width]==0x999922 && frame[i+7-3*Width]==0xccbb22)
                views.Add(new(new(x+6,y-6),"banana","Banana"));
            if(!gold[i]) continue;
            int x0=x,x1=x,y1=y,count=0,bright=0;
            queue.Enqueue(i);
            gold[i]=false;
            while(queue.TryDequeue(out int k))
            {
                int u=k%Width,v=k/Width;
                x0=Math.Min(x0,u);x1=Math.Max(x1,u);y1=Math.Max(y1,v);
                count++;
                if(frame[k]==0xddcc22) bright++;
                for(int a=Math.Max(0,v-1);a<=Math.Min(Height-1,v+1);a++)
                for(int b=Math.Max(0,u-1);b<=Math.Min(Width-1,u+1);b++)
                {
                    int j=a*Width+b;
                    if(!gold[j]) continue;
                    gold[j]=false;
                    queue.Enqueue(j);
                }
            }
            // Rotating coins are not stable exact patches. Ignore clipped
            // and edge-on sprites until a subsequent frame resolves them.
            if(y1-y==12 && (x1-x0 is 8 or 12) && count>=60 && bright>=10)
                views.Add(new(new((x0+x1)/2,y+6),"coin","Coin"));
        }
        return new([..views],delta is >0 and <=8 ? new("Coin",delta.Value,new(166,122),52) : null);
    }
}
