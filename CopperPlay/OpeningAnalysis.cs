using System.Text.RegularExpressions;

namespace CopperPlay;

public sealed record GameHypothesis(string Mode, string Evidence, string Aim, string Test, Mechanic Kind = Mechanic.Unknown);
public sealed record OpeningReport(int Samples, double SpanSeconds, double ChangedPercent,
    int StableTargets, string Visual, string StartHint, string[] Objectives, GameHypothesis[] Hypotheses);

// A passive opening window. No game IDs, titles, reward, recorded inputs or simulator handles.
public sealed class OpeningAnalysis
{
    private int[]? previous;
    private readonly Dictionary<PixelPoint,int> persistence = new();
    private double first, last;
    private int samples;
    private long changed;

    public void Observe(double seconds, int[] rgb)
    {
        if (!double.IsFinite(seconds) || seconds < 0 || samples > 0 && seconds <= last)
            throw new ArgumentOutOfRangeException(nameof(seconds));
        if (rgb.Length != 96*64) throw new ArgumentException("Expected 96 x 64 viewport.");
        if (samples >= 128) throw new InvalidOperationException("Start a fresh opening window.");
        if (previous == null) first = seconds;
        else
            for (int i=0;i<rgb.Length;i++)
                if (Math.Abs((rgb[i]&255)-(previous[i]&255)) +
                    Math.Abs((rgb[i]>>8&255)-(previous[i]>>8&255)) +
                    Math.Abs((rgb[i]>>16&255)-(previous[i]>>16&255)) >= 90) changed++;
        foreach (var p in ScreenTargets.Find(rgb,96,64).Select(p => new PixelPoint(p.X/4,p.Y/4)).Distinct())
            persistence[p] = persistence.GetValueOrDefault(p)+1;
        previous = (int[])rgb.Clone();
        last = seconds;
        samples++;
    }

    public OpeningReport Describe(string description, string controls)
    {
        if (samples < 2) throw new InvalidOperationException("At least two samples required.");
        double rate = 100.0*changed/((samples-1)*96*64);
        int stable = persistence.Values.Count(n => n >= .8*samples);
        string visual = last-first < 1 ? "Liian lyhyt havainto." :
            rate < .1 ? "Alkukuva pysyy lähes paikallaan." :
            rate < 4 ? "Alkukuvassa näkyy paikallista liikettä." : "Suuri osa näkymästä muuttuu itsestään.";
        if (stable > 0) visual += " Kuvassa on pysyviä mahdollisia käyttöliittymäkohteita.";
        // English brief heuristics are independent of visual measurements. Multi-label by design.
        static bool Has(string s,string pattern) => Regex.IsMatch(s, @"\b(?:"+pattern+@")\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        string text = description+" "+controls;
        bool Match(string pattern) => Has(text,pattern);
        string start = Has(controls,@"click\s+(?:on\s+)?(?:play|start|begin)") ? "Etsi aloituspainike ja tarkista näkymän vaihdos." :
            Has(controls,@"press [\w ]{1,20}to (?:begin|start|play)") ? "Aloita ohjeen näppäimellä ja tarkista näkymän vaihdos." :
            "Aloitustapaa ei voitu tunnistaa.";
        // Keep scoring language separate from the control vocabulary.
        List<string> objectives = [];
        bool Goal(string pattern) => Has(description,pattern);
        if (Goal("earn(?:ed|ing|s)?|dollars?|coins?|profit|income|money|cash"))
            objectives.Add("Kasvata ansioita.");
        if (Goal("destroy(?:ing|ed|s)?|kills?|defeat(?:ing|ed)?|eliminate"))
            objectives.Add("Tuhoa kohteita tai kukista vastustajia.");
        if (Goal("gather(?:ed|ing|s)?|collect(?:ed|ing|s)?|pick up|harvest(?:ing|ed)?"))
            objectives.Add("Kerää kohteita tai resursseja.");
        if (Goal("surviv(?:e|es|al|ing|ed)|stay(?:ing)? alive|preserve|protect|defend"))
            objectives.Add(Goal("base|core|fortress|castle") ? "Pidä puolustettava kohde hengissä." :
                "Säilytä toimintakyky.");
        if (Goal("turn-based|per turn")) objectives.Add("Suunnittele vuorot erikseen.");
        if (Goal("seconds?|time spent|duration|minutes?|elapsed"))
            objectives.Add("Tarkista, miten kesto vaikuttaa tulokseen.");
        if (objectives.Count == 0) objectives.Add("Pisteytyksen tavoite vaatii lisähavaintoja.");
        List<GameHypothesis> modes = [];
        if (Match("shoot|shooting|fire|aim|projectiles?|bullets?"))
            modes.Add(new("Toiminta","Ohje mainitsee tähtäämisen tai ampumisen.",
                "Seuraa uhkia ja kohdista laukaukset liikkuviin kohteisiin.",
                "Muuttuuko kohde laukauksen jälkeen?", Mechanic.Aim));
        if (Match("build|building|construct|construction|factories|factory|deploy|towers?"))
            modes.Add(new("Rakentaminen","Ohjeessa käsitellään rakentamista tai rakennuksia.",
                "Valitse rakennuspaikka ja tarkista, mitä sijoittaminen kuluttaa.",
                "Ilmestyykö valittuun paikkaan pysyvä rakenne?", Mechanic.Build));
        if (Match("buy|sell|invest|income|earn|profit|upgrades?|purchase|money|cash|coins?"))
            modes.Add(new("Talous","Ohjeessa on valuuttaan, hankintoihin tai parannuksiin viittaavia sanoja.",
                "Selvitä, mikä kasvattaa varoja ja mihin niitä voi käyttää.",
                "Onko käytössä ostovalintoja vai pelkkä pistelaskuri?", Mechanic.Economy));
        if (Match("grid|tiles?|turn-based|per press|per move|puzzle"))
            modes.Add(new("Siirtosuunnittelu","Ohje viittaa ruudukkoon tai erillisiin siirtoihin.",
                Match("energy|battery|fuel|costs?") ? "Suunnittele reitti ja säästä rajallista resurssia." :
                    "Suunnittele reitti ennen seuraavaa siirtoa.",
                "Muuttuuko tilanne ilman syötettä ja mitä yksittäinen askel maksaa?", Mechanic.Plan));
        if (Match("steer|steering|drive|driving|race|racing|brake|accelerate"))
            modes.Add(new("Liikkeen ohjaus","Ohje viittaa suunnan tai nopeuden säätämiseen.",
                "Ennakoi kulkusuunta ja vältä törmäyksiä.",
                "Jatkuuko liike, kun ohjaus vapautetaan?", Mechanic.Steer));
        if (Match("surviv(?:e|es|al|ing|ed)|stay(?:ing)? alive|avoid|dodge|evade"))
            modes.Add(new("Selviytyminen","Ohjeessa puhutaan väistämisestä tai selviytymisestä.",
                "Säilytä turvallinen reitti ja seuraa vaaroja.",
                "Kasvaako tulos ajan vai ohitettujen esteiden mukaan?", Mechanic.Survive));
        if (Match("collect(?:ed|ing|s)?|gather(?:ed|ing|s)?|harvest(?:ed|ing)?|pick up|mine|dig"))
            modes.Add(new("Kerääminen tai kaivaminen","Ohje viittaa keräämiseen tai maaston muokkaamiseen.",
                "Etsi saavutettavat kohteet ja seuraa niiden vaikutusta.",
                "Mikä muuttuu, kun kohde saavutetaan?", Mechanic.Gather));
        if (modes.Count == 0)
            modes.Add(new("Avoin",visual,"Selvitä, mikä muuttuu pelaajan toimesta.",
                "Vertaa yhtä sallittua toimintoa odottamiseen."));
        return new(samples,Math.Round(last-first,3),Math.Round(rate,4),stable,visual,start,objectives.ToArray(),modes.ToArray());
    }
}
