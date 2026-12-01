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
        fast.Observe(Progress(0), 0);
        fast.Observe(Progress(301.0 / 3600), 1);
        Check(fast.Reached && fast.EncodingSeconds < 10, "Stop on video duration without waiting for encoding time.");

        var slow = new MeasurementWindow(10, 3600, 30);
        slow.Observe(Progress(0), 0);
        slow.Observe(Progress(0.005), 10);
        Check(slow.Reached && slow.VideoSeconds < 10, "Stop on encoding time without waiting for video duration.");

        var paused = new MeasurementWindow(10, 3600, 30);
        paused.Observe(Progress(0.01, "SCANNING"), 0);
        paused.Observe(Progress(0.01, pass: 0), 100);
        paused.Observe(Progress(0.01), 200);
        paused.Observe(Progress(0.01, "PAUSED"), 205);
        paused.Observe(Progress(0.01), 305);
        Check(!paused.Reached && paused.EncodingSeconds == 5, "Exclude scanning, preliminary passes and pause time.");
        paused.Observe(Progress(0.015), 310);
        Check(paused.Reached, "Resume must accumulate active encoding time.");

        var boundary = new MeasurementWindow(10, 3600, 30);
        boundary.Observe(Progress(0), 0);
        boundary.Observe(Progress(300.0 / 3600), 1);
        Check(!boundary.Reached, "Do not cross the video limit early due to native float rounding.");
        boundary.Observe(Progress(301.0 / 3600), 2);
        Check(boundary.Reached, "Stop when the conservative video progress reaches the limit.");
        try { new MeasurementWindow(120, 3600, 30); throw new Exception("Short source accepted."); }
        catch (ArgumentException) { }
        try { boundary.Observe(Progress(double.NaN), 21); throw new Exception("Invalid progress accepted."); }
        catch (ArgumentException) { }
        Console.WriteLine("Passed: fast, slow, pause/scan/pass exclusion, rounding and invalid-input measurement cases.");
    }
}
