using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using PerfBar.Domain;

namespace PerfBar.Monitoring
{
    internal sealed class NetworkAdapterInfo
    {
        public Guid Id { get; set; }

        public uint InterfaceIndex { get; set; }

        public string Name { get; set; }

        public string Description { get; set; }

        public bool IsWireless { get; set; }

        public override string ToString()
        {
            return (IsWireless ? "WLAN · " : "以太网 · ") + Description;
        }
    }

    internal sealed class NetworkProvider : IMetricProvider
    {
        private const uint ErrorSuccess = 0;
        private const uint IfTypeEthernet = 6;
        private const uint IfTypeWireless = 71;
        private const uint IfOperStatusUp = 1;
        private const byte HardwareInterfaceFlag = 0x01;
        private readonly object syncRoot = new object();
        private string configuredAdapter;
        private Guid baselineAdapter;
        private ulong baselineInOctets;
        private ulong baselineOutOctets;
        private long baselineTimestamp;
        private bool hasBaseline;

        public NetworkProvider(string configuredAdapter)
        {
            this.configuredAdapter = string.IsNullOrWhiteSpace(configuredAdapter)
                ? "auto"
                : configuredAdapter;
        }

        public string Name
        {
            get { return "Network"; }
        }

        public IEnumerable<string> MetricIds
        {
            get { return new[] { Domain.MetricIds.NetworkDownload, Domain.MetricIds.NetworkUpload }; }
        }

        public void ChangeAdapter(string value)
        {
            lock (syncRoot)
            {
                configuredAdapter = string.IsNullOrWhiteSpace(value) ? "auto" : value;
                ResetBaseline();
            }
        }

        public IList<NetworkAdapterInfo> GetAdapters()
        {
            lock (syncRoot)
            {
                return ReadRows()
                    .Where(IsPhysicalCandidate)
                    .Select(row => new NetworkAdapterInfo
                    {
                        Id = row.InterfaceGuid,
                        InterfaceIndex = row.InterfaceIndex,
                        Name = Clean(row.Alias),
                        Description = Clean(row.Description),
                        IsWireless = row.Type == IfTypeWireless
                    })
                    .OrderBy(adapter => adapter.IsWireless)
                    .ThenBy(adapter => adapter.Description, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }
        }

        public IDictionary<string, double?> Sample()
        {
            lock (syncRoot)
            {
                List<MibIfRow2> candidates = ReadRows().Where(IsPhysicalCandidate).ToList();
                MibIfRow2? selected = SelectAdapter(candidates);
                if (!selected.HasValue)
                {
                    ResetBaseline();
                    return Unavailable();
                }

                MibIfRow2 row = selected.Value;
                long now = Stopwatch.GetTimestamp();
                if (!hasBaseline || row.InterfaceGuid != baselineAdapter ||
                    row.InOctets < baselineInOctets || row.OutOctets < baselineOutOctets)
                {
                    SetBaseline(row, now);
                    return Unavailable();
                }

                double elapsed = (now - baselineTimestamp) / (double)Stopwatch.Frequency;
                if (elapsed <= 0)
                {
                    SetBaseline(row, now);
                    return Unavailable();
                }

                double download = (row.InOctets - baselineInOctets) / elapsed;
                double upload = (row.OutOctets - baselineOutOctets) / elapsed;
                SetBaseline(row, now);
                return new Dictionary<string, double?>
                {
                    { Domain.MetricIds.NetworkDownload, download },
                    { Domain.MetricIds.NetworkUpload, upload }
                };
            }
        }

        public void Dispose()
        {
        }

        private MibIfRow2? SelectAdapter(IList<MibIfRow2> candidates)
        {
            Guid configuredGuid;
            if (!string.Equals(configuredAdapter, "auto", StringComparison.OrdinalIgnoreCase) &&
                Guid.TryParse(configuredAdapter, out configuredGuid))
            {
                return candidates
                    .Where(row => row.InterfaceGuid == configuredGuid)
                    .Cast<MibIfRow2?>()
                    .FirstOrDefault();
            }

            uint bestIndex;
            if (TryGetBestIpv4Interface(out bestIndex) &&
                candidates.Any(row => row.InterfaceIndex == bestIndex))
            {
                return candidates
                    .Where(row => row.InterfaceIndex == bestIndex)
                    .Cast<MibIfRow2?>()
                    .FirstOrDefault();
            }

            if (TryGetPhysicalDefaultRoute(candidates, out bestIndex))
            {
                return candidates
                    .Where(row => row.InterfaceIndex == bestIndex)
                    .Cast<MibIfRow2?>()
                    .FirstOrDefault();
            }

            return null;
        }

        private static bool TryGetPhysicalDefaultRoute(IList<MibIfRow2> candidates, out uint interfaceIndex)
        {
            interfaceIndex = 0;
            var candidateIndexes = new HashSet<uint>(candidates.Select(row => row.InterfaceIndex));
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT InterfaceIndex, Metric1 FROM Win32_IP4RouteTable " +
                    "WHERE Destination='0.0.0.0' AND Mask='0.0.0.0'"))
                using (ManagementObjectCollection routes = searcher.Get())
                {
                    long bestMetric = long.MaxValue;
                    foreach (ManagementObject route in routes)
                    {
                        uint currentIndex = Convert.ToUInt32(route["InterfaceIndex"]);
                        if (!candidateIndexes.Contains(currentIndex))
                        {
                            continue;
                        }

                        long metric = route["Metric1"] == null
                            ? long.MaxValue - 1
                            : Convert.ToInt64(route["Metric1"]);
                        if (metric >= 0 && metric < bestMetric)
                        {
                            bestMetric = metric;
                            interfaceIndex = currentIndex;
                        }
                    }

                    return interfaceIndex != 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool TryGetBestIpv4Interface(out uint interfaceIndex)
        {
            var address = new SockaddrIn
            {
                Family = 2,
                Port = 0,
                Address = BitConverter.ToUInt32(IPAddress.Parse("8.8.8.8").GetAddressBytes(), 0),
                Zero = new byte[8]
            };
            IntPtr buffer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(SockaddrIn)));
            try
            {
                Marshal.StructureToPtr(address, buffer, false);
                return GetBestInterfaceEx(buffer, out interfaceIndex) == ErrorSuccess;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static List<MibIfRow2> ReadRows()
        {
            IntPtr table;
            uint status = GetIfTable2(out table);
            if (status != ErrorSuccess)
            {
                throw new InvalidOperationException("GetIfTable2 失败：0x" + status.ToString("X8"));
            }

            try
            {
                int count = Marshal.ReadInt32(table);
                int rowSize = Marshal.SizeOf(typeof(MibIfRow2));
                int firstRowOffset = 8;
                var rows = new List<MibIfRow2>(Math.Max(0, count));
                for (int index = 0; index < count; index++)
                {
                    IntPtr rowPointer = IntPtr.Add(table, firstRowOffset + index * rowSize);
                    rows.Add((MibIfRow2)Marshal.PtrToStructure(rowPointer, typeof(MibIfRow2)));
                }

                return rows;
            }
            finally
            {
                FreeMibTable(table);
            }
        }

        private static bool IsPhysicalCandidate(MibIfRow2 row)
        {
            if (row.OperStatus != IfOperStatusUp ||
                (row.Type != IfTypeEthernet && row.Type != IfTypeWireless) ||
                (row.InterfaceAndOperStatusFlags & HardwareInterfaceFlag) == 0)
            {
                return false;
            }

            if (row.PhysicalAddressLength == 0 || row.PermanentPhysicalAddress == null ||
                row.PermanentPhysicalAddress.All(value => value == 0))
            {
                return false;
            }

            string description = (Clean(row.Alias) + " " + Clean(row.Description)).ToLowerInvariant();
            string[] excluded =
            {
                "virtual", "hyper-v", "vmware", "virtualbox", "wsl", "vpn", "tunnel",
                "tap-", "bluetooth", "container", "loopback", "虚拟", "蓝牙"
            };
            return !excluded.Any(value => description.Contains(value));
        }

        private void SetBaseline(MibIfRow2 row, long timestamp)
        {
            baselineAdapter = row.InterfaceGuid;
            baselineInOctets = row.InOctets;
            baselineOutOctets = row.OutOctets;
            baselineTimestamp = timestamp;
            hasBaseline = true;
        }

        private void ResetBaseline()
        {
            hasBaseline = false;
            baselineAdapter = Guid.Empty;
            baselineInOctets = 0;
            baselineOutOctets = 0;
            baselineTimestamp = 0;
        }

        private static IDictionary<string, double?> Unavailable()
        {
            return new Dictionary<string, double?>
            {
                { Domain.MetricIds.NetworkDownload, null },
                { Domain.MetricIds.NetworkUpload, null }
            };
        }

        private static string Clean(string value)
        {
            return (value ?? string.Empty).TrimEnd('\0').Trim();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SockaddrIn
        {
            public short Family;
            public ushort Port;
            public uint Address;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public byte[] Zero;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MibIfRow2
        {
            public ulong InterfaceLuid;
            public uint InterfaceIndex;
            public Guid InterfaceGuid;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)]
            public string Alias;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)]
            public string Description;

            public uint PhysicalAddressLength;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] PhysicalAddress;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] PermanentPhysicalAddress;

            public uint Mtu;
            public uint Type;
            public uint TunnelType;
            public uint MediaType;
            public uint PhysicalMediumType;
            public uint AccessType;
            public uint DirectionType;
            public byte InterfaceAndOperStatusFlags;
            public uint OperStatus;
            public uint AdminStatus;
            public uint MediaConnectState;
            public Guid NetworkGuid;
            public uint ConnectionType;
            public ulong TransmitLinkSpeed;
            public ulong ReceiveLinkSpeed;
            public ulong InOctets;
            public ulong InUcastPkts;
            public ulong InNUcastPkts;
            public ulong InDiscards;
            public ulong InErrors;
            public ulong InUnknownProtos;
            public ulong InUcastOctets;
            public ulong InMulticastOctets;
            public ulong InBroadcastOctets;
            public ulong OutOctets;
            public ulong OutUcastPkts;
            public ulong OutNUcastPkts;
            public ulong OutDiscards;
            public ulong OutErrors;
            public ulong OutUcastOctets;
            public ulong OutMulticastOctets;
            public ulong OutBroadcastOctets;
            public ulong OutQLen;
        }

        [DllImport("iphlpapi.dll")]
        private static extern uint GetIfTable2(out IntPtr table);

        [DllImport("iphlpapi.dll")]
        private static extern void FreeMibTable(IntPtr memory);

        [DllImport("iphlpapi.dll")]
        private static extern uint GetBestInterfaceEx(IntPtr destinationAddress, out uint bestInterfaceIndex);
    }
}
