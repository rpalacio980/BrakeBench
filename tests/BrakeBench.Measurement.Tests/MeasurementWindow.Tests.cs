using System;
using BrakeBench.Services.TaskRunner;
using Newtonsoft.Json.Linq;

static class Tests
{
    static JObject Progress(double fraction, string state = "WORKING", int pass = 1) =>
        JObject.FromObject(new { State = state, Working = new { Progress = fraction, Pass = pass, PassCount = 1 } });

    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Main()
    {
        var fast = new MeasurementWindow(10, 3600, 30);
        fast.Observe(Progress(0.5), 1);
        fast.Observe(Progress(0.8), 10);
        Check(!fast.Reached, "Fast encoder must not stop on video duration alone.");
        fast.Observe(Progress(0.9), 11);
        Check(fast.Reached, "Fast encoder must stop once elapsed encoding also reaches minimum.");

        var slow = new MeasurementWindow(10, 3600, 30);
        slow.Observe(Progress(0), 0);
        slow.Observe(Progress(0.05), 100);
        Check(!slow.Reached, "Slow encoder must not stop on elapsed time alone.");
        slow.Observe(Progress(301.0 / 3600), 101);
        Check(slow.Reached, "Slow encoder must stop once processed video also reaches minimum.");

        var paused = new MeasurementWindow(10, 3600, 30);
        paused.Observe(Progress(0.5, "SCANNING"), 0);
        paused.Observe(Progress(0.5, pass: 0), 100);
        paused.Observe(Progress(0.5), 200);
        paused.Observe(Progress(0.5, "PAUSED"), 205);
        paused.Observe(Progress(0.5), 305);
        Check(!paused.Reached && paused.EncodingSeconds == 5, "Exclude scanning, preliminary passes and pause time.");
        paused.Observe(Progress(0.6), 310);
        Check(paused.Reached, "Resume must accumulate active encoding time.");

        var boundary = new MeasurementWindow(10, 3600, 30);
        boundary.Observe(Progress(0), 0);
        boundary.Observe(Progress(300.0 / 3600), 20);
        Check(!boundary.Reached, "Do not cross video minimum early due to native float rounding.");
        try { new MeasurementWindow(120, 3600, 30); throw new Exception("Short source accepted."); }
        catch (ArgumentException) { }
        try { boundary.Observe(Progress(double.NaN), 21); throw new Exception("Invalid progress accepted."); }
        catch (ArgumentException) { }
        Console.WriteLine("Passed: fast, slow, pause/scan/pass exclusion, rounding and invalid-input measurement cases.");
    }
}
