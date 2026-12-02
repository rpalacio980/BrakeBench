namespace BrakeBench.Services.TaskRunner
{
    using System;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using BrakeBench.Services.Config.Model;
    using BrakeBench.Services.LogService;
    using Newtonsoft.Json;
    using Newtonsoft.Json.Linq;

    internal static class MeasurementProcess
    {
        public static async Task<StringBuilder> Run(string arguments, TaskItem task, string logPath)
        {
            if (task.MeasurementTimeoutSeconds < 1)
            {
                throw new ArgumentException("MeasurementTimeoutSeconds must be positive.");
            }

            var window = new MeasurementWindow(
                task.MeasurementSeconds, task.SourceFrameCount, task.SourceFrameRate);
            var log = new StringBuilder();
            var progressJson = new StringBuilder();
            var sync = new object();
            var fault = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
            var stopping = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var clock = Stopwatch.StartNew();
            int stopRequested = 0;
            bool collecting = false;
            bool started = false;
            int? exitCode = null;
            string stopReason = "Failed";
            bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            if (windows)
            {
                uint[] members = new uint[16];
                if (GetConsoleProcessList(members, (uint)members.Length) != 1)
                {
                    throw new InvalidOperationException(
                        "Launch measurement-enabled BrakeBench in its own console (PowerShell Start-Process).");
                }
            }

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "HandBrakeCLI",
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = false
                }
            };
            ConsoleCancelEventHandler handler = (sender, args) =>
            {
                args.Cancel = Volatile.Read(ref stopRequested) != 0;
            };
            if (windows)
            {
                Console.CancelKeyPress += handler;
            }

            void RequestStop(int reason)
            {
                if (Interlocked.CompareExchange(ref stopRequested, reason, 0) != 0)
                {
                    return;
                }

                if (windows)
                {
                    if (!GenerateConsoleCtrlEvent(0, 0) && !process.HasExited)
                    {
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    }
                }
                else if (Kill(process.Id, 2) != 0 && !process.HasExited)
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                stopping.TrySetResult(true);
            }

            process.ErrorDataReceived += (sender, args) =>
            {
                if (args.Data != null)
                {
                    lock (sync)
                    {
                        log.AppendLine(args.Data);
                    }
                }
            };
            process.OutputDataReceived += (sender, args) =>
            {
                if (args.Data == null || fault.Task.IsCompleted)
                {
                    return;
                }

                try
                {
                    string line = args.Data;
                    if (line.StartsWith("Progress: ", StringComparison.Ordinal))
                    {
                        progressJson.Clear();
                        collecting = true;
                        line = line.Substring("Progress: ".Length);
                    }

                    if (!collecting)
                    {
                        return;
                    }

                    progressJson.AppendLine(line);
                    if (line != "}")
                    {
                        return;
                    }

                    collecting = false;
                    lock (sync)
                    {
                        window.Observe(JObject.Parse(progressJson.ToString()), clock.Elapsed.TotalSeconds);
                        if (window.Reached)
                        {
                            RequestStop(1);
                        }
                    }
                }
                catch (Exception error) when (error is JsonException ||
                    error is ArgumentException || error is InvalidOperationException ||
                    error is Win32Exception)
                {
                    fault.TrySetResult(error);
                }
            };

            try
            {
                process.Start();
                started = true;
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                Task exited = process.WaitForExitAsync();
                Task winner = await Task.WhenAny(exited, fault.Task, stopping.Task,
                    Task.Delay(TimeSpan.FromSeconds(task.MeasurementTimeoutSeconds)));
                if (winner == fault.Task)
                {
                    throw new InvalidOperationException("HandBrake measurement observation failed.", await fault.Task);
                }

                if (winner != exited && winner != stopping.Task)
                {
                    RequestStop(2);
                }

                if (winner != exited)
                {
                    Task shutdown = await Task.WhenAny(exited, fault.Task, Task.Delay(TimeSpan.FromMinutes(5)));
                    if (shutdown == fault.Task)
                    {
                        throw new InvalidOperationException("HandBrake measurement observation failed.", await fault.Task);
                    }
                    if (shutdown != exited)
                    {
                        stopReason = "GracefulStopTimeout";
                        throw new TimeoutException("HandBrake did not exit within 300 seconds of the measurement stop request.");
                    }
                }

                await exited;
                exitCode = process.ExitCode;
                if (fault.Task.IsCompleted)
                {
                    throw new InvalidOperationException("HandBrake measurement observation failed.", await fault.Task);
                }

                string text = log.ToString();
                bool canceledByMeasurement = Volatile.Read(ref stopRequested) != 0 && exitCode == 1 &&
                    text.Contains("Signal 2 received", StringComparison.Ordinal);
                if (exitCode != 0 && !canceledByMeasurement)
                {
                    throw new InvalidOperationException($"Unexpected HandBrake exit code {exitCode}.");
                }

                decimal? fps = new LogService().ProcessLog(log).FPS;
                if (!fps.HasValue || fps.Value <= 0)
                {
                    throw new InvalidOperationException("HandBrake did not report positive native average FPS.");
                }

                stopReason = Volatile.Read(ref stopRequested) == 2 ? "WallClockLimitReached" :
                    canceledByMeasurement ? "ActiveEncodingLimitReached" : "SourceCompleted";
                return log;
            }
            finally
            {
                if (started && !process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
                if (started)
                {
                    exitCode = process.ExitCode;
                }

                if (windows)
                {
                    Console.CancelKeyPress -= handler;
                }

                File.WriteAllText(logPath, log.ToString());
                File.WriteAllText(logPath + ".measurement.json", JsonConvert.SerializeObject(new
                {
                    MeasurementProtocolVersion = 3,
                    MeasurementSeconds = task.MeasurementSeconds,
                    window.EncodingSeconds,
                    window.VideoSeconds,
                    WallSeconds = clock.Elapsed.TotalSeconds,
                    StopReason = stopReason,
                    ExitCode = exitCode
                }, Formatting.Indented));
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetConsoleProcessList([Out] uint[] processList, uint processCount);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GenerateConsoleCtrlEvent(uint controlEvent, uint processGroup);

        [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
        private static extern int Kill(int processId, int signal);
    }
}
