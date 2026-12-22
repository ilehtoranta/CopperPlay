using CopperPlay;
using System.Text.Json;
using System.Diagnostics;

public sealed class NavigationExperiment
{
    // One control period = four fields. Parameters and scoring stay in the evaluator.
    private static readonly Motor[] Inputs=[new("a",4),new("b",4),new("c",4),new("d",4)];
    private sealed class Course(int seed,bool reverse=false,bool unseen=false)
    {
        private double x,progress,velocity=(seed%2==0 ? 1 : -1)*.025, speed=.8;
        private int time,collisions,recovered=-1;
        private double lastForce;
        private double Bend(double p)=>unseen
            ? .22*Math.Sin(p/(4.1+seed%43*.1))+.12*Math.Sin(p/(2.2+seed%21*.1)+p*p*.0004)
            : .24*Math.Sin(p/(4+seed%5))+.1*Math.Sin(p/(2+seed%3));
        public double[] See()
        {
            int[] rgb=new int[64*24];
            for(int y=0;y<24;y++)
            {
                double far=(23-y)/6.0;
                double center=32+24*(Bend(progress+far)-x);
                for(int u=0;u<64;u++)
                {
                    bool path=Math.Abs(u-center)<(9-far*(1+seed%3*.25));
                    bool texture=(int)(progress*3+y)%9<3;
                    rgb[y*64+u]=path ? texture ? 0xbebebe : 0xeeeeee : (u+y+time+seed)%7*0x010101;
                }
            }
            // An animated, unrelated signal.
            for(int i=0;i<8;i++) rgb[i]=time%2==0 ? 0xffffff : 0;
            return SensoryInput.Encode(rgb,64,24);
        }
        public void Step(Motor input)
        {
            int sign=reverse ? -1 : 1;
            double force=input.Input switch {"a"=>-.055*sign,"b"=>.055*sign,_=>0};
            double delay=unseen ? (seed%5)*.05 : 0;
            velocity=(.51+.05*(seed%4))*velocity+(1-delay)*force+delay*lastForce;
            lastForce=force;
            if(++time==(unseen ? 11+seed%9 : 14)) velocity+=seed%2==0 ? .086 : -.086;
            speed=Math.Clamp(speed+(input.Input=="d" ? -.21 : .05),.28,1);
            x+=velocity;
            progress+=speed;
            double offset=Math.Abs(x-Bend(progress));
            if(offset>.29) { collisions++; speed*=.48; }
            int disturbance=unseen ? 11+seed%9 : 14;
            if(time>disturbance && recovered<0 && offset<.12) recovered=time-disturbance;
        }
        public Result Score(double loss,int advice)=>new(progress>=34 && collisions<6,time*4,collisions,recovered,loss/time,advice);
    }
    private sealed record Result(bool Finished,int Fields,int Collisions,int Recovery,double Error,int Consultations);

    private static Result Attempt(int seed,SkillMemory memory,bool practice=false,bool reverse=false,bool unseen=false)
    {
        var world=new Course(seed,reverse,unseen);
        var learner=new Navigation {Memory=memory};
        var rng=new Random(seed);
        double loss=0;
        int advice=0;
        var now=world.See();
        for(int i=0;i<48;i++)
        {
            string observation=JsonSerializer.Serialize(now);
            if(learner.Consultation(observation)!=null)
            {
                // Scripted adviser can only nominate a previously seen picture.
                advice++;
                learner.Propose(new("Reproduce the initial view","Similar pictures recur",
                    "Reconsider if the view keeps changing",learner.Aim?.Example??now),observation);
            }
            var choice=learner.Choose(now,Inputs);
            if(practice && rng.Next(3)==0) choice=memory.Predict(now,learner.Trace,Inputs[rng.Next(Inputs.Length)]);
            world.Step(choice.Input);
            var after=world.See();
            learner.Observe($"{seed}/{i}/{reverse}",now,choice,after);
            loss+=learner.Surprise;
            now=after;
        }
        return world.Score(loss,advice);
    }

    private static SkillMemory Restore(byte[] bytes)=>JsonSerializer.Deserialize<SkillMemory>(bytes)!;

    [Fact]
    public void DevelopmentCurve()
    {
        var results=new List<object>();
        foreach(int start in new[]{503,719,1019})
        foreach(int units in new[]{0,1,4})
        {
            var memory=new SkillMemory();
            var timer=Stopwatch.StartNew();
            for(int i=0;i<units*4;i++) Attempt(start+i,memory,true);
            var elapsed=timer.ElapsedMilliseconds;
            var bytes=JsonSerializer.SerializeToUtf8Bytes(memory);
            var runs=Enumerable.Range(2300,10).Select(n=>Attempt(n,Restore(bytes))).ToArray();
            Assert.Equal(units*192,memory.Updates);
            var changed=Restore(bytes);
            var reversal=Attempt(3400,changed,false,true);
            var retention=Attempt(3401,changed);
            results.Add(new { start,units,fields=memory.Updates*4,elapsed,bytes=bytes.Length,
                finishes=runs.Count(r=>r.Finished),error=runs.Average(r=>r.Error),runs,reversal,retention });
        }
        if(Environment.GetEnvironmentVariable("COPPERPLAY_CURVE") is {} path)
            File.WriteAllBytes(path,JsonSerializer.SerializeToUtf8Bytes(results));
    }

    [Fact]
    public void PairedTransfer()
    {
        if(Environment.GetEnvironmentVariable("COPPERPLAY_SEALED") is not {} path) return;
        using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        var trained=new SkillMemory();
        var timer=Stopwatch.StartNew();
        for(int i=0;i<16;i++) Attempt(1019+i,trained,true);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(trained);
        var elapsed=timer.ElapsedMilliseconds;
        var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        var seeds=new Random(846012).GetItems(Enumerable.Range(5000,100000).ToArray(),20);
        Assert.Equal(20,seeds.Distinct().Count());
        var pairs=seeds.Select(seed=>new {seed,
            fresh=Attempt(seed,new(),unseen:true),experienced=Attempt(seed,Restore(bytes),unseen:true)}).ToArray();
        int cold=pairs.Count(x=>x.fresh.Finished),warm=pairs.Count(x=>x.experienced.Finished);
        JsonSerializer.Serialize(output,new {hash,elapsed,fields=trained.Updates*4,bytes=bytes.Length,
            cold,warm,passed=warm>=16 && warm-cold>=4,costUsd=0,pairs});
        Assert.True(warm>=16 && warm-cold>=4,$"Transfer gate failed. Fresh {cold}, experienced {warm}.");
    }

    [Fact]
    public void NoFutureLookupsOrReplayInflation()
    {
        var memory=new SkillMemory();
        var e=new Experience("s",[0],[0],Inputs[0],[1]);
        memory.Learn(e);
        memory.Learn(e);
        Assert.Equal(1,memory.Updates);
        Assert.Equal(1,memory.Predict([0],[0],Inputs[0]).Picture[0]);
        Assert.Equal(0,memory.Predict([0],[0],Inputs[1]).Picture[0]);
        Assert.Equal(1,memory.Updates);
    }
}
