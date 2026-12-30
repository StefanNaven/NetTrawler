using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NetTrawler {
    static class Tests {
        static int checks;
        static void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
        static void Invalid(Action action, string message) { try { action(); } catch (FormatException) { checks++; return; } throw new Exception(message); }
        static T Field<T>(MainForm form, string name) { return (T)typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form); }
        static void Pump(Task task) {
            var watch = Stopwatch.StartNew();
            while (!task.IsCompleted) { Application.DoEvents(); if (watch.ElapsedMilliseconds > 10000) throw new Exception("UI scan did not finish"); Thread.Sleep(10); }
            task.GetAwaiter().GetResult(); Application.DoEvents();
        }
        static Task Start(MainForm form) { return (Task)typeof(MainForm).GetMethod("StartScan", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null); }
        static HostResult Host(string ip, bool responds, params int[] ports) { return new HostResult { Address = ip, Number = AddressRange.Number(ip), Responded = responds, Ports = ports.ToList() }; }
        static Snapshot Saved(params HostResult[] hosts) { return new Snapshot { Scope = "test-nät", Target = "10.0.0.0/24", CapturedUtc = DateTime.UtcNow, TestedPorts = new[] { 22, 80, 443 }, Timeout = 500, Hosts = hosts.ToList() }; }
        static void RenderDialog(Form form, string name) {
            using (form) {
                form.Show(); Application.DoEvents();
                using (var bitmap = new System.Drawing.Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, form.Width, form.Height)); bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name)); }
                form.Close();
            }
        }
        static void LibraryTests(string directory) {
            var before = Saved(Host("10.0.0.1", true, 22, 80), Host("10.0.0.2", true, 443), Host("10.0.0.3", false), Host("10.0.0.4", true), Host("10.0.0.5", false));
            var after = Saved(Host("10.0.0.1", true, 22, 443), Host("10.0.0.2", false), Host("10.0.0.3", true, 80), Host("10.0.0.5", false), Host("10.0.0.6", true));
            var changes = Comparison.Between(before, after);
            Check(changes.Count == 5 && !changes.Any(c => c.Address == "10.0.0.5"), "Comparison excludes unchanged hosts");
            Check(changes.Single(c => c.Address == "10.0.0.1").Description.Contains("Öppna nu: 443") && changes.Single(c => c.Address == "10.0.0.1").Description.Contains("Ej öppna nu: 80"), "Comparison detects port changes");
            Check(changes.Single(c => c.Address == "10.0.0.2").Description.StartsWith("Inget bekräftat svar"), "Unresponsive host has qualified wording");
            Check(changes.Single(c => c.Address == "10.0.0.3").Description.StartsWith("Nytt svar"), "New responsive address detected");
            Check(changes.Single(c => c.Address == "10.0.0.4").Description.StartsWith("Ej jämförbar") && changes.Single(c => c.Address == "10.0.0.6").Description.StartsWith("Ej jämförbar"), "Untested hosts never reported missing/new");
            after.TestedPorts = new[] { 22, 443 }; after.Hosts[2].Ports.Clear();
            Check(!Comparison.Between(before, after).First(c => c.Address == "10.0.0.1").Description.Contains("Ej öppna nu: 80"), "Only common tested ports compared");
            string path = Path.Combine(directory, "scan.netscan");
            before.Partial = true; LocalFiles.Write(path, before); var restored = LocalFiles.Read<Snapshot>(path); restored.Validate();
            Check(restored.Hosts.Count == 5 && restored.Partial && restored.Hosts[0].Ports.SequenceEqual(new[] { 22, 80 }) && restored.TestedPorts.Length == 3 && restored.CapturedUtc == before.CapturedUtc, "Snapshot roundtrip preserves results and context");
            LocalFiles.Write(path, after); Check(LocalFiles.Read<Snapshot>(path).Hosts.Last().Address == "10.0.0.6", "Atomic replacement updates snapshot");
            var empty = Saved(); Check(Comparison.Between(empty, empty).Count == 0, "Empty comparison valid");
            after.Scope = "annat-nät"; bool rejected = false;
            try { Comparison.Between(before, after); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Different networks rejected");
            var bad = Saved(Host("10.0.0.1", true), Host("10.0.0.1", true)); rejected = false;
            try { bad.Validate(); } catch (InvalidDataException) { rejected = true; } Check(rejected, "Duplicate snapshot addresses rejected");
            File.WriteAllText(path, "<!DOCTYPE Snapshot [<!ENTITY x SYSTEM 'file:///unavailable'>]><Snapshot><Scope>&x;</Scope></Snapshot>"); rejected = false;
            try { LocalFiles.Read<Snapshot>(path); } catch (InvalidDataException) { rejected = true; } catch (System.Xml.XmlException) { rejected = true; } Check(rejected, "XML external entities rejected");
            var book = new NoteBook(); var device = Host("10.0.0.7", true); device.Mac = "02:00:00:00:00:07";
            book.Set(new DeviceNote { Key = NoteBook.Key(device, "test"), Name = "Skrivare åäö", Notes = "Våning 2\nFärg" });
            device.Address = "10.0.0.8"; Check(book.Find(device, "test").Name == "Skrivare åäö", "MAC annotation follows address change");
            device.Mac = "02:00:00:00:00:08"; Check(book.Find(device, "test").Name == "", "Annotation never follows a different MAC");
            device.Mac = ""; book.Set(new DeviceNote { Key = NoteBook.Key(device, "test"), Name = "IP-bunden" });
            Check(book.Find(device, "annat").Name == "", "IP annotations scoped by network");
            string notesFile = Path.Combine(directory, "book.xml"); LocalFiles.Write(notesFile, book);
            Check(LocalFiles.Read<NoteBook>(notesFile).Items[0].Notes.Contains("\n"), "Notes preserve Unicode and multiline text");
            book.Set(new DeviceNote { Key = NoteBook.Key(device, "test") }); Check(book.Find(device, "test").Name == "", "Empty annotation removes override");
            string csv = Path.Combine(directory, "notes.csv"); Csv.Write(csv, new[] { device }, false, h => new DeviceNote { Name = "=1+2", Notes = "Rum;2\nÅäö" });
            Check(File.ReadAllText(csv).Contains("\"'=1+2\"") && File.ReadAllText(csv).Contains("Rum;2\nÅäö"), "CSV includes safely escaped custom names and notes");
        }
        static void UiTests(MainForm form) {
            var handle = form.Handle;
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try {
                Field<TextBox>(form, "range").Text = "127.0.0.1";
                Field<TextBox>(form, "ports").Text = ((IPEndPoint)listener.LocalEndpoint).Port.ToString();
                Field<CheckBox>(form, "dns").Checked = false;
                Pump(Start(form));
                var grid = Field<DataGridView>(form, "grid");
                Check(grid.Rows.Count == 1 && ((HostResult)grid.Rows[0].Tag).Ports.Count == 1, "UI receives live result");
                Check(Field<Button>(form, "scan").Enabled && !Field<Button>(form, "cancel").Enabled && Field<Button>(form, "export").Enabled, "UI restores controls after scan");
                Field<TextBox>(form, "search").Text = "no-match-for-this-test";
                Check(grid.Rows.Count == 0, "UI search filters results");
                Field<TextBox>(form, "search").Clear(); Check(grid.Rows.Count == 1, "UI search restores results");
                var host = (HostResult)grid.Rows[0].Tag;
                form.SaveNote(host, "Min testserver", "En sökbar anteckning");
                Check((string)grid.Rows[0].Cells[1].Value == "Min testserver", "Custom name displayed");
                Field<TextBox>(form, "search").Text = "sökbar"; Check(grid.Rows.Count == 1, "Search includes notes"); Field<TextBox>(form, "search").Clear();
                string path = Path.Combine(Field<string>(form, "dataDirectory"), "ui.netscan"); LocalFiles.Write(path, form.CaptureSnapshot());
                form.LoadSnapshot(path); Check(grid.Rows.Count == 1 && (string)grid.Rows[0].Cells[1].Value == "Min testserver" && Field<Button>(form, "compareScan").Enabled, "Opening snapshot restores results and actions");
                using (var reopened = new MainForm(Field<string>(form, "dataDirectory"))) { reopened.LoadSnapshot(path); Check((string)Field<DataGridView>(reopened, "grid").Rows[0].Cells[1].Value == "Min testserver", "Annotations survive app restart"); }
                typeof(MainForm).GetMethod("BuildHostMenu", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { host });
                Check(Field<ContextMenuStrip>(form, "hostMenu").Items.Count >= 9, "Host context menu has expected actions");
                Field<TextBox>(form, "range").Text = "127.0.0.1-127.0.0.3";
                var scanning = Start(form);
                Field<CancellationTokenSource>(form, "cancellation").Cancel(); Pump(scanning);
                Check(Field<Label>(form, "status").Text.StartsWith("Avbruten") && Field<Button>(form, "scan").Enabled, "In-flight UI cancellation finishes and restores controls");
            } finally { listener.Stop(); }
        }
        static async Task NetworkTests() {
            var subnet = AddressRange.Parse("192.168.10.45/24");
            Check(subnet.Count == 254 && AddressRange.Address(subnet.First) == "192.168.10.1" && AddressRange.Address(subnet.Last) == "192.168.10.254", "CIDR excludes network and broadcast");
            Check(AddressRange.Parse("10.0.0.0/31").Count == 2, "/31 retains both hosts");
            Check(AddressRange.Parse("127.0.0.1/32").Count == 1, "/32 single host");
            Check(AddressRange.Parse("10.0.0.254 - 10.0.1.2").Count == 5, "Range spans octet boundary");
            Check(AddressRange.Address(AddressRange.Number("192.168.9.4")) == "192.168.9.4", "Address roundtrip");
            foreach (string input in new[] { "10.1", "127.1", "0x7f.0.0.1", "1.2.3.256", "10.0.0.1/33", "10.0.0.0/0", "10.0.0.0/8", "10.0.0.5-10.0.0.1", "224.0.0.1", "0.0.0.0", "255.255.255.255" }) Invalid(() => AddressRange.Parse(input), "Rejected range: " + input);
            Check(PortCatalog.Parse("443,80,80,8000-8002").SequenceEqual(new[] { 80, 443, 8000, 8001, 8002 }), "Ports sorted and deduplicated");
            foreach (string input in new[] { "", "0", "65536", "5-1", "1-257", "1-256,300", "22,x", "-1" }) Invalid(() => PortCatalog.Parse(input), "Rejected ports: " + input);
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            try {
                var open = await Scanner.Probe("127.0.0.1", port, 500, CancellationToken.None);
                Check(open.Open && !open.Refused, "Open loopback port detected");
                var host = await Scanner.ScanHost("127.0.0.1", new[] { port }, 500, false, new List<AdapterInfo>(), CancellationToken.None);
                Check(host.Responded && host.Ports.Contains(port) && host.Address == "127.0.0.1", "Host scanner detects local service");
                var found = new List<HostResult>();
                await Scanner.Run(AddressRange.Parse("127.0.0.1"), new[] { port }, 500, false, new List<AdapterInfo>(), CancellationToken.None, h => found.Add(h));
                Check(found.Count == 1 && found[0].Ports.Contains(port), "Worker pipeline returns once per address");
            } finally { listener.Stop(); }
            var closed = await Scanner.Probe("127.0.0.1", port, 3000, CancellationToken.None);
            Check(!closed.Open && closed.Refused, "Closed TCP port distinguished from open");
            var cancelled = new CancellationTokenSource(); cancelled.Cancel(); bool stopped = false;
            try { await Scanner.Run(AddressRange.Parse("127.0.0.1"), new[] { port }, 500, false, new List<AdapterInfo>(), cancelled.Token, h => { throw new Exception("Unexpected result after cancellation"); }); }
            catch (OperationCanceledException) { stopped = true; }
            finally { cancelled.Dispose(); }
            Check(stopped, "Cancellation propagated");
            var arp = ArpCache.Read(); Check(arp != null && arp.All(p => p.Value.Split(':').Length == 6), "Native ARP table parsed");
            string path = Path.Combine(Path.GetTempPath(), "NetTrawler-test-" + Guid.NewGuid().ToString("N") + ".csv");
            try {
                Csv.Write(path, new[] { new HostResult { Number = 1, Address = "10.0.0.1", Hostname = " =SUM(1;2)\"å", Ports = new List<int> { 443 }, Responded = true } }, true);
                byte[] bytes = File.ReadAllBytes(path); string text = File.ReadAllText(path);
                Check(bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191, "CSV UTF-8 BOM");
                Check(text.Contains("\"' =SUM(1;2)\"\"å\"") && text.Contains("Delresultat") && text.Contains("443/tcp HTTPS"), "CSV escaping, formula prevention, partial flag and services");
            } finally { if (File.Exists(path)) File.Delete(path); }
        }
        static byte[] NameResponse(bool netbios, string ownerAddress = "192.168.1.24", string name = "printer.local") {
            var b = NameLookup.Query(ownerAddress, 1234, netbios, false).ToList();
            b[2] = 0x84; b[7] = 1;
            b.Add(0xC0); b.Add(12); NameLookup.Put16(b, netbios ? 33 : 12); NameLookup.Put16(b, 1);
            b.AddRange(new byte[] { 0, 0, 0, 120 });
            var data = new List<byte>();
            if (netbios) {
                data.Add(2);
                data.AddRange(System.Text.Encoding.ASCII.GetBytes("WORKGROUP".PadRight(15))); data.Add(0); NameLookup.Put16(data, 0x8400);
                data.AddRange(System.Text.Encoding.ASCII.GetBytes(name.PadRight(15))); data.Add(0); NameLookup.Put16(data, 0x0400);
            } else NameLookup.PutName(data, name);
            NameLookup.Put16(b, data.Count); b.AddRange(data); return b.ToArray();
        }
        static async Task NameTests() {
            var response = NameResponse(false);
            Check(NameLookup.Parse(response, 1234, "192.168.1.24", false) == "printer.local", "mDNS/DNS PTR response including compressed owner");
            Check(NameLookup.Parse(response, 1235, "192.168.1.24", false) == "", "Name lookup rejects other transaction ID");
            Check(NameLookup.Parse(response, 1234, "192.168.1.25", false) == "", "PTR owner must match requested IP");
            Check(NameLookup.Parse(NameResponse(false, name: "skrivare.local"), 1234, "192.168.1.24", false) == "skrivare.local", "Valid device name parsed");
            Check(NameLookup.Parse(NameResponse(false, name: "192.168.1.24"), 1234, "192.168.1.24", false) == "", "IP literals do not masquerade as names");
            Check(NameLookup.Parse(NameResponse(false, name: "bad\nname.local"), 1234, "192.168.1.24", false) == "", "Control characters rejected in names");
            var error = (byte[])response.Clone(); error[3] = 3;
            Check(NameLookup.Parse(error, 1234, "192.168.1.24", false) == "", "DNS negative response rejected");
            int record = NameLookup.Query("192.168.1.24", 1234, false, false).Length;
            var loop = (byte[])response.Clone(); loop[record + 1] = (byte)record;
            Check(NameLookup.Parse(loop, 1234, "192.168.1.24", false) == "", "DNS compression cycle rejected");
            for (int length = 0; length < response.Length; length++) Check(NameLookup.Parse(response.Take(length).ToArray(), 1234, "192.168.1.24", false) == "", "Truncated PTR packet rejected at " + length);
            var goodbye = (byte[])response.Clone(); for (int i = 0; i < 4; i++) goodbye[record + 6 + i] = 0;
            Check(NameLookup.Parse(goodbye, 1234, "192.168.1.24", false) == "", "mDNS goodbye record ignored");
            var nb = NameResponse(true, name: "OFFICE-PC");
            Check(NameLookup.Parse(nb, 1234, "192.168.1.24", true) == "OFFICE-PC", "NetBIOS uses unique workstation name instead of workgroup");
            nb[nb.Length - 2] = 0x84;
            Check(NameLookup.Parse(nb, 1234, "192.168.1.24", true) == "", "Group-only NetBIOS names rejected");
            var local = await NameLookup.Resolve("127.0.0.1", new List<AdapterInfo>(), CancellationToken.None);
            Check(local.Name == Environment.MachineName && local.Source == "Den här datorn", "Own computer name needs no DNS");
            var none = await NameLookup.Fallback("192.168.1.24", null, 100, CancellationToken.None);
            Check(none.Name == "" && none.Detail.Contains("direktanslutna"), "No multicast discovery on routed networks");
            var adapters = new List<AdapterInfo> { new AdapterInfo { Address = "10.0.0.1", Cidr = "10.0.0.1/8" }, new AdapterInfo { Address = "10.1.2.1", Cidr = "10.1.2.1/24" } };
            Check(NameLookup.OnLink("10.1.2.24", adapters).Address == "10.1.2.1" && NameLookup.OnLink("192.168.1.24", adapters) == null, "Most specific local subnet selected");
            using (var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0))) {
                var endpoint = (IPEndPoint)udp.Client.LocalEndPoint;
                var task = NameLookup.Exchange(endpoint, IPAddress.Loopback, IPAddress.Loopback, NameLookup.Query("192.168.1.24", 1234, false, false), bytes => NameLookup.Parse(bytes, 1234, "192.168.1.24", false), 1500, CancellationToken.None);
                var receive = udp.ReceiveAsync();
                Check(await Task.WhenAny(receive, Task.Delay(1500)) == receive, "UDP name query sent to loopback fixture");
                var request = await receive;
                Check(request.Buffer.SequenceEqual(NameLookup.Query("192.168.1.24", 1234, false, false)), "UDP query encodes expected reverse name");
                await udp.SendAsync(new byte[] { 0 }, 1, request.RemoteEndPoint);
                await udp.SendAsync(response, response.Length, request.RemoteEndPoint);
                Check(await task == "printer.local", "UDP resolver ignores malformed packet then accepts valid reply");
                var missing = await NameLookup.Exchange(endpoint, IPAddress.Loopback, IPAddress.Loopback, new byte[] { 0 }, bytes => "", 100, CancellationToken.None);
                Check(missing == "", "UDP name timeout returns empty result");
                using (var cancel = new CancellationTokenSource()) {
                    var pending = NameLookup.Exchange(endpoint, IPAddress.Loopback, IPAddress.Loopback, new byte[] { 0 }, bytes => "", 3000, cancel.Token);
                    cancel.Cancel(); bool stopped = false;
                    try { await pending; } catch (OperationCanceledException) { stopped = true; }
                    Check(stopped, "In-flight UDP lookup cancels promptly");
                }
            }
        }
        [STAThread] static int Main(string[] args) {
            string directory = Path.Combine(Path.GetTempPath(), "NetTrawler-suite-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
            try {
                LibraryTests(directory);
                NetworkTests().GetAwaiter().GetResult();
                NameTests().GetAwaiter().GetResult();
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                using (var form = new MainForm(directory)) {
                    using (var graphics = form.CreateGraphics()) {
                        float scale = graphics.DpiX / 96f;
                        int expectedWidth = Math.Min((int)(1060 * scale), Math.Min(SystemInformation.MaxWindowTrackSize.Width, Screen.FromControl(form).WorkingArea.Width));
                        Console.WriteLine("UI: minimum=" + form.MinimumSize + ", DPI=" + graphics.DpiX + ", desktop limit=" + SystemInformation.MaxWindowTrackSize + ", working area=" + Screen.FromControl(form).WorkingArea);
                        Check(form.MinimumSize.Width >= expectedWidth - 2, "UI minimum size respects DPI and desktop bounds");
                    }
                    UiTests(form);
                    if (args.Contains("--render")) {
                        form.Preview(new[] {
                            new HostResult { Number = AddressRange.Number("192.168.1.1"), Address = "192.168.1.1", Hostname = "gateway.example", Mac = "02:00:00:00:00:01", Role = "Gateway", Responded = true, PingMs = 1, Evidence = "ICMP", Ports = new List<int> { 53, 80, 443 } },
                            new HostResult { Number = AddressRange.Number("192.168.1.12"), Address = "192.168.1.12", Hostname = "workstation.example", Mac = "02:00:00:00:00:12", Role = "Den här datorn", Responded = true, PingMs = 0, Evidence = "ICMP", Ports = new List<int> { 135, 445, 3389 } },
                            new HostResult { Number = AddressRange.Number("192.168.1.24"), Address = "192.168.1.24", Hostname = "printer.example", Mac = "02:00:00:00:00:24", Responded = true, PingMs = 3, Evidence = "TCP anslutning", Ports = new List<int> { 80, 631, 9100 } },
                            new HostResult { Number = AddressRange.Number("192.168.1.35"), Address = "192.168.1.35", Mac = "02:00:00:00:00:35" }
                        });
                        form.Render(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nettrawler-light.png"), false);
                        form.Render(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nettrawler-dark.png"), true);
                        form.Size = form.MinimumSize;
                        form.Render(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nettrawler-minimum.png"), false);
                        RenderDialog(new NoteDialog("192.168.1.24", new DeviceNote { Name = "Skrivare kontor", Notes = "Våning 2\r\nFärgskrivare vid mötesrummet." }), "nettrawler-note.png");
                        var before = Saved(Host("10.0.0.1", true, 80), Host("10.0.0.2", true), Host("10.0.0.3", false));
                        var after = Saved(Host("10.0.0.1", true, 443), Host("10.0.0.2", false), Host("10.0.0.3", true, 22));
                        RenderDialog(new ComparisonDialog(before, after), "nettrawler-comparison.png");
                    }
                }
                Console.WriteLine("OK: " + checks + " kontroller. Nätverkstesterna använde bara loopback."); return 0;
            } catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            finally { Directory.Delete(directory, true); }
        }
    }
}
