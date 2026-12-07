using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace WingScenes;

public record WingDevice(string Ip, string Name, string Model, string Firmware);

/// <summary>Wing-Suche (UDP 2222, "WING?") und Verbindungsdiagnose. Funktioniert ohne Internet.</summary>
public static class WingDiagnostics
{
    public const int DiscoveryPort = 2222;

    record Adapter(string Name, IPAddress Address, IPAddress Mask)
    {
        public IPAddress Broadcast => new(Address.GetAddressBytes().Zip(Mask.GetAddressBytes(), (a, m) => (byte)(a | ~m)).ToArray());
        public bool Contains(IPAddress other) =>
            Address.GetAddressBytes().Zip(Mask.GetAddressBytes(), (a, m) => a & m)
                .SequenceEqual(other.GetAddressBytes().Zip(Mask.GetAddressBytes(), (a, m) => a & m));
    }

    static List<Adapter> Adapters() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses
            .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(u => new Adapter(n.Name, u.Address, u.IPv4Mask)))
        .ToList();

    /// <summary>Sucht per Broadcast auf allen Netzwerkadaptern, optional zusätzlich direkt an eine IP.</summary>
    public static async Task<List<WingDevice>> DiscoverAsync(string? targetIp = null, int timeoutMs = 1500)
    {
        var found = new Dictionary<string, WingDevice>();
        var probes = new List<(IPAddress? Bind, IPAddress Target)>();
        foreach (var a in Adapters()) probes.Add((a.Address, a.Broadcast));
        if (IPAddress.TryParse(targetIp, out var t)) probes.Add((null, t));

        await Task.WhenAll(probes.Select(async p =>
        {
            try
            {
                using var udp = new UdpClient(new IPEndPoint(p.Bind ?? IPAddress.Any, 0)) { EnableBroadcast = true };
                var query = Encoding.ASCII.GetBytes("WING?");
                await udp.SendAsync(query, query.Length, new IPEndPoint(p.Target, DiscoveryPort));
                using var cts = new CancellationTokenSource(timeoutMs);
                while (true)
                {
                    try
                    {
                        var r = await udp.ReceiveAsync(cts.Token);
                        // Antwort: WING,ip,name,model,serial,firmware
                        var f = Encoding.ASCII.GetString(r.Buffer).TrimEnd('\0').Split(',');
                        if (f.Length >= 6 && f[0] == "WING")
                        {
                            var ip = r.RemoteEndPoint.Address.ToString();
                            lock (found) found[ip] = new WingDevice(ip, f[2], f[3], f[5]);
                        }
                    }
                    catch (SocketException) { }
                }
            }
            catch (OperationCanceledException) { }
            catch (SocketException) { }
        }));
        return found.Values.OrderBy(d => d.Ip).ToList();
    }

    /// <summary>Prüft Schritt für Schritt, warum keine Verbindung zustande kommt, und liefert einen Textbericht.</summary>
    public static async Task<string> RunAsync(string? ip, int oscPort = WingClient.Port)
    {
        var sb = new StringBuilder();
        void Line(string s = "") => sb.AppendLine(s);
        Line($"Wing-Verbindungsdiagnose, {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        Line();
        Line("1) Netzwerkadapter dieses Rechners");
        var adapters = Adapters();
        foreach (var a in adapters) Line($"   {a.Name}: {a.Address}  Maske {a.Mask}");

        Line();
        Line("2) Suche nach Wing-Pulten (Broadcast, UDP 2222)");
        var devices = await DiscoverAsync(ip);
        if (devices.Count == 0) Line("   keine Antwort");
        foreach (var d in devices) Line($"   gefunden: {d.Ip}  Name \"{d.Name}\"  Modell {d.Model}  Firmware {d.Firmware}");

        Line();
        if (!IPAddress.TryParse(ip?.Trim(), out var target) || target.AddressFamily != AddressFamily.InterNetwork)
        {
            Line("3) Keine gültige IP-Adresse eingegeben. Trage oben die IP der Wing ein (am Pult unter Setup -> Remote bzw. Network).");
            return sb.ToString();
        }

        Line($"3) Ziel {target}");
        bool sameNet = IPAddress.IsLoopback(target) || adapters.Any(a => a.Contains(target));
        Line(sameNet ? "   liegt im selben Netz wie ein Adapter dieses Rechners"
                     : "   PROBLEM: liegt in KEINEM Netz dieses Rechners (falsches WLAN oder falsche IP?)");

        bool ping = false;
        try
        {
            var reply = await new Ping().SendPingAsync(target, 1500);
            ping = reply.Status == IPStatus.Success;
            Line($"   Ping: {reply.Status}" + (ping ? $" ({reply.RoundtripTime} ms)" : ""));
        }
        catch (Exception e) { Line("   Ping fehlgeschlagen: " + e.Message); }

        try
        {
            using var tcp = new TcpClient();
            using var cts = new CancellationTokenSource(1500);
            await tcp.ConnectAsync(target, DiscoveryPort, cts.Token);
            Line("   TCP-Port 2222 (Wing-Fernsteuerung): offen");
        }
        catch (OperationCanceledException) { Line("   TCP-Port 2222 (Wing-Fernsteuerung): keine Antwort"); }
        catch (SocketException e) { Line($"   TCP-Port 2222 (Wing-Fernsteuerung): {e.SocketErrorCode}"); }

        Line();
        Line($"4) OSC-Anfrage \"/?\" an {target}:{oscPort}");
        bool osc = false, otherPort = false;
        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork); // nicht "connected": zeigt auch Antworten von anderen Ports
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
            var query = Osc.Encode("/?");
            for (int i = 0; i < 3 && !osc; i++)
            {
                await udp.SendAsync(query, query.Length, new IPEndPoint(target, oscPort));
                using var cts = new CancellationTokenSource(1000);
                try
                {
                    var r = await udp.ReceiveAsync(cts.Token);
                    Line($"   Antwort von {r.RemoteEndPoint}, {r.Buffer.Length} Byte");
                    Line("   Text: " + new string(Encoding.ASCII.GetString(r.Buffer).Select(c => c is >= ' ' and < (char)127 ? c : '.').ToArray()));
                    Line("   Hex:  " + Convert.ToHexString(r.Buffer.AsSpan(0, Math.Min(r.Buffer.Length, 96))));
                    osc = true;
                    otherPort = r.RemoteEndPoint.Port != oscPort;
                }
                catch (OperationCanceledException) { Line($"   Versuch {i + 1}: keine Antwort"); }
                catch (SocketException e) { Line($"   Versuch {i + 1}: {e.SocketErrorCode}"); }
            }
        }
        catch (Exception e) { Line("   Fehler: " + e.Message); }

        Line();
        Line("Einschätzung:");
        if (osc && !otherPort) Line("   OSC antwortet. \"Verbinden\" sollte funktionieren. Wenn nicht, bitte diesen Bericht weitergeben.");
        else if (osc) Line("   OSC antwortet, aber von einem anderen Port als erwartet. Bitte diesen Bericht weitergeben (Fehler im Tool).");
        else if (!sameNet) Line("   Rechner und Wing sind nicht im selben Netz. Ins WLAN des Routers wechseln, an dem die Wing hängt, und IP prüfen.");
        else if (devices.Any(d => d.Ip == target.ToString()))
            Line("   Die Wing ist erreichbar, antwortet aber nicht auf OSC. Am Pult prüfen: Setup -> Remote -> Remote Lock, OSC darf nicht gesperrt sein.");
        else if (devices.Count > 0) Line($"   Unter dieser IP antwortet keine Wing, aber unter {string.Join(", ", devices.Select(d => d.Ip))}. Diese IP verwenden.");
        else if (ping) Line("   Das Gerät antwortet auf Ping, aber weder auf die Wing-Suche noch auf OSC. IP gehört evtl. zu einem anderen Gerät, oder eine Firewall blockiert UDP.");
        else Line("   Gerät nicht erreichbar. Prüfen: IP richtig? Wing per Netzwerkkabel am Router? WLAN ohne Client-/Gäste-Isolation? Windows-Firewall für WingScenes erlaubt (auch \"öffentliche Netzwerke\")?");
        return sb.ToString();
    }
}
