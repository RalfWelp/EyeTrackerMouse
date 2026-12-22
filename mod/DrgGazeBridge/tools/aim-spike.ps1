# Aim-path spike for stage D0 (docs/ROADMAP.md, 3.1 D0 and 3.6).
#
# Listens to the DrgGazeBridge stream on UDP 127.0.0.1:47322 and measures:
#   1. SendInput path: relative mouse moves of known size -> yaw change
#      (degrees per count, linearity, latency until the game reacts).
#   2. Mod path: the F7 (one step) and F8 (smooth) rotations done by the mod
#      (latency, duration, final error).
#
# Usage: start DRG, enter a mission (or the Space Rig), stand still, then run
#   .\aim-spike.ps1
# and switch to the game window during the countdown. Do not touch the mouse
# while the SendInput test runs. Afterwards press F7 and F8 a few times in the
# game; Ctrl+C ends the script and prints the summary.
param(
    [int]$Port = 47322,
    [int]$Countdown = 5,
    [int[]]$Counts = @(25, 50, 100, 200, 400),
    [int]$Repeats = 3,
    [switch]$SkipSendInput,
    [string]$CsvOut = ''
)

$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

public static class AimSpike
{
    public class Sample { public long TUs; public double Pitch; public double Yaw; }
    public class SpikeEvent { public long RecvUs; public string Raw; }

    static readonly object Gate = new object();
    static readonly List<Sample> Samples = new List<Sample>();
    static readonly List<SpikeEvent> Events = new List<SpikeEvent>();
    static UdpClient client;
    static Thread thread;
    static volatile bool running;
    public static long Heartbeats;

    static readonly Regex RotRx = new Regex("\"t_us\":(-?\\d+).*\"pitch\":(-?[\\d.]+),\"yaw\":(-?[\\d.]+)", RegexOptions.Compiled);

    // Same clock as the mod (QueryPerformanceCounter in microseconds).
    public static long NowUs()
    {
        return (long)(Stopwatch.GetTimestamp() * 1000000.0 / Stopwatch.Frequency);
    }

    public static void Start(int port)
    {
        client = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
        running = true;
        thread = new Thread(() =>
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            while (running)
            {
                byte[] data;
                try { data = client.Receive(ref any); } catch { break; }
                string s = Encoding.UTF8.GetString(data);
                if (s.Contains("\"k\":\"drg_rot\""))
                {
                    var m = RotRx.Match(s);
                    if (m.Success)
                    {
                        var smp = new Sample {
                            TUs = long.Parse(m.Groups[1].Value),
                            Pitch = double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture),
                            Yaw = double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) };
                        lock (Gate) Samples.Add(smp);
                    }
                }
                else if (s.Contains("\"k\":\"drg_spike\""))
                {
                    lock (Gate) Events.Add(new SpikeEvent { RecvUs = NowUs(), Raw = s });
                }
                else if (s.Contains("\"k\":\"drg_heartbeat\""))
                {
                    Interlocked.Increment(ref Heartbeats);
                }
            }
        });
        thread.IsBackground = true;
        thread.Start();
    }

    public static void Stop()
    {
        running = false;
        try { client.Close(); } catch { }
    }

    public static Sample Latest()
    {
        lock (Gate) return Samples.Count > 0 ? Samples[Samples.Count - 1] : null;
    }

    public static Sample[] SamplesSince(long tUs)
    {
        lock (Gate) return Samples.FindAll(x => x.TUs >= tUs).ToArray();
    }

    public static int SampleCount() { lock (Gate) return Samples.Count; }
    public static SpikeEvent[] AllEvents() { lock (Gate) return Events.ToArray(); }
    public static Sample[] AllSamples() { lock (Gate) return Samples.ToArray(); }

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public MOUSEINPUT mi; }
    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    const uint INPUT_MOUSE = 0;
    const uint MOUSEEVENTF_MOVE = 0x0001;

    public static long MoveRelative(int dx)
    {
        var inp = new INPUT[1];
        inp[0].type = INPUT_MOUSE;
        inp[0].mi.dx = dx;
        inp[0].mi.dwFlags = MOUSEEVENTF_MOVE;
        long t = NowUs();
        SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        return t;
    }

    public static string ForegroundTitle()
    {
        var sb = new StringBuilder(256);
        GetWindowText(GetForegroundWindow(), sb, sb.Capacity);
        return sb.ToString();
    }
}
'@

function Get-YawDelta([double]$from, [double]$to) {
    $d = ($to - $from + 540.0) % 360.0 - 180.0
    return $d
}

# Waits until yaw has not changed for $quietMs (or $timeoutMs passed).
function Wait-Settled([long]$sinceUs, [int]$quietMs = 200, [int]$timeoutMs = 1500) {
    $deadline = [AimSpike]::NowUs() + $timeoutMs * 1000
    while ([AimSpike]::NowUs() -lt $deadline) {
        Start-Sleep -Milliseconds 20
        $s = [AimSpike]::SamplesSince($sinceUs)
        if ($s.Count -lt 2) { continue }
        $last = $s[$s.Count - 1]
        $lastChange = $sinceUs
        for ($i = 1; $i -lt $s.Count; $i++) {
            if ([math]::Abs((Get-YawDelta $s[$i - 1].Yaw $s[$i].Yaw)) -gt 0.0005) { $lastChange = $s[$i].TUs }
        }
        if (($last.TUs - $lastChange) -ge $quietMs * 1000 -and $lastChange -gt $sinceUs) { return $true }
    }
    return $false
}

[AimSpike]::Start($Port)
Write-Host "Listening on 127.0.0.1:$Port"

try {
    # Wait for the drg_rot stream (needs a local PlayerController).
    $t0 = Get-Date
    while ([AimSpike]::SampleCount() -eq 0) {
        if (((Get-Date) - $t0).TotalSeconds -gt 30) {
            throw "No drg_rot received within 30 s (heartbeats: $([AimSpike]::Heartbeats)). Is DRG running with DrgGazeBridge 0.2.0 and are you in the game (not the main menu)?"
        }
        Start-Sleep -Milliseconds 200
    }
    Write-Host 'drg_rot stream is live.'

    $rows = @()
    if (-not $SkipSendInput) {
        Write-Host "Switch to the DRG window now. SendInput test starts in $Countdown s. Do not touch the mouse."
        for ($i = $Countdown; $i -gt 0; $i--) { Write-Host "  $i"; Start-Sleep 1 }
        Write-Host "Foreground window: '$([AimSpike]::ForegroundTitle())'"

        foreach ($count in $Counts) {
            foreach ($dir in @(1, -1)) {
                for ($r = 1; $r -le $Repeats; $r++) {
                    $before = [AimSpike]::Latest()
                    $tSend = [AimSpike]::MoveRelative($count * $dir)
                    $settled = Wait-Settled $tSend
                    $after = [AimSpike]::Latest()
                    $s = [AimSpike]::SamplesSince($tSend)
                    $first = $s | Where-Object { [math]::Abs((Get-YawDelta $before.Yaw $_.Yaw)) -gt 0.0005 } | Select-Object -First 1
                    $dYaw = Get-YawDelta $before.Yaw $after.Yaw
                    $row = [pscustomobject]@{
                        Counts     = $count * $dir
                        DeltaYaw   = [math]::Round($dYaw, 4)
                        DegPerCnt  = if ($count) { [math]::Round($dYaw / ($count * $dir), 6) } else { 0 }
                        LatencyMs  = if ($first) { [math]::Round(($first.TUs - $tSend) / 1000.0, 1) } else { $null }
                        Settled    = $settled
                    }
                    $rows += $row
                    Start-Sleep -Milliseconds 150
                }
            }
        }

        Write-Host ''
        Write-Host '=== SendInput: relative mouse move -> yaw ==='
        $rows | Format-Table -AutoSize | Out-String | Write-Host
        $valid = $rows | Where-Object { $_.Settled -and $_.DegPerCnt -ne 0 }
        if ($valid) {
            $k = ($valid | Measure-Object DegPerCnt -Average -Minimum -Maximum)
            $lat = ($valid | Where-Object { $_.LatencyMs -ne $null } | Measure-Object LatencyMs -Average -Minimum -Maximum)
            Write-Host ("deg/count: avg {0:N6}  min {1:N6}  max {2:N6}  (spread {3:P1})" -f $k.Average, $k.Minimum, $k.Maximum, (($k.Maximum - $k.Minimum) / [math]::Abs($k.Average)))
            Write-Host ("latency ms: avg {0:N1}  min {1:N1}  max {2:N1}" -f $lat.Average, $lat.Minimum, $lat.Maximum)
        }
        else {
            Write-Host 'No valid SendInput samples (was DRG in the foreground and the camera free to turn?).'
        }
        if ($CsvOut) { $rows | Export-Csv -NoTypeInformation -Path $CsvOut; Write-Host "CSV: $CsvOut" }
    }

    Write-Host ''
    Write-Host 'Mod path: press F7 (10 deg step) and F8 (45 deg smooth) in the game a few times. Ctrl+C for the summary.'
    $seen = 0
    while ($true) {
        $ev = [AimSpike]::AllEvents()
        for ($i = $seen; $i -lt $ev.Count; $i++) { Write-Host ("  {0}" -f $ev[$i].Raw) }
        $seen = $ev.Count
        Start-Sleep -Milliseconds 200
    }
}
finally {
    # Mod path summary from the recorded events and samples.
    $ev = [AimSpike]::AllEvents()
    if ($ev.Count -gt 0) {
        Write-Host ''
        Write-Host '=== Mod path ==='
        $all = [AimSpike]::AllSamples()
        foreach ($e in $ev) {
            if ($e.Raw -match '"t_us":(\d+),"event":"step","from_yaw":(-?[\d.]+),"to_yaw":(-?[\d.]+)') {
                $t = [long]$Matches[1]; $to = [double]::Parse($Matches[3], [Globalization.CultureInfo]::InvariantCulture)
                $next = $all | Where-Object { $_.TUs -gt $t } | Select-Object -First 3
                $hit = $next | Where-Object { [math]::Abs((Get-YawDelta $_.Yaw $to)) -lt 0.05 } | Select-Object -First 1
                if ($hit) { Write-Host ("step: reached target after {0:N1} ms ({1} frame(s))" -f (($hit.TUs - $t) / 1000.0), ([array]::IndexOf($next, $hit) + 1)) }
                else { Write-Host ("step: target {0:N2} not reached in the next 3 frames (yaw: {1})" -f $to, (($next | ForEach-Object { '{0:N2}' -f $_.Yaw }) -join ', ')) }
            }
            elseif ($e.Raw -match '"event":"smooth_done","yaw":(-?[\d.]+),"ms":([\d.]+)') {
                Write-Host ("smooth: 45 deg done in {0} ms" -f $Matches[2])
            }
        }
    }
    [AimSpike]::Stop()
}
