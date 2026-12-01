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
        Check(!fast.Reached && fast.VideoSeconds >= 10, "Do not stop merely because processed source duration reaches the encoding-time limit.");
        fast.Observe(Progress(0.9), 10);
        Check(fast.Reached, "Fast encoders must also reach the active encoding-time limit.");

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
        Check(!boundary.Reached && boundary.VideoSeconds < 10, "Keep video progress conservative without treating it as a stop condition.");
        boundary.Observe(Progress(301.0 / 3600), 2);
        Check(!boundary.Reached && boundary.VideoSeconds >= 10, "Source progress must not substitute for active encoding time.");
        var shortSource = new MeasurementWindow(180, 300, 30);
        shortSource.Observe(Progress(1), 0);
        Check(!shortSource.Reached, "A shorter source is valid; normal process completion handles its end.");
        try { new MeasurementWindow(0, 3600, 30); throw new Exception("Invalid limit accepted."); }
        catch (ArgumentException) { }
        try { boundary.Observe(Progress(double.NaN), 21); throw new Exception("Invalid progress accepted."); }
        catch (ArgumentException) { }
        Console.WriteLine("Passed: active-only stop, fast/slow encoders, pause/scan/pass exclusion, short sources and invalid-input measurement cases.");
    }
}
