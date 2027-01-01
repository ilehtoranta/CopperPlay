namespace CopperPlay.Survey;

// Transport-neutral contract. An advisor may rank only the supplied options.
// Keep simulator access, budgets, credentials and execution in the host.
public sealed record SurveyOption(int Number, int Checkpoint, string Key, string Kind, string Move,
    int X, int Y, int Cell, int Component, int Inventory, int Visits, int[] Neighbors,
    int Attempts, int Stagnant, bool Saturated, bool Visited, double Score);
public sealed record SurveyCategory(string Kind, int Available, int Saturated, int Unvisited);
public sealed record SurveyConnection(int From, int To, int Source, int Destination, string Input,
    int Observations, bool ReverseObserved, bool InventoryChanged);
public sealed record SurveyBrief(string Scope, string Revision, int Observations, int Cells,
    int Links, int Components, int SaturatedCells, int PersistentSlotChanges, int PairedTrials,
    int InventoryGains, SurveyCategory[] Categories, SurveyOption[] Options, SurveyConnection[] Connections);
public sealed record SurveyDecision(string Scope, string Revision, int[] Ranking);

public interface ISurveyAdvisor
{
    Task<SurveyDecision> RankAsync(SurveyBrief brief, CancellationToken cancellationToken);
}
