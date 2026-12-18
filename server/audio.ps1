param([string]$Operation = "state", [string]$DeviceName = "")
$ErrorActionPreference = "Stop"
Add-Type -Path (Join-Path $PSScriptRoot "AudioControl.cs")
switch ($Operation) {
  "state" {
    $mic = $null; $sound = $null; $output = $null
    try { $mic = [AudioControl]::Muted(1) } catch {}
    try { $sound = [AudioControl]::Muted(0) } catch {}
    try { $output = [AudioControl]::Output() } catch {}
    @{ micMuted = $mic; soundMuted = $sound; output = $output } | ConvertTo-Json -Compress
  }
  "mic" { [AudioControl]::Toggle(1) }
  "sound" { [AudioControl]::Toggle(0) }
  "up" { [AudioControl]::ChangeVolume(0.06) }
  "down" { [AudioControl]::ChangeVolume(-0.06) }
  "output" { [AudioControl]::SetOutput($DeviceName) }
}
