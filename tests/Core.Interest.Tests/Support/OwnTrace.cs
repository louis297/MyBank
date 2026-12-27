using System.Collections.Concurrent;
using System.Diagnostics;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>What a test traces. Other tests run beside it, so it keeps the activities of its own trace alone.</summary>
internal static class OwnTrace
{
    /// <summary>
    /// Everything that the activities of some work hold, each as a text: their names, their tags and the names of their events. Work that sends requests to a program
    /// also ends the program, so that every activity of it has stopped.
    /// </summary>
    public static async Task<IReadOnlyList<string>> Of(Func<Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        using var source = new ActivitySource($"Test {Guid.NewGuid()}");
        var stopped = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true, Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded, ActivityStopped = stopped.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        ActivityTraceId trace;
        using (var own = source.StartActivity("The work of the test"))
        {
            trace = own!.TraceId;
            await work();
        }

        return
        [
            .. stopped.Where(activity => activity.TraceId == trace)
                .SelectMany(activity => activity.TagObjects.Select(tag => $"{tag.Key}={tag.Value}").Concat(activity.Events.Select(its => its.Name)).Append(activity.DisplayName)),
        ];
    }
}
