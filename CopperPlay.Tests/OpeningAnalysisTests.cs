using CopperPlay;
namespace CopperPlay.Tests;

public class OpeningAnalysisTests
{
    [Fact]
    public void AnimationIsNotProofOfActionGameplay()
    {
        var a=new OpeningAnalysis();
        var rgb=new int[6144];
        a.Observe(0,rgb);
        Array.Fill(rgb,0xffffff);
        a.Observe(2,rgb);
        var r=a.Describe("","");
        Assert.Equal(100,r.ChangedPercent);
        Assert.Equal("Avoin",Assert.Single(r.Hypotheses).Mode);
        Assert.Throws<ArgumentOutOfRangeException>(()=>a.Observe(2,rgb));
    }

    [Fact]
    public void SeparatesStableOpeningFromMixedMechanics()
    {
        var a=new OpeningAnalysis();
        int[] rgb=new int[6144];
        for(int i=14;i<21;i++) Array.Fill(rgb,0xffffff,i*96+40,16);
        for(int i=0;i<8;i++) a.Observe(i,rgb);
        var mixed=a.Describe("Buy upgrades and build towers.","Click Play. Aim with mouse.");
        Assert.Equal(0,mixed.ChangedPercent);
        Assert.True(mixed.StableTargets>0);
        Assert.Equal(3,mixed.Hypotheses.Length);
        Assert.Contains("aloituspainike",mixed.StartHint);
        var puzzle=a.Describe("Grid moves cost energy.","Press Enter to begin.");
        Assert.Contains("resurssia",Assert.Single(puzzle.Hypotheses).Aim);
        Assert.Equal(mixed.Visual,puzzle.Visual);
    }
    [Fact]
    public void SeparatesRewardsFromToolDescriptions()
    {
        var a=new OpeningAnalysis();
        a.Observe(0,new int[6144]);
        a.Observe(5,new int[6144]);
        var r=a.Describe("Rewards earned by gathering items while surviving.", "Press F to fire.");
        Assert.Contains("Kasvata ansioita.",r.Objectives);
        Assert.Contains("Kerää kohteita tai resursseja.",r.Objectives);
        Assert.Contains("Säilytä toimintakyky.",r.Objectives);
        Assert.DoesNotContain(r.Objectives,s=>s.Contains("Tuhoa"));
        Assert.DoesNotContain(r.Hypotheses,h=>h.Mode=="Talous");
    }
}
