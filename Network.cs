using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NetTrawler {
    public sealed class AddressRange {
        public uint First, Last;
        public int Count { get { return checked((int)((ulong)Last - First + 1)); } }
        public static uint Number(string text) {
            IPAddress ip;
            // IPAddress.TryParse also accepts abbreviated and integer IPv4 forms.
            var parts = text.Trim().Split('.');
            byte part;
            if (parts.Length != 4 || parts.Any(p => p.Length == 0 || !byte.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out part)) ||
                !IPAddress.TryParse(text.Trim(), out ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                throw new FormatException("Ange en IPv4-adress, exempelvis 192.168.1.1.");
            var b = ip.GetAddressBytes();
            return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }
        public static string Address(uint n) { return new IPAddress(new byte[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n }).ToString(); }
        public static AddressRange Parse(string input) {
            uint first, last;
            input = input.Trim();
            if (input.Contains("/")) {
                var p = input.Split('/'); int prefix;
                if (p.Length != 2 || !int.TryParse(p[1], out prefix) || prefix < 0 || prefix > 32) throw new FormatException("Nätmasken måste vara /0 till /32.");
                uint ip = Number(p[0]); uint mask = prefix == 0 ? 0 : uint.MaxValue << (32 - prefix);
                first = ip & mask; last = first | ~mask;
                if (prefix < 31) { first++; last--; }
            } else if (input.Contains("-")) {
                var p = input.Split('-');
                if (p.Length != 2) throw new FormatException("Ange start-IP - slut-IP.");
                first = Number(p[0]); last = Number(p[1]);
            } else first = last = Number(input);
            if (last < first) throw new FormatException("Slutadressen måste komma efter startadressen.");
            if ((ulong)last - first + 1 > 4096) throw new FormatException("Välj högst 4 096 adresser per skanning, exempelvis ett /24-nät.");
            // The tool scans individual unicast hosts, never multicast/broadcast targets.
            if (first == 0 || last == uint.MaxValue || (first >> 24) >= 224 || (last >> 24) >= 224)
                throw new FormatException("Välj vanliga unicast-adresser (inte multicast eller begränsad broadcast).");
            return new AddressRange { First = first, Last = last };
        }
    }
    public sealed class AdapterInfo {
        public string Name, Address, Cidr, Mac, Gateway;
        public override string ToString() { return Name + "  ·  " + Address; }
        public static List<AdapterInfo> Read() {
            var result = new List<AdapterInfo>();
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces()) {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var properties = adapter.GetIPProperties();
                string gateway = properties.GatewayAddresses.Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork).Select(g => g.Address.ToString()).FirstOrDefault() ?? "";
                foreach (var unicast in properties.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork)) {
                    int prefix = 0;
                    foreach (byte b in unicast.IPv4Mask.GetAddressBytes()) for (int bit = 7; bit >= 0; bit--) if ((b & (1 << bit)) != 0) prefix++;
                    result.Add(new AdapterInfo { Name = adapter.Name, Address = unicast.Address.ToString(), Cidr = unicast.Address + "/" + prefix, Mac = FormatMac(adapter.GetPhysicalAddress().GetAddressBytes()), Gateway = gateway });
                }
            }
            return result.OrderByDescending(a => a.Gateway.Length > 0).ToList();
        }
        internal static string FormatMac(byte[] bytes) { return bytes.Length == 0 ? "" : string.Join(":", bytes.Select(b => b.ToString("X2")).ToArray()); }
    }
    public static class ArpCache {
        [DllImport("iphlpapi.dll")] static extern int GetIpNetTable(IntPtr table, ref int size, bool order);
        public static Dictionary<string, string> Read() {
            var result = new Dictionary<string, string>(); int size = 0;
            int code = GetIpNetTable(IntPtr.Zero, ref size, false);
            if (code != 122 || size < 4) return result;
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try {
                if (GetIpNetTable(buffer, ref size, false) != 0) return result;
                int count = Marshal.ReadInt32(buffer);
                // MIB_IPNETROW: index, physical length, physical[8], IPv4, type (24 bytes).
                if (count < 0 || count > (size - 4) / 24) return result;
                for (int i = 0; i < count; i++) {
                    IntPtr row = IntPtr.Add(buffer, 4 + i * 24);
                    int length = Marshal.ReadInt32(row, 4), type = Marshal.ReadInt32(row, 20);
                    if (length != 6 || (type != 3 && type != 4)) continue;
                    byte[] mac = new byte[6], address = new byte[4];
                    Marshal.Copy(IntPtr.Add(row, 8), mac, 0, 6); Marshal.Copy(IntPtr.Add(row, 16), address, 0, 4);
                    if (mac.All(b => b == 0) || mac.All(b => b == 255)) continue;
                    result[new IPAddress(address).ToString()] = AdapterInfo.FormatMac(mac);
                }
            } finally { Marshal.FreeHGlobal(buffer); }
            return result;
        }
    }
    public sealed class HostResult {
        public uint Number;
        public string Address, Hostname = "", Mac = "", Role = "", Evidence = "";
        public bool Responded;
        public long? PingMs;
        public List<int> Ports = new List<int>();
        public string Status { get { return Responded ? "Svarar" : Mac.Length > 0 ? "ARP (ej bekräftad)" : "Inget svar"; } }
        public string Services { get { return string.Join(", ", Ports.Select(p => p + "/tcp " + PortCatalog.Label(p)).ToArray()); } }
    }
    public static class PortCatalog {
        public const string Standard = "21,22,23,25,53,80,110,135,139,143,443,445,465,554,587,631,993,995,1433,1883,2049,3306,3389,5432,5900,8000,8080,8443,8883,9100";
        static readonly Dictionary<int, string> Names = new Dictionary<int, string> {
            {21,"FTP"},{22,"SSH"},{23,"Telnet"},{25,"SMTP"},{53,"DNS"},{80,"HTTP"},{110,"POP3"},{135,"RPC"},{139,"NetBIOS"},{143,"IMAP"},{443,"HTTPS"},{445,"SMB"},
            {465,"SMTPS"},{554,"RTSP"},{587,"SMTP submission"},{631,"IPP"},{993,"IMAPS"},{995,"POP3S"},{1433,"SQL Server"},{1883,"MQTT"},{2049,"NFS"},{3306,"MySQL"},
            {3389,"RDP"},{5432,"PostgreSQL"},{5900,"VNC"},{8000,"HTTP-alt"},{8080,"HTTP-alt"},{8443,"HTTPS-alt"},{8883,"MQTTS"},{9100,"JetDirect"}
        };
        public static string Label(int port) { string name; return Names.TryGetValue(port, out name) ? name : "Okänd tjänst"; }
        public static int[] Parse(string input) {
            var ports = new SortedSet<int>();
            foreach (var part in input.Split(',')) {
                var bounds = part.Trim().Split('-'); int first, last;
                if (bounds.Length > 2 || !int.TryParse(bounds[0], out first)) throw new FormatException("Ange TCP-portar som 22,80,443 eller 8000-8010.");
                last = first;
                if (bounds.Length == 2 && !int.TryParse(bounds[1], out last)) throw new FormatException("Ogiltigt portintervall.");
                if (first < 1 || last > 65535 || last < first) throw new FormatException("Portar måste ligga mellan 1 och 65535.");
                if (last - first + 1 > 256) throw new FormatException("Välj högst 256 portar per skanning.");
                for (int p = first; p <= last; p++) ports.Add(p);
                if (ports.Count > 256) throw new FormatException("Välj högst 256 portar per skanning.");
            }
            return ports.ToArray();
        }
    }
    public static class Scanner {
        static void Observe(Task task) {
            task.ContinueWith(t => { var ignored = t.Exception; }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
        public sealed class PortResult { public int Port; public bool Open, Refused; }
        public static async Task<PortResult> Probe(string address, int port, int timeout, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            var result = new PortResult { Port = port };
            using (var client = new TcpClient(AddressFamily.InterNetwork))
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                var connect = client.ConnectAsync(address, port);
                Observe(connect);
                try {
                    var completed = await Task.WhenAny(connect, Task.Delay(timeout, timer.Token)).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (completed == connect) { timer.Cancel(); await connect.ConfigureAwait(false); result.Open = true; }
                } catch (SocketException e) { result.Refused = e.SocketErrorCode == SocketError.ConnectionRefused; }
            }
            return result;
        }
        static async Task PingHost(HostResult host, int timeout, CancellationToken token) {
            using (var ping = new Ping())
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                try {
                    var request = ping.SendPingAsync(host.Address, timeout);
                    Observe(request);
                    if (await Task.WhenAny(request, Task.Delay(timeout + 100, timer.Token)).ConfigureAwait(false) == request) {
                        timer.Cancel(); var reply = await request.ConfigureAwait(false);
                        if (reply.Status == IPStatus.Success) { host.Responded = true; host.PingMs = reply.RoundtripTime; host.Evidence = "ICMP"; }
                    }
                } catch (PingException) { }
                token.ThrowIfCancellationRequested();
            }
        }
        public static async Task<HostResult> ScanHost(string address, int[] ports, int timeout, bool resolve, IList<AdapterInfo> adapters, CancellationToken token) {
            var host = new HostResult { Address = address, Number = AddressRange.Number(address) };
            await PingHost(host, timeout, token).ConfigureAwait(false);
            for (int i = 0; i < ports.Length; i += 4) {
                token.ThrowIfCancellationRequested();
                var batch = await Task.WhenAll(ports.Skip(i).Take(4).Select(p => Probe(address, p, timeout, token))).ConfigureAwait(false);
                foreach (var p in batch) {
                    if (p.Open) host.Ports.Add(p.Port);
                    if (p.Open || p.Refused) { host.Responded = true; if (host.Evidence.Length == 0) host.Evidence = p.Open ? "TCP anslutning" : "TCP avvisad"; }
                }
            }
            token.ThrowIfCancellationRequested();
            var local = adapters.FirstOrDefault(a => a.Address == address);
            if (local != null) { host.Mac = local.Mac; host.Role = "Den här datorn"; }
            else { string mac; if (ArpCache.Read().TryGetValue(address, out mac)) host.Mac = mac; }
            if (adapters.Any(a => a.Gateway == address)) host.Role = "Gateway";
            if (resolve && (host.Responded || host.Mac.Length > 0)) {
                using (var timer = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                    try {
                        var lookup = Dns.GetHostEntryAsync(address);
                        Observe(lookup);
                        if (await Task.WhenAny(lookup, Task.Delay(1200, timer.Token)).ConfigureAwait(false) == lookup) { timer.Cancel(); host.Hostname = (await lookup.ConfigureAwait(false)).HostName; }
                    } catch (SocketException) { } catch (ArgumentException) { }
                }
            }
            token.ThrowIfCancellationRequested();
            return host;
        }
        public static async Task Run(AddressRange range, int[] ports, int timeout, bool resolve, IList<AdapterInfo> adapters, CancellationToken token, Action<HostResult> completed) {
            int next = -1;
            var workers = Enumerable.Range(0, Math.Min(32, range.Count)).Select(async worker => {
                while (true) {
                    token.ThrowIfCancellationRequested(); int index = Interlocked.Increment(ref next);
                    if (index >= range.Count) return;
                    var host = await ScanHost(AddressRange.Address(range.First + (uint)index), ports, timeout, resolve, adapters, token).ConfigureAwait(false);
                    completed(host);
                }
            }).ToArray();
            await Task.WhenAll(workers).ConfigureAwait(false);
        }
    }
    public static class Csv {
        static string Cell(string s) {
            s = s ?? "";
            string start = s.TrimStart();
            if (start.Length > 0 && "=+-@".IndexOf(start[0]) >= 0) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
        public static void Write(string path, IEnumerable<HostResult> hosts, bool partial, Func<HostResult, DeviceNote> annotations = null) {
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(true))) {
                writer.WriteLine("IP;Värdnamn;MAC;Status;Roll;Ping ms;Öppna TCP-portar;Tjänster (portbaserade);Svar via;Resultat;Eget namn;Anteckning");
                foreach (var h in hosts.OrderBy(h => h.Number)) {
                    var note = annotations == null ? new DeviceNote() : annotations(h);
                    writer.WriteLine(string.Join(";", new[] { h.Address, h.Hostname, h.Mac, h.Status, h.Role, h.PingMs.HasValue ? h.PingMs.Value.ToString(CultureInfo.InvariantCulture) : "", string.Join(",", h.Ports.Select(p => p.ToString()).ToArray()), h.Services, h.Evidence, partial ? "Delresultat" : "Slutförd", note.Name, note.Notes }.Select(Cell).ToArray()));
                }
            }
        }
    }
}
