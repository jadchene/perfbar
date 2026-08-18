using System;
using System.Collections.Generic;

namespace PerfBar.Monitoring
{
    internal interface IMetricProvider : IDisposable
    {
        string Name { get; }

        IEnumerable<string> MetricIds { get; }

        IDictionary<string, double?> Sample();
    }
}

