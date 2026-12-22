<#
Measures DeskBot's CPU use as a percentage of ONE core (the budget is < 2 % while idle)
and its working set. Same quantity as the average of "\Process(DeskBot)\% Processor Time",
but read from the process itself, so it also works on Windows in other languages.

  .\tools\measure-cpu.ps1              # leave the mouse still
  .\tools\measure-cpu.ps1 -Seconds 60  # move the mouse the whole time for the tracking figure
#>
param([int]$Seconds = 60)

$p = Get-Process -Name DeskBot -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { Write-Error 'DeskBot is not running.'; exit 1 }

Write-Host "Measuring for $Seconds s..."
$clock = [Diagnostics.Stopwatch]::StartNew()
$before = $p.TotalProcessorTime
Start-Sleep -Seconds $Seconds
$p.Refresh()
$used = ($p.TotalProcessorTime - $before).TotalSeconds
'CPU: {0:N2} % of one core    Working set: {1:N0} MB' -f (100 * $used / $clock.Elapsed.TotalSeconds), ($p.WorkingSet64 / 1MB)
