# Stage D1 monitor: receives the DrgGazeBridge stream on UDP 127.0.0.1:47322 and
# prints once per second: drg_frame rate, packet size, enemies (with line of
# sight), session and events. Packet loss is counted from gaps in "seq", which
# all mod messages share. Heimdall's Game Bridge must not listen at the same time.
#
#   .\monitor-frames.ps1                 # until Ctrl+C
#   .\monitor-frames.ps1 -Seconds 60     # fixed duration, then a summary
#   .\monitor-frames.ps1 -Dump frame.json  # also save the latest frame
#
# The summary ends with a table per enemy class: frames seen, largest box, median
# box, nearest distance and share with line of sight.
param(
    [int]$Port = 47322,
    [int]$Seconds = 0,
    [string]$Dump = ''
)

$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

public static class DrgMonitor
{
    static readonly object Gate = new object();
    static UdpClient client;
    static volatile bool running;
    static readonly Regex SeqRx = new Regex("\"seq\":(\\d+)", RegexOptions.Compiled);
    static readonly Regex KindRx = new Regex("\"k\":\"([a-z_]+)\"", RegexOptions.Compiled);

    public static long Frames, FrameBytes, MaxFrameBytes, Packets, Lost, Events, Enemies, EnemiesLos;
    public static long TotalFrames, TotalPackets, TotalLost, TotalEvents, TotalFrameBytes, TotalMaxFrameBytes;
    public static string LastFrame = "", Session = "", LastEvents = "";
    static long lastSeq = -1;
    static readonly Dictionary<string, long> Kinds = new Dictionary<string, long>();
    static readonly Regex EnemyRx = new Regex(
        "\"cls\":\"([^\"]*)\",\"alive\":\\w+,\"los\":(\\w+),\"dist\":([-0-9.]+),\"aim\":\\[[^\\]]*\\],\"rect\":\\[([-0-9.]+),([-0-9.]+),([-0-9.]+),([-0-9.]+)\\]",
        RegexOptions.Compiled);
    class ClassStats { public long Seen, Los; public double MinDist = double.MaxValue, MaxW, MaxH; public List<double> Areas = new List<double>(); }
    static readonly Dictionary<string, ClassStats> Classes = new Dictionary<string, ClassStats>();

    public static void Start(int port)
    {
        client = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
        client.Client.ReceiveBufferSize = 4 * 1024 * 1024;
        running = true;
        var t = new Thread(Loop) { IsBackground = true };
        t.Start();
    }

    static void Loop()
    {
        var any = new IPEndPoint(IPAddress.Any, 0);
        while (running)
        {
            byte[] data;
            try { data = client.Receive(ref any); } catch { break; }
            string s = Encoding.UTF8.GetString(data);
            lock (Gate)
            {
                Packets++; TotalPackets++;
                var m = SeqRx.Match(s);
                if (m.Success)
                {
                    long seq = long.Parse(m.Groups[1].Value);
                    if (lastSeq >= 0 && seq > lastSeq + 1) { Lost += seq - lastSeq - 1; TotalLost += seq - lastSeq - 1; }
                    if (seq > lastSeq) lastSeq = seq;
                }
                var k = KindRx.Match(s);
                string kind = k.Success ? k.Groups[1].Value : "?";
                long n; Kinds.TryGetValue(kind, out n); Kinds[kind] = n + 1;
                if (kind == "drg_frame")
                {
                    Frames++; TotalFrames++;
                    FrameBytes += data.Length; TotalFrameBytes += data.Length;
                    if (data.Length > MaxFrameBytes) MaxFrameBytes = data.Length;
                    if (data.Length > TotalMaxFrameBytes) TotalMaxFrameBytes = data.Length;
                    LastFrame = s;
                    int e = Regex.Matches(s, "\"id\":\"e_").Count;
                    int los = Regex.Matches(s, "\"los\":true").Count;
                    Enemies = e; EnemiesLos = los;
                    foreach (Match em in EnemyRx.Matches(s))
                    {
                        ClassStats c;
                        if (!Classes.TryGetValue(em.Groups[1].Value, out c)) Classes[em.Groups[1].Value] = c = new ClassStats();
                        c.Seen++;
                        if (em.Groups[2].Value == "true") c.Los++;
                        double d = double.Parse(em.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture);
                        double w = double.Parse(em.Groups[6].Value, System.Globalization.CultureInfo.InvariantCulture);
                        double h = double.Parse(em.Groups[7].Value, System.Globalization.CultureInfo.InvariantCulture);
                        c.MinDist = Math.Min(c.MinDist, d);
                        c.MaxW = Math.Max(c.MaxW, w); c.MaxH = Math.Max(c.MaxH, h);
                        if (c.Areas.Count < 100000) c.Areas.Add(w * h);
                    }
                    var sm = Regex.Match(s, "\"session\":(\\{[^}]*\\})");
                    if (sm.Success) Session = sm.Groups[1].Value;
                }
                else if (kind == "drg_event")
                {
                    Events++; TotalEvents++;
                    var tm = Regex.Match(s, "\"type\":\"([a-z_]+)\"");
                    string type = tm.Success ? tm.Groups[1].Value : "?";
                    if (type == "shot")
                    {
                        var wm = Regex.Match(s, "\"weapon\":\"([^\"]*)\",\"used\":(\\d+),\"clip\":(\\d+)");
                        if (wm.Success) type += "(" + wm.Groups[1].Value + " -" + wm.Groups[2].Value + " clip " + wm.Groups[3].Value + ")";
                    }
                    LastEvents += type + " ";
                }
            }
        }
    }

    public static string TakeSecond()
    {
        lock (Gate)
        {
            string line = string.Format("frames {0,3}/s  avg {1,6} B  max {2,6} B  enemies {3,2} (los {4,2})  events {5,3}  lost {6}  {7}{8}",
                Frames, Frames > 0 ? FrameBytes / Frames : 0, MaxFrameBytes, Enemies, EnemiesLos, Events, Lost, Session,
                LastEvents.Length > 0 ? "  [" + LastEvents.Trim() + "]" : "");
            Frames = 0; FrameBytes = 0; MaxFrameBytes = 0; Events = 0; Lost = 0; LastEvents = "";
            return line;
        }
    }

    public static string Summary(double seconds)
    {
        lock (Gate)
        {
            var kinds = new List<string>();
            foreach (var kv in Kinds) kinds.Add(kv.Key + "=" + kv.Value);
            return string.Format("{0:F0} s: {1} frames ({2:F1}/s), avg {3} B, max {4} B, {5} events, {6} packets, {7} lost ({8:P2}); kinds: {9}",
                seconds, TotalFrames, TotalFrames / Math.Max(seconds, 0.001), TotalFrames > 0 ? TotalFrameBytes / TotalFrames : 0,
                TotalMaxFrameBytes, TotalEvents, TotalPackets, TotalLost,
                TotalPackets + TotalLost > 0 ? (double)TotalLost / (TotalPackets + TotalLost) : 0, string.Join(", ", kinds));
        }
    }

    public static string ClassTable()
    {
        lock (Gate)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Format("{0,-40} {1,7} {2,5} {3,8} {4,13} {5,9}", "class", "frames", "los%", "min cm", "max box", "med area"));
            var keys = new List<string>(Classes.Keys);
            keys.Sort((a, b) => Classes[b].Seen.CompareTo(Classes[a].Seen));
            foreach (string k in keys)
            {
                ClassStats c = Classes[k];
                c.Areas.Sort();
                double median = c.Areas.Count > 0 ? c.Areas[c.Areas.Count / 2] : 0;
                sb.AppendLine(string.Format("{0,-40} {1,7} {2,5:F0} {3,8:F0} {4,13} {5,9:F0}", k, c.Seen,
                    100.0 * c.Los / Math.Max(1, c.Seen), c.MinDist, string.Format("{0:F0}x{1:F0}", c.MaxW, c.MaxH), median));
            }
            return sb.ToString();
        }
    }

    public static string Latest() { lock (Gate) return LastFrame; }
    public static void Stop() { running = false; try { client.Close(); } catch { } }
}
'@

[DrgMonitor]::Start($Port)
Write-Host "Listening on 127.0.0.1:$Port ... (Ctrl+C to stop)"
$start = Get-Date
try {
    while ($Seconds -le 0 -or ((Get-Date) - $start).TotalSeconds -lt $Seconds) {
        Start-Sleep -Seconds 1
        Write-Host ("{0:HH:mm:ss}  {1}" -f (Get-Date), [DrgMonitor]::TakeSecond())
    }
}
finally {
    Write-Host ''
    Write-Host ([DrgMonitor]::Summary(((Get-Date) - $start).TotalSeconds))
    Write-Host ''
    Write-Host ([DrgMonitor]::ClassTable())
    if ($Dump) {
        [IO.File]::WriteAllText($Dump, [DrgMonitor]::Latest())
        Write-Host "Latest frame: $Dump"
    }
    [DrgMonitor]::Stop()
}
