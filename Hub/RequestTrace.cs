using System.Diagnostics;
using System.Collections.Concurrent;

record TraceHop(string From,string To,string Reason,long Start,long Ms);

sealed class RequestTrace(long accessMs)
{
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly ConcurrentQueue<TraceHop> hops = new();
    public long Now => clock.ElapsedMilliseconds + accessMs;
    public void Add(string to, string reason, long started) =>
        hops.Enqueue(new("Hub",to,reason,started,Now-started));

    public TraceHop[] Snapshot() => [
        new("Browser","Hub","Submit question",0,0),
        new("Hub","People","Verify identity, topic grants and administrator access",0,accessMs),
        .. hops.OrderBy(h => h.Start)
    ];
}
