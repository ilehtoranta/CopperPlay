namespace CopperPlay.Tests;

public sealed class ImpactStudyTests
{
    const int Width=120;
    static readonly PlaceEffect Place=new("section","source",
        Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),.7,0,
        new(["p","q"],4,0,0),new(["p"],4,0,0),-.2,-.2,-.16);

    static AttributionTrial Trial()
    {
        int[] times=ObjectAttribution.ObservationFields(4);
        EncounterSample[] Path(bool lost)=>times.Select(t=>new EncounterSample([],[.2],
            lost && t>=20 ? .5 : .7)).ToArray();
        return new([new(1,1,71,39,12,12,144,0,0,10)],times,
            [Path(true),Path(false),Path(false),Path(false)]);
    }

    static void Simulate(InputSegment[] plan,int[] times,ImpactProbe probe,string mode)
    {
        var inputs=plan.SelectMany(p=>Enumerable.Repeat(p.Held,p.Fields)).ToArray();
        Assert.Equal(times.Length,inputs.Length);
        int duration=inputs.Count(keys=>keys.Contains("q"));
        bool challenge=duration is 5 or 7;
        bool exposed=inputs.Take(mode=="reversal" && challenge ? 5 : 6).Any(keys=>keys.Contains("q"));
        bool rescued=inputs.Skip(4).Take(5).Any(keys=>keys.Contains("p"));
        bool loss=exposed && !rescued;
        var pixels=new int[Width*80];
        var audio=new short[512];
        foreach(int t in times)
        {
            if(mode=="missing" && t==20) continue;
            Array.Clear(pixels);
            int travel=Math.Min(t*3,loss || mode=="alias" ? 40 : 33);
            if(mode is "delayed" or "post" or "jitter" or "overlap" or "reversal")
            {
                int reveal=mode=="post" ? 20 : mode=="jitter" && challenge ? 17 : 16;
                travel=Math.Min(t*3,35);
                if(t>=reveal && loss) travel=mode=="overlap" && challenge ? 36 : 38;
            }
            int pan=0,offset=0;
            if(mode.StartsWith("motion",StringComparison.Ordinal))
            {
                // Identical final separation for every arm. One approach
                // slows down, another crosses the direct path at an angle.
                bool direct=loss;
                bool oblique=!direct && mode is "motion-angle" or "motion-pan";
                if(mode=="motion-pan") pan=t%4;
                travel=2*t;
                if(t>8)
                {
                    if(direct || oblique) travel=t<12 ? 23-2*(12-t) : Math.Min(35,23+4*(t-12));
                    else travel=t<12 ? 29-3*(12-t) : Math.Min(35,29+2*(t-12));
                }
                if(oblique && t>8 && t<15) offset=-3*Math.Min(t-8,15-t);
                // A losing pulse starts no later than field six. Only
                // react to its five-field release once it is observable.
                if(mode=="motion-shift" && loss && duration==5 && t>=11)
                    travel=t==11 ? 24 : Math.Min(35,29+2*(t-12));
            }
            for(int y=34;y<46;y++)
            {
                Array.Fill(pixels,1,y*Width+66+pan,12);
                if(mode!="vanished" || t<18)
                    Array.Fill(pixels,2,(y+offset)*Width+14+travel+pan,12);
                if(mode=="competing")
                    Array.Fill(pixels,4,y*Width+108-Math.Min(t*3,30),12);
            }
            if(mode=="prefix" && plan.Length>2 && t==1) pixels[0]=1;
            if(loss && t>=20) pixels[1]=3;
            for(int i=0;i<audio.Length;i++)
                audio[i]=(short)(1000*Math.Sin(i/2*(loss && t>=15 ? .6 : .1)));
            probe.Add(loss && t>=20 ? .5 : .7,pixels,Width,mode=="silent" ? [] : audio);
        }
    }

    [Theory]
    [InlineData("touch")]
    [InlineData("alias")]
    [InlineData("vanished")]
    [InlineData("silent")]
    [InlineData("competing")]
    public void SeparatesVisibleTouchesFromIndistinguishableOutcomes(string mode)
    {
        int calls=0;
        var study=ObjectAttribution.StudyImpact(Trial(),Place,(p,t,o)=>
        {
            calls++;
            Simulate(p,t,o,mode);
        });
        Assert.NotNull(study);
        Assert.Equal(calls,study.Rollouts);
        Assert.Equal(3,study.Contrasts.Length);
        Assert.Equal(mode=="alias",study.VisualCounterexample);
        Assert.Equal(mode=="touch",study.RepeatedTouchAssociation);
        foreach(var c in study.Contrasts)
        {
            Assert.Equal(20,c.LossField);
            Assert.Equal(c.Control=="p" ? 10 : 6,c.LosingStart);
            Assert.Equal(c.Control=="p" ? 9 : 7,c.ClearStart);
            Assert.Equal(mode=="silent" ? null : 15,c.CueField);
            Assert.Equal(mode=="silent" ? null : 15,c.FirstAudioDifference);
            Assert.Equal(mode=="touch",c.SelectiveTouch);
            if(mode=="competing")
            {
                Assert.Null(c.Passage);
                Assert.Equal(2,c.Passages.Length);
                continue;
            }
            if(mode=="vanished") {Assert.Null(c.Passage);continue;}
            var pass=Assert.IsType<ImpactPass>(c.Passage);
            Assert.Equal(14,pass.LosingTouch);
            Assert.Equal(mode=="alias" ? 14 : 0,pass.ClearTouch);
            Assert.Equal(mode=="alias" ? 20 : 12,c.FirstImageDifference);
            Assert.Equal(mode=="alias" ? 0 : 12,pass.FirstPoseDifference);
        }
    }

    [Theory]
    [InlineData("prefix")]
    [InlineData("missing")]
    public void IncompleteOrContradictoryEvidenceIsRejected(string mode)
    {
        Assert.Throws<InvalidDataException>(()=>ObjectAttribution.StudyImpact(Trial(),Place,
            (p,t,o)=>Simulate(p,t,o,mode)));
    }

    [Fact]
    public void DelayedGeometryPredictsUnseenDurationsWithoutUsingGaugeChanges()
    {
        int calls=0;
        var study=ObjectAttribution.StudyBoundary(Trial(),Place,(p,t,o)=>
        {
            calls++;
            Simulate(p,t,o,"delayed");
        })!;
        Assert.Equal(calls,study.Rollouts);
        Assert.Equal(3,study.Contrasts.Length);
        Assert.True(study.VisualCounterexample);
        Assert.False(study.RepeatedTouchAssociation);
        var result=Assert.IsType<BoundaryStudy>(study.Boundary);
        Assert.Equal(24,result.TrainingTrials);
        Assert.Equal(24,result.ValidationTrials);
        Assert.Equal(24,result.PulsePredictions);
        Assert.Equal(0,result.PulseErrors);
        Assert.Equal(1,result.ObservedPoseLag);
        var gap=Assert.IsType<GapBoundary>(result.Gap);
        Assert.Equal(1,gap.DisplayLag);
        Assert.True(gap.Predict(1,2,16,3));
        Assert.False(gap.Predict(1,2,16,6));
        Assert.Null(gap.Predict(1,2,16,5));
        Assert.Null(gap.Predict(1,2,15,3));
        Assert.Null(gap.Predict(1,4,16,3));
        Assert.Null(gap.Predict(3,2,16,3));
    }

    [Theory]
    [InlineData("overlap")]
    [InlineData("post")]
    [InlineData("jitter")]
    [InlineData("alias")]
    [InlineData("competing")]
    [InlineData("touch")]
    public void LateOrAmbiguousMotionCannotBecomeSpatialEvidence(string mode)
    {
        var result=ObjectAttribution.StudyBoundary(Trial(),Place,
            (p,t,o)=>Simulate(p,t,o,mode))!.Boundary!;
        Assert.Null(result.Gap);
        Assert.NotNull(result.Pulse);
        Assert.True(result.Pulse.Predict("q",6,6));
        Assert.False(result.Pulse.Predict("q",6,7));
        Assert.Null(result.Pulse.Predict("p",6,7));
        Assert.Null(result.Pulse.Predict("q",9,7));
        Assert.Null(result.Pulse.Predict("q",6,13));
    }

    [Fact]
    public void DisagreementOnReservedStartsInvalidatesTimingModel()
    {
        var result=ObjectAttribution.StudyBoundary(Trial(),Place,
            (p,t,o)=>Simulate(p,t,o,"reversal"))!.Boundary!;
        Assert.Null(result.Pulse);
        Assert.Equal(2,result.PulseErrors);
        Assert.NotNull(result.Gap);
    }

    [Fact]
    public void MissingCueSkipsAdditionalForks()
    {
        int calls=0;
        var result=ObjectAttribution.StudyBoundary(Trial(),Place,(p,t,o)=>
        {
            calls++;
            Simulate(p,t,o,"silent");
        });
        Assert.Null(result!.Boundary);
        Assert.Equal(ObjectAttribution.StudyImpact(Trial(),Place,
            (p,t,o)=>Simulate(p,t,o,"silent"))!.Rollouts,calls);
    }

    [Fact]
    public void ClosestApproachRespectsDirectionAngleAndTimeLimit()
    {
        var direct=new RelativeApproach(1,2,10,-10,0,5,0);
        var crossing=direct with {Vx=3,Vy=4};
        Assert.Equal(0,direct.AngleDegrees);
        Assert.Equal(5,direct.ClosestDistance(1));
        Assert.Equal(0,direct.ClosestDistance(5));
        Assert.Equal(direct.Speed,crossing.Speed);
        Assert.Equal(3,crossing.ClosingSpeed);
        Assert.Equal(8,crossing.ClosestDistance(4),8);
        Assert.Equal(53.13,crossing.AngleDegrees,2);
        Assert.Equal(-53.13,(crossing with {Vy=-4}).AngleDegrees,2);
        Assert.Equal(10,(direct with {Vx=-5}).ClosestDistance(4));
        Assert.Equal(10,(direct with {Vx=0}).ClosestDistance(4));
    }

    [Theory]
    [InlineData("motion-speed")]
    [InlineData("motion-angle")]
    [InlineData("motion-pan")]
    public void MotionSeparatesIdenticalGapsOnReservedTrials(string mode)
    {
        var study=ObjectAttribution.StudyBoundary(Trial(),Place,
            (p,t,o)=>Simulate(p,t,o,mode))!.Boundary!;
        Assert.Null(study.Gap);
        var motion=Assert.IsType<MotionStudy>(study.Motion);
        Assert.Equal(48,motion.Measured);
        Assert.False(motion.ConflictingApproaches);
        Assert.Equal(0,motion.Competing);
        Assert.Equal(0,motion.TooLate);
        Assert.Equal(4,motion.Comparisons.Length);
        var model=Assert.IsType<MotionBoundary>(motion.Boundary);
        foreach(var pair in motion.Comparisons)
        {
            var x=Assert.Single(pair.Losing);
            var y=Assert.Single(pair.Clear);
            Assert.Equal(17,x.Distance);
            Assert.Equal(x.Distance,y.Distance);
            Assert.Equal(4,x.Speed);
            Assert.Equal(mode=="motion-speed" ? 2 : 5,y.Speed);
            Assert.True(model.Predict(x));
            Assert.False(model.Predict(y));
            Assert.Null(model.Predict(x with {Field=16}));
            Assert.Null(model.Predict(x with {Color=3}));
            Assert.Null(model.Predict(x with {Vx=0}));
            Assert.Null(model.Predict(x with {Vx=double.NaN}));
            Assert.Null(model.Predict(x with {Vx=3}));
        }
    }

    [Theory]
    [InlineData("motion-shift")]
    [InlineData("post")]
    [InlineData("competing")]
    [InlineData("touch")]
    [InlineData("vanished")]
    public void UnverifiedTrajectoriesCannotPromoteAMotionBoundary(string mode)
    {
        var study=ObjectAttribution.StudyBoundary(Trial(),Place,
            (p,t,o)=>Simulate(p,t,o,mode))!.Boundary!;
        Assert.Null(study.Motion?.Boundary);
        if(mode=="motion-shift") Assert.True(study.Motion!.ConflictingApproaches);
        Assert.NotNull(study.Pulse);
    }

    [Fact]
    public void CancellationStopsBeforeAnotherFork()
    {
        using var cancel=new CancellationTokenSource();
        int calls=0;
        Assert.Throws<OperationCanceledException>(()=>ObjectAttribution.StudyImpact(Trial(),Place,(p,t,o)=>
        {
            calls++;
            cancel.Cancel();
        },cancel:cancel.Token));
        Assert.Equal(1,calls);
    }
}
