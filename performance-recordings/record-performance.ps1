param([string]$Out, [int]$Seconds = 600, [int]$Interval = 5)
$ErrorActionPreference = 'SilentlyContinue'
"time,cpu_total_pct,cpu_max_core_pct,clock_ghz,cpu_temp_c,avail_ram_mb,commit_pct,pages_in_sec,hard_faults_sec,game_ram_gb,game_commit_gb,game_cpu_pct,gpu3d_pct,vram_mb,disk_busy_pct" | Set-Content $Out -Encoding utf8
$cores = (Get-CimInstance Win32_ComputerSystem).NumberOfLogicalProcessors
$end = (Get-Date).AddSeconds($Seconds)
while ((Get-Date) -lt $end) {
  $p = Get-Process Cities2 -ErrorAction SilentlyContinue
  if (-not $p) { "$(Get-Date -f HH:mm:ss),game not running" | Add-Content $Out; Start-Sleep $Interval; continue }
  $ctr = @('\Processor(*)\% Processor Time','\Processor Information(_Total)\% Processor Performance',
           '\Memory\Available MBytes','\Memory\% Committed Bytes In Use','\Memory\Pages Input/sec','\Memory\Pages/sec',
           "\Process(Cities2)\% Processor Time",'\PhysicalDisk(_Total)\% Disk Time',
           "\GPU Engine(pid_$($p.Id)*engtype_3d)\Utilization Percentage",'\GPU Adapter Memory(*)\Dedicated Usage',
           '\Thermal Zone Information(*)\Temperature')
  $s = (Get-Counter $ctr -SampleInterval 1 -MaxSamples 1).CounterSamples
  $core = $s | Where-Object { $_.Path -like '*\processor(*' -and $_.InstanceName -ne '_total' }
  $tot  = ($s | Where-Object { $_.Path -like '*\processor(_total)*' }).CookedValue
  $perf = ($s | Where-Object { $_.Path -like '*processor performance*' }).CookedValue
  $temp = ($s | Where-Object { $_.Path -like '*thermal zone*' } | Measure-Object CookedValue -Maximum).Maximum
  $gpu  = ($s | Where-Object { $_.Path -like '*gpu engine*' } | Measure-Object CookedValue -Sum).Sum
  $vram = ($s | Where-Object { $_.Path -like '*dedicated usage*' } | Measure-Object CookedValue -Maximum).Maximum
  $g = { param($pat) ($s | Where-Object { $_.Path -like $pat }).CookedValue }
  $row = '{0},{1:F0},{2:F0},{3:F2},{4},{5:F0},{6:F0},{7:F0},{8:F0},{9:F2},{10:F2},{11:F0},{12:F0},{13:F0},{14:F0}' -f `
    (Get-Date -f HH:mm:ss), $tot, ($core | Measure-Object CookedValue -Maximum).Maximum, (3.2*$perf/100),
    $(if ($temp) { '{0:F0}' -f ($temp - 273.15) } else { '' }),
    (& $g '*available mbytes'), (& $g '*committed bytes in use'), (& $g '*pages input/sec'), (& $g '*\pages/sec'),
    ($p.WorkingSet64/1GB), ($p.PrivateMemorySize64/1GB), ((& $g '*process(cities2)*')/$cores), $gpu, ($vram/1MB), (& $g '*disk time')
  $row -replace ',,', ',,' | Add-Content $Out
  Start-Sleep ([Math]::Max(0, $Interval - 1))
}
"done" | Add-Content $Out

