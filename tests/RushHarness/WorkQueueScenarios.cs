using Orbit.Systems;

static class WorkQueueScenarios
{
    sealed class Work(Action run) : IObjectiveWork { public void ResumeObjectiveWork() => run(); }
    public static void Run(Action<bool,string> check)
    {
        var q = new ObjectiveWorkQueue();
        var order = new List<int>();
        var owners = Enumerable.Range(0, 6).Select(i => new Work(() => order.Add(i))).ToArray();
        check(q.TryTake(owners[0], 1), "first calculation gets current frame");
        for (int i=1; i<6; i++) {
            check(!q.TryTake(owners[i], 1), "other squads queued");
            q.TryTake(owners[i], 1);
        }
        q.Cancel(owners[3]);
        // A squad updating first on every frame must not overtake existing requests.
        for (int f=2; f<=7; f++) { q.TryTake(owners[0], f); q.Pump(f); q.Pump(f); }
        check(order.SequenceEqual(new[]{1,2,4,5,0}), "FIFO, no duplicates, cancellation and one resume per frame");
        var deferred=q.TryTake(owners[5], 8);
        check(deferred, "empty queue permits ordinary immediate work");
        bool resumed=false;
        Work work=null;
        work=new Work(()=>{resumed=q.TryTake(work,9);});
        check(!q.TryTake(work,8), "work waits for next frame");
        q.Pump(9);
        check(resumed, "resumed plan can acquire its granted slot");
    }
}
