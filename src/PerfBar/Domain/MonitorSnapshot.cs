using System;
using System.Collections.Generic;

namespace PerfBar.Domain
{
    internal sealed class MonitorSnapshot
    {
        private readonly IDictionary<string, double?> values;

        public MonitorSnapshot(DateTime sampledAtUtc, IDictionary<string, double?> values)
        {
            SampledAtUtc = sampledAtUtc;
            this.values = new Dictionary<string, double?>(values, StringComparer.OrdinalIgnoreCase);
        }

        public DateTime SampledAtUtc { get; private set; }

        public double? GetValue(string metricId)
        {
            double? value;
            return values.TryGetValue(metricId, out value) ? value : null;
        }

        public static MonitorSnapshot Empty()
        {
            var empty = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in MetricIds.All)
            {
                empty[id] = null;
            }

            return new MonitorSnapshot(DateTime.UtcNow, empty);
        }
    }
}

