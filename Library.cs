using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;

namespace NetTrawler {
    public sealed class DeviceNote {
        public string Key = "", Name = "", Notes = "";
    }
    public sealed class NoteBook {
        public List<DeviceNote> Items = new List<DeviceNote>();
        public static string Key(HostResult host, string scope) {
            return host.Mac.Length > 0 ? "mac:" + host.Mac.ToUpperInvariant() : "ip:" + scope + ":" + host.Address;
        }
        public DeviceNote Find(HostResult host, string scope) {
            // An IP-only note is deliberately not inherited by a newly discovered MAC.
            string key = Key(host, scope);
            return Items.FirstOrDefault(n => n.Key == key) ?? new DeviceNote { Key = key };
        }
        public void Set(DeviceNote note) { Items.RemoveAll(n => n.Key == note.Key); if (note.Name.Length > 0 || note.Notes.Length > 0) Items.Add(note); }
    }
    public sealed class Snapshot {
        public int Version = 1;
        public DateTime CapturedUtc;
        public string Scope = "", Target = "";
        public int Timeout;
        public bool Partial;
        public int[] TestedPorts = new int[0];
        public List<HostResult> Hosts = new List<HostResult>();
        public void Validate() {
            if (Version != 1 || string.IsNullOrWhiteSpace(Scope) || Target == null || TestedPorts == null || TestedPorts.Length > 256 || TestedPorts.Any(p => p < 1 || p > 65535) || Hosts == null || Hosts.Count > 4096)
                throw new InvalidDataException("Filen är inte en giltig NetTrawler-skanning.");
            var addresses = new HashSet<string>();
            foreach (var h in Hosts) {
                if (h == null || h.Address == null || h.Hostname == null || h.Mac == null || h.Role == null || h.Evidence == null || h.Ports == null || h.Ports.Any(p => !TestedPorts.Contains(p)))
                    throw new InvalidDataException("Skanningsfilen innehåller ogiltiga enheter eller portar.");
                h.Number = AddressRange.Number(h.Address);
                h.NameSource = h.NameSource ?? ""; h.NameDetail = h.NameDetail ?? "";
                h.Address = AddressRange.Address(h.Number);
                if (!addresses.Add(h.Address)) throw new InvalidDataException("Skanningsfilen innehåller dubbla IP-adresser.");
            }
        }
    }
    public static class LocalFiles {
        public static T Read<T>(string path) {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 16000000 };
            try { using (var reader = XmlReader.Create(path, settings)) return (T)new XmlSerializer(typeof(T)).Deserialize(reader); }
            catch (InvalidOperationException e) { throw new InvalidDataException("Filen kunde inte läsas som NetTrawler-data.", e); }
        }
        public static void Write<T>(string path, T value) {
            string destination = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write)) new XmlSerializer(typeof(T)).Serialize(stream, value);
                if (File.Exists(destination)) File.Replace(temporary, destination, null); else File.Move(temporary, destination);
            } finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
    public sealed class Change {
        public string Address, Before, After, Description;
    }
    public static class Comparison {
        public static List<Change> Between(Snapshot before, Snapshot after) {
            before.Validate(); after.Validate();
            if (before.Scope != after.Scope) throw new InvalidDataException("Skanningarna gäller olika nätverk. Välj en skanning från samma nätverk.");
            var changes = new List<Change>();
            var old = before.Hosts.ToDictionary(h => h.Address);
            var current = after.Hosts.ToDictionary(h => h.Address);
            int[] comparablePorts = before.TestedPorts.Intersect(after.TestedPorts).ToArray();
            foreach (string address in old.Keys.Union(current.Keys).OrderBy(AddressRange.Number)) {
                HostResult a, b; old.TryGetValue(address, out a); current.TryGetValue(address, out b);
                var text = new List<string>();
                if (a == null || b == null) {
                    if ((a != null && a.Responded) || (b != null && b.Responded)) text.Add("Ej jämförbar: adressen kontrollerades bara i en skanning");
                } else if (a.Responded && !b.Responded) text.Add("Inget bekräftat svar nu (kan bero på brandvägg/timeout)");
                else if (!a.Responded && b.Responded) text.Add("Nytt svar på adressen");
                else if (a.Responded && b.Responded) {
                    if (a.Mac.Length > 0 && b.Mac.Length > 0 && !a.Mac.Equals(b.Mac, StringComparison.OrdinalIgnoreCase)) text.Add("Annan MAC på adressen");
                    if (a.Hostname != b.Hostname) text.Add("Värdnamn ändrat");
                    var opened = b.Ports.Except(a.Ports).Intersect(comparablePorts).OrderBy(p => p).ToArray();
                    var closed = a.Ports.Except(b.Ports).Intersect(comparablePorts).OrderBy(p => p).ToArray();
                    if (opened.Length > 0) text.Add("Öppna nu: " + string.Join(", ", opened));
                    if (closed.Length > 0) text.Add("Ej öppna nu: " + string.Join(", ", closed));
                }
                if (text.Count > 0) changes.Add(new Change { Address = address, Before = a == null ? "Ej kontrollerad" : a.Status, After = b == null ? "Ej kontrollerad" : b.Status, Description = string.Join(" · ", text) });
            }
            return changes;
        }
    }
}
