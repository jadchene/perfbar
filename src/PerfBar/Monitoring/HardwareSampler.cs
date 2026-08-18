using System;
using System.Collections.Generic;
using System.Threading;
using PerfBar.Domain;
using PerfBar.Infrastructure;

namespace PerfBar.Monitoring
{
    internal sealed class HardwareSampler : IDisposable
    {
        private readonly object syncRoot = new object();
        private readonly IList<IMetricProvider> providers;
        private readonly AppLogger logger;
        private readonly IDictionary<string, bool> providerAvailability =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private Timer timer;
        private MonitorSnapshot currentSnapshot = MonitorSnapshot.Empty();
        private int sampling;
        private bool disposed;

        public HardwareSampler(IEnumerable<IMetricProvider> providers, AppLogger logger)
        {
            this.providers = new List<IMetricProvider>(providers);
            this.logger = logger;
        }

        public event EventHandler SnapshotUpdated;

        public MonitorSnapshot CurrentSnapshot
        {
            get { return Interlocked.CompareExchange(ref currentSnapshot, null, null); }
        }

        public void Start(int refreshMilliseconds)
        {
            lock (syncRoot)
            {
                ThrowIfDisposed();
                int interval = Math.Max(500, refreshMilliseconds);
                if (timer == null)
                {
                    timer = new Timer(SampleOnTimer, null, 0, interval);
                }
                else
                {
                    timer.Change(0, interval);
                }
            }
        }

        public void ChangeInterval(int refreshMilliseconds)
        {
            Start(refreshMilliseconds);
        }

        public void Dispose()
        {
            lock (syncRoot)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                if (timer != null)
                {
                    timer.Dispose();
                    timer = null;
                }
            }

            SpinWait.SpinUntil(() => Volatile.Read(ref sampling) == 0, 3000);
            foreach (IMetricProvider provider in providers)
            {
                try
                {
                    provider.Dispose();
                }
                catch (Exception ex)
                {
                    logger.Warn(provider.Name + " 释放失败。", ex);
                }
            }
        }

        private void SampleOnTimer(object state)
        {
            if (disposed || Interlocked.CompareExchange(ref sampling, 1, 0) != 0)
            {
                return;
            }

            try
            {
                var values = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase);
                foreach (string metricId in Domain.MetricIds.All)
                {
                    values[metricId] = null;
                }

                foreach (IMetricProvider provider in providers)
                {
                    try
                    {
                        IDictionary<string, double?> sampled = provider.Sample();
                        foreach (KeyValuePair<string, double?> pair in sampled)
                        {
                            double? normalized = Normalize(pair.Value);
                            if (normalized.HasValue || !values[pair.Key].HasValue)
                            {
                                values[pair.Key] = normalized;
                            }
                        }

                        SetProviderAvailability(provider.Name, true, null);
                    }
                    catch (Exception ex)
                    {
                        foreach (string metricId in provider.MetricIds)
                        {
                            values[metricId] = null;
                        }

                        SetProviderAvailability(provider.Name, false, ex);
                    }
                }

                Interlocked.Exchange(ref currentSnapshot, new MonitorSnapshot(DateTime.UtcNow, values));
                EventHandler handler = SnapshotUpdated;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
            finally
            {
                Volatile.Write(ref sampling, 0);
            }
        }

        private void SetProviderAvailability(string name, bool available, Exception exception)
        {
            bool previous;
            if (providerAvailability.TryGetValue(name, out previous) && previous == available)
            {
                return;
            }

            providerAvailability[name] = available;
            if (!available)
            {
                logger.Warn(name + " 采集器已不可用。", exception);
            }
            else if (providerAvailability.ContainsKey(name))
            {
                logger.Info(name + " 采集器可用。");
            }
        }

        private static double? Normalize(double? value)
        {
            if (!value.HasValue || double.IsNaN(value.Value) ||
                double.IsInfinity(value.Value) || value.Value < 0)
            {
                return null;
            }

            return value;
        }

        private void ThrowIfDisposed()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(GetType().FullName);
            }
        }
    }
}
