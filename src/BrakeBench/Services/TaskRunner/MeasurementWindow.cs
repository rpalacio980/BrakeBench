namespace BrakeBench.Services.TaskRunner
{
    using System;
    using Newtonsoft.Json.Linq;

    public sealed class MeasurementWindow
    {
        private readonly double minimumSeconds;
        private readonly int sourceFrameCount;
        private readonly double sourceFrameRate;
        private double? previousTimestamp;
        private bool wasEncoding;

        public MeasurementWindow(double minimumSeconds, int sourceFrameCount, double sourceFrameRate)
        {
            if (!double.IsFinite(minimumSeconds) || minimumSeconds <= 0 ||
                sourceFrameCount < 1 || sourceFrameCount > 10000000 ||
                !double.IsFinite(sourceFrameRate) || sourceFrameRate <= 0 ||
                sourceFrameCount / sourceFrameRate <= minimumSeconds)
            {
                throw new ArgumentException("Measurement requires a positive minimum and a longer constant-frame-rate source.");
            }

            this.minimumSeconds = minimumSeconds;
            this.sourceFrameCount = sourceFrameCount;
            this.sourceFrameRate = sourceFrameRate;
        }

        public double EncodingSeconds { get; private set; }

        public double VideoSeconds { get; private set; }

        public bool Reached => Math.Min(this.EncodingSeconds, this.VideoSeconds) >= this.minimumSeconds;

        public void Observe(JObject state, double timestamp)
        {
            if (!double.IsFinite(timestamp) ||
                (this.previousTimestamp.HasValue && timestamp < this.previousTimestamp.Value))
            {
                throw new ArgumentException("Measurement timestamps must be finite and monotonic.");
            }

            string name = (string)state["State"];
            JObject working = state["Working"] as JObject;
            bool encoding = name == "WORKING" && working != null && (int?)working["Pass"] > 0 &&
                (int?)working["Pass"] == (int?)working["PassCount"];
            if (this.wasEncoding && this.previousTimestamp.HasValue)
            {
                this.EncodingSeconds += timestamp - this.previousTimestamp.Value;
            }

            this.wasEncoding = encoding;
            this.previousTimestamp = timestamp;
            if (!encoding)
            {
                return;
            }

            double progress = (double?)working["Progress"] ?? double.NaN;
            if (!double.IsFinite(progress) || progress < 0 || progress > 1)
            {
                throw new ArgumentException("HandBrake reported invalid encoding progress.");
            }

            // --stop-at frames:N makes N the native progress denominator.
            // Subtract one frame to conservatively cover native float rounding.
            double frames = Math.Max(0, Math.Floor(progress * this.sourceFrameCount) - 1);
            this.VideoSeconds = frames / this.sourceFrameRate;
        }
    }
}
