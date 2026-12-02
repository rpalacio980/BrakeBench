# BrakeBench ![Build](https://github.com/sr55/BrakeBench/workflows/Build/badge.svg)
A multi-platform benchmark and analysis tool for HandBrake

Supports:
- Records framerate and file size statistics 
- Multi-run average calculations 
- Ability to setup many different task profiles that can be executed by id.

## Bounded measurement window

This fork optionally stops each benchmark run at the active encoding-time
or total wall-clock limit, or accepts normal source completion, whichever happens first:

```
encoding_elapsed_seconds >= MeasurementSeconds OR wall_seconds >= MeasurementTimeoutSeconds OR normal_source_completion
```

HandBrake itself is unchanged. FPS continues to come from HandBrake's native
`work: average` summary through the existing BrakeBench log parser and CSV
writer. Partial output is expected for an intentionally stopped measurement.

Add these properties to a benchmark task:

```json
{
  "MeasurementSeconds": 180,
  "SourceFrameCount": 18000,
  "SourceFrameRate": 30,
  "MeasurementTimeoutSeconds": 900
}
```

The source must have a known constant frame rate and an exact frame count;
it may be shorter than the encoding-time limit. Include `--json --stop-at frames:18000` in the
custom HandBrake command, using the same full-source frame count as the task.
The frame limit fixes the denominator of native progress; it is not a
fixed short-video cutoff. Processed-video seconds remain diagnostic metadata,
not a stop condition. The source is not looped to fill the encoding-time limit.

Only the final encoding pass contributes. Scanning and pauses are excluded.
BrakeBench sends SIGINT at the active-time limit, waits for all redirected output,
and accepts cancellation only when it requested that stop and HandBrake
reports the expected cancellation code and signal. Normal source completion
with exit code zero and positive native FPS also succeeds before the limit.
The total wall-clock limit also requests SIGINT and accepts the native FPS/CSV,
even when the active-time target has not been reached. The 900-second example
includes startup and scanning; shutdown has a separate 300-second grace period
after either stop request. Missing/zero native FPS, unexpected exits, or failure
to exit within that grace period fail the measurement instead of producing a
successful CSV. A stuck owned child is then forcibly terminated.

Windows measurement runs require a dedicated console, for example through
PowerShell `Start-Process`; do not launch in a shared interactive console.
Per-encode `.log.measurement.json` receipts record active, source and wall durations, stop reason
and child exit code. This mode exits after writing reports without waiting
for a key. Omitting `MeasurementSeconds` preserves upstream behavior.
Measurement protocol 3 identifies active-time-or-source-completion semantics.
Protocol 2 binaries retain their earlier active-or-video-duration behavior;
callers must not relabel an older binary as protocol 3. Protocol 1 is rejected.
Windows x64 execution has been functionally tested; other runtime platforms
and hardware encoders need their own acceptance.

Run the focused measurement checks with:

```
dotnet run --project tests/BrakeBench.Measurement.Tests/BrakeBench.Measurement.Tests.csproj
```


## Usage

* Setup your benchmark profiles in config.json
  * TaskId must be unique. This is what will be used to execute this task at the command line.
  * It is recommended to run the same job multiple times. When this is done, the average results will also be automatically calculated. 

* Place your source files in a folder called "sources" in the same directory as the BrakeBench Executable. 

* Place a copy of HandBrakeCLI into the in the same directory as the BrakeBench Executable. 

* Execute BrakeBench from the command line:
  * On Windows:  BrakeBench <TaskId>
  * On Linux:    ./BrakeBench <TaskId>
  * On macOS     ./BrakeBench <TaskId>
  
  TaskId related to the task id configured in your config file.


## Bug Reports and Feature Requests.

Please use the Issues tab above to report any issues or feature requests. 

## License

BrakeBench is released under the [3-Clause BSD License](https://github.com/sr55/BrakeBench/blob/master/LICENSE) 
