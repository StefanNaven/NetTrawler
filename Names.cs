using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NetTrawler {
    public sealed class NameResult {
        public string Name = "", Source = "", Detail = "";
    }
    public static class NameLookup {
        static int nextId = Environment.TickCount;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        internal static void Observe(Task task) { task.ContinueWith(t => { var ignored = t.Exception; }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default); }
        static void Need(byte[] b, int offset, int count) { if (offset < 0 || count < 0 || offset > b.Length - count) throw new FormatException("Kort namnsvar."); }
        static int U16(byte[] b, int p) { Need(b, p, 2); return b[p] * 256 + b[p + 1]; }
        internal static void Put16(List<byte> b, int n) { b.Add((byte)(n >> 8)); b.Add((byte)n); }
        internal static void PutName(List<byte> b, string name) {
            foreach (var label in name.TrimEnd('.').Split('.')) { byte[] bytes = Utf8.GetBytes(label); if (bytes.Length == 0 || bytes.Length > 63) throw new FormatException("Ogiltigt namn."); b.Add((byte)bytes.Length); b.AddRange(bytes); }
            b.Add(0);
        }
        internal static string ReadName(byte[] b, ref int position) {
            int p = position, end = -1; var labels = new List<string>(); var seen = new HashSet<int>(); int length = 0;
            while (true) {
                Need(b, p, 1); if (!seen.Add(p) || seen.Count > 128) throw new FormatException("Namnslinga.");
                int n = b[p++];
                if (n == 0) { position = end < 0 ? p : end; return string.Join(".", labels); }
                if ((n & 192) == 192) { Need(b, p, 1); if (end < 0) end = p + 1; p = ((n & 63) << 8) | b[p]; continue; }
                if (n > 63) throw new FormatException("Ogiltig namnetikett.");
                Need(b, p, n); length += n + 1; if (length > 255) throw new FormatException("För långt namn.");
                labels.Add(Utf8.GetString(b, p, n)); p += n;
            }
        }
        public static string Reverse(string address) { return string.Join(".", address.Split('.').Reverse()) + ".in-addr.arpa"; }
        public static byte[] Query(string address, ushort id, bool netbios, bool recursive) {
            var b = new List<byte>(); Put16(b, id); Put16(b, recursive ? 0x0100 : 0); Put16(b, 1); Put16(b, 0); Put16(b, 0); Put16(b, 0);
            if (netbios) {
                b.Add(32);
                for (int i = 0; i < 16; i++) { int c = i == 0 ? '*' : 0; b.Add((byte)('A' + (c >> 4))); b.Add((byte)('A' + (c & 15))); }
                b.Add(0);
            } else PutName(b, Reverse(address));
            Put16(b, netbios ? 33 : 12); Put16(b, 1); return b.ToArray();
        }
        static string Clean(string name) {
            name = name.Trim().TrimEnd('.');
            if (name.Length == 0 || name.Length > 253 || name.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '\uFFFD')) return "";
            IPAddress ip; return IPAddress.TryParse(name, out ip) ? "" : name;
        }
        public static string Parse(byte[] b, ushort id, string address, bool netbios) {
            try {
                if (b == null || b.Length < 12 || U16(b, 0) != id || (U16(b, 2) & 0xFA0F) != 0x8000) return "";
                int questions = U16(b, 4), records = U16(b, 6) + U16(b, 8) + U16(b, 10), p = 12;
                if (questions > 64 || records > 256) return "";
                for (int q = 0; q < questions; q++) { ReadName(b, ref p); Need(b, p, 4); p += 4; }
                for (int r = 0; r < records; r++) {
                    string owner = ReadName(b, ref p); Need(b, p, 10); int type = U16(b, p), cls = U16(b, p + 2), size = U16(b, p + 8); bool alive = b[p + 4] != 0 || b[p + 5] != 0 || b[p + 6] != 0 || b[p + 7] != 0; p += 10;
                    Need(b, p, size); int end = p + size;
                    if ((cls & 0x7FFF) == 1 && type == (netbios ? 33 : 12)) {
                        if (!netbios && alive && owner.Equals(Reverse(address), StringComparison.OrdinalIgnoreCase)) {
                            int cursor = p; string value = Clean(ReadName(b, ref cursor)); if (cursor > end) return ""; if (value.Length > 0) return value;
                        } else if (netbios && size > 0) {
                            int count = b[p]; if (1 + count * 18 > size) return ""; string server = "";
                            for (int i = 0; i < count; i++) {
                                int n = p + 1 + i * 18, suffix = b[n + 15], flags = U16(b, n + 16);
                                if ((flags & 0x9C00) != 0x0400) continue; // unique, active, not conflicting/deregistering
                                string value = Clean(Encoding.ASCII.GetString(b, n, 15).TrimEnd(' ', '\0'));
                                if (suffix == 0 && value.Length > 0) return value;
                                if (suffix == 32) server = value;
                            }
                            if (server.Length > 0) return server;
                        }
                    }
                    p = end;
                }
            } catch (FormatException) { } catch (DecoderFallbackException) { }
            return "";
        }
        // Legacy one-shot mDNS queries use an ephemeral source port and receive unicast replies.
        internal static async Task<string> Exchange(IPEndPoint destination, IPAddress source, IPAddress responder, byte[] query, Func<byte[], string> parse, int timeout, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            using (var udp = new UdpClient(new IPEndPoint(source ?? IPAddress.Any, 0)))
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                try {
                    udp.Ttl = 255;
                    if (destination.Address.Equals(IPAddress.Parse("224.0.0.251"))) {
                        udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
                        if (source != null) udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, source.GetAddressBytes());
                    }
                    var deadline = Task.Delay(timeout, timer.Token);
                    await udp.SendAsync(query, query.Length, destination).ConfigureAwait(false);
                    for (int packets = 0; packets < 32; packets++) {
                        var receive = udp.ReceiveAsync(); Observe(receive);
                        if (await Task.WhenAny(receive, deadline).ConfigureAwait(false) != receive) { token.ThrowIfCancellationRequested(); return ""; }
                        var response = await receive.ConfigureAwait(false); token.ThrowIfCancellationRequested();
                        if (!response.RemoteEndPoint.Address.Equals(responder) || response.RemoteEndPoint.Port != destination.Port) continue;
                        string name = parse(response.Buffer); if (name.Length > 0) return name;
                    }
                } catch (SocketException) { token.ThrowIfCancellationRequested(); } catch (ObjectDisposedException) { token.ThrowIfCancellationRequested(); }
                finally { timer.Cancel(); }
            }
            return "";
        }
        internal static AdapterInfo OnLink(string address, IList<AdapterInfo> adapters) {
            uint target = AddressRange.Number(address);
            return adapters.Where(a => {
                var parts = a.Cidr.Split('/'); int prefix = int.Parse(parts[1]); uint mask = prefix == 0 ? 0 : uint.MaxValue << (32 - prefix);
                return (AddressRange.Number(a.Address) & mask) == (target & mask);
            }).OrderByDescending(a => int.Parse(a.Cidr.Split('/')[1])).FirstOrDefault();
        }
        internal static async Task<NameResult> Fallback(string address, AdapterInfo adapter, int timeout, CancellationToken token) {
            if (adapter == null) return new NameResult { Detail = "Omvänd DNS gav inget namn. Lokal namnupptäckt används bara på direktanslutna nät." };
            var jobs = new List<Task<NameResult>>();
            var source = IPAddress.Parse(adapter.Address); var target = IPAddress.Parse(address);
            Func<IPEndPoint, IPAddress, bool, string, Task<NameResult>> ask = async (endpoint, responder, nb, label) => {
                ushort id = unchecked((ushort)Interlocked.Increment(ref nextId));
                try {
                    string value = await Exchange(endpoint, source, responder, Query(address, id, nb, label == "DNS (gateway)"), bytes => Parse(bytes, id, address, nb), timeout, token).ConfigureAwait(false);
                    return new NameResult { Name = value, Source = value.Length > 0 ? label : "" };
                } catch (SocketException) { token.ThrowIfCancellationRequested(); return new NameResult(); }
            };
            if (adapter.Gateway.Length > 0) jobs.Add(ask(new IPEndPoint(IPAddress.Parse(adapter.Gateway), 53), IPAddress.Parse(adapter.Gateway), false, "DNS (gateway)"));
            jobs.Add(ask(new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353), target, false, "mDNS"));
            jobs.Add(ask(new IPEndPoint(target, 137), target, true, "NetBIOS"));
            var answers = await Task.WhenAll(jobs).ConfigureAwait(false); token.ThrowIfCancellationRequested();
            return answers.FirstOrDefault(a => a.Name.Length > 0) ?? new NameResult { Detail = "Inget namn från DNS, gateway, mDNS eller NetBIOS inom tidsgränsen. Enheten kan sakna namn eller blockera namnfrågor." };
        }
        public static async Task<NameResult> Resolve(string address, IList<AdapterInfo> adapters, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            if (IPAddress.IsLoopback(IPAddress.Parse(address)) || adapters.Any(a => a.Address == address)) return new NameResult { Name = Environment.MachineName, Source = "Den här datorn" };
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                try {
                    var lookup = Dns.GetHostEntryAsync(address); Observe(lookup);
                    if (await Task.WhenAny(lookup, Task.Delay(1500, timer.Token)).ConfigureAwait(false) == lookup) {
                        timer.Cancel(); string name = Clean((await lookup.ConfigureAwait(false)).HostName);
                        if (name.Length > 0) return new NameResult { Name = name, Source = "DNS" };
                    }
                } catch (SocketException) { } catch (ArgumentException) { }
            }
            token.ThrowIfCancellationRequested();
            return await Fallback(address, OnLink(address, adapters), 1200, token).ConfigureAwait(false);
        }
    }
}
