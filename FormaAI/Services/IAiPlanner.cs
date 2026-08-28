using FormaAI.Models;

namespace FormaAI.Services;

public interface IAiPlanner
{
    Task<PlanningResult> PlanAsync(string prompt, SceneDocument scene, CancellationToken cancellationToken);
}
