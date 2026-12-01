using AnimalBehaviors;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Production;

namespace Husbandry.Training;

/// <summary>
/// The animals' jobs (training, hunting, fetching, guarding) as job tasks (docs/husbandry.md "Training"): an idle animal holding one on a finished
/// building of the player's stands on that job's task, so the game knows what it works on and the HUD's Goal line names the job where the engine
/// shows a mod job's name. The jobs' own steps still send it about (<see cref="AnimalWork.Walk"/>); it takes the job's task back when it is idle again.
/// </summary>
public sealed class AnimalJobs : IJobSource
{
    /// <summary>
    /// Whether job <paramref name="k"/> is an animal's job on a finished building of the player's and the animal is up and out of a fight; runs when
    /// the animal stands on it already.
    /// </summary>
    public DecisionCheck CanRun(World world, int slot, int k)
    {
        if (Job(world, slot, k) is not { } job) return DecisionCheck.No(null);

        return OnJob(world, slot, k, job.Type) ? DecisionCheck.Runs : DecisionCheck.Run;
    }

    /// <summary>
    /// Stands the animal on job <paramref name="k"/>'s task.
    /// </summary>
    public void Start(World world, int slot, int k)
    {
        if (Job(world, slot, k) is not { } job) return;

        TaskStart.Start(world, slot, new TaskRequest(CharacterTask.Idle, job.Type, TaskSource.Job) { Site = job.Site, Job = k });
    }

    /// <summary>
    /// The job can no longer run: the animal stands.
    /// </summary>
    public void Stop(World world, int slot, int k)
    {
        var cold = world.Characters.Cold(slot);
        if (cold?.Running is { Source: TaskSource.Job } run && run.Job == k) TaskStart.Stand(world.Characters, slot);
    }

    /// <summary>
    /// Job <paramref name="k"/> of an animal that can work it: up, out of a fight, the job on a finished building of the player's; null otherwise.
    /// </summary>
    static PermaJob? Job(World world, int slot, int k)
    {
        if (world.Characters.Cold(slot) is not { } cold || (uint)k >= (uint)cold.Jobs.Count) return null;
        if (!SquadRegistry.IsAnimal(cold) || Hitches.Down(cold) || cold.InCombat) return null;

        var job = cold.Jobs[k];
        if (job.Site is not { } id || world.Buildings.Find(id) is not { Complete: true } site || site.Owner != world.Player.Faction) return null;

        return job;
    }

    /// <summary>
    /// Whether the animal stands on job <paramref name="k"/>'s task now.
    /// </summary>
    static bool OnJob(World world, int slot, int k, TaskType type) =>
        world.Characters.Cold(slot)?.Running is { Source: TaskSource.Job } run && run.Job == k && run.Row == type
        && run.Runs((CharacterTask)world.Characters.Next[slot].Task);
}
