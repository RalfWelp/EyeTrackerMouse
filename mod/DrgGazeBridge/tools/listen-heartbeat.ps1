# Test receiver for stage D0: prints the DrgGazeBridge heartbeats that arrive on
# UDP 127.0.0.1:47322. Stop with Ctrl+C. Heimdall must not be listening on the
# same port at the same time.
param(
    [int]$Port = 47322
)

$endpoint = New-Object System.Net.IPEndPoint([System.Net.IPAddress]::Loopback, $Port)
$client = New-Object System.Net.Sockets.UdpClient($endpoint)
Write-Host "Listening on 127.0.0.1:$Port ... (Ctrl+C to stop)"
try {
    while ($true) {
        $remote = New-Object System.Net.IPEndPoint([System.Net.IPAddress]::Any, 0)
        $bytes = $client.Receive([ref]$remote)
        $text = [System.Text.Encoding]::UTF8.GetString($bytes)
        Write-Host ("{0:HH:mm:ss.fff}  {1}" -f (Get-Date), $text)
    }
}
finally {
    $client.Close()
}
