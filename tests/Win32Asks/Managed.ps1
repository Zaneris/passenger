$ErrorActionPreference = 'Stop'
$out = New-Object System.Collections.ArrayList
function Say($s) { [void]$out.Add($s) }
foreach ($c in 'Win32_OperatingSystem','Win32_ComputerSystem','Win32_Processor','Win32_PhysicalMemory','Win32_LogicalDisk','Win32_DiskDrive','Win32_Process','Win32_VideoController','Win32_NetworkAdapterConfiguration','Win32_NetworkAdapter','Win32_PerfFormattedData_PerfOS_Processor','Win32_BIOS','Win32_BaseBoard','Win32_ComputerSystemProduct') {
  try {
    $s = New-Object System.Management.ManagementObjectSearcher("SELECT * FROM $c"); $n = 0; $first = $null
    foreach ($o in $s.Get()) { if ($n -eq 0) { $first = $o }; $n++ }
    Say "== $c, $(if ($n -eq 0) {'none'} elseif ($n -eq 1) {'one'} else {'several'})"
    if ($first -ne $null) {
      foreach ($p in $first.Properties) { Say "$c.$($p.Name) = $($p.Type)$(if ($p.IsArray) {'[]'}) $(if ($p.Value -eq $null) {'empty'} else { $p.Value.GetType().Name })" }
      Say "$c written = $(if ($first.ToString() -match '^\\\\.+\\root\\cimv2:') { 'its path, keyed by ' + (($first.ClassPath.ClassName) + ' ' + (($first.Path.RelativePath -replace '=.*?(,|$)', '=, ') )) } else { $first.ToString() })"
    }
  } catch { Say "$c failed = $($_.Exception.GetType().Name)" }
}
function Ask($name, [scriptblock]$b) { try { $r = & $b; Say "$name = $r" } catch { $e = $_.Exception; while ($e.InnerException -and -not ($e -is [System.Management.ManagementException])) { $e = $e.InnerException }; $code = if ($e -is [System.Management.ManagementException]) { $e.ErrorCode } else { '' }; Say "$name = $($e.GetType().Name) $code" } }
function Count($q, $ns) { $s = if ($ns) { New-Object System.Management.ManagementObjectSearcher($ns, $q) } else { New-Object System.Management.ManagementObjectSearcher($q) }; $k = 0; foreach ($o in $s.Get()) { $k++ }; $k }
Ask 'a class that is not there' { Count 'SELECT * FROM Win32_Nothing' }
Ask 'a question that is none' { Count 'SELEKT * FROM Win32_Processor' }
Ask 'a property that is not there' { Count 'SELECT Nothing FROM Win32_Processor' }
Ask 'another namespace' { Count 'SELECT * FROM Win32_Processor' 'root\nothing' }
Ask 'the namespace written out' { Count 'SELECT * FROM Win32_OperatingSystem' 'root\CIMV2' }
Ask 'the namespace with the machine' { Count 'SELECT * FROM Win32_OperatingSystem' '\\.\root\cimv2' }
Ask 'other letters' { Count 'select caption from win32_operatingsystem' }
Ask 'named properties alone' { $s = New-Object System.Management.ManagementObjectSearcher('SELECT Name, caption FROM Win32_LogicalDisk'); foreach ($o in $s.Get()) { return (($o.Properties | % { $_.Name }) -join ' ') } }
Ask 'where a number' { Count 'SELECT * FROM Win32_LogicalDisk WHERE DriveType=3' }
Ask 'where a text' { Count "SELECT * FROM Win32_LogicalDisk WHERE DeviceID = 'c:'" }
Ask 'where a text in the other quotes' { Count 'SELECT * FROM Win32_LogicalDisk WHERE DeviceID = "C:"' }
Ask 'where like' { Count "SELECT * FROM Win32_LogicalDisk WHERE DeviceID LIKE 'C%'" }
Ask 'where two' { Count "SELECT * FROM Win32_LogicalDisk WHERE DriveType=3 AND DeviceID='C:'" }
Ask 'where one or the other' { Count "SELECT * FROM Win32_LogicalDisk WHERE DeviceID='C:' OR DeviceID='Q:'" }
Ask 'where not' { Count "SELECT * FROM Win32_LogicalDisk WHERE NOT DeviceID='C:'" }
Ask 'where true' { (Count 'SELECT * FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=TRUE') -gt 0 }
Ask 'where none' { Count "SELECT * FROM Win32_LogicalDisk WHERE DeviceID='Q:'" }
Ask 'where a property that is not there' { Count "SELECT * FROM Win32_LogicalDisk WHERE Nothing='Q:'" }
Ask 'a value that is not there' { $s = New-Object System.Management.ManagementObjectSearcher('SELECT * FROM Win32_OperatingSystem'); foreach ($o in $s.Get()) { return $o.GetPropertyValue('Nothing') } }
Ask 'a value not asked for' { $s = New-Object System.Management.ManagementObjectSearcher('SELECT Caption FROM Win32_OperatingSystem'); foreach ($o in $s.Get()) { return $o.GetPropertyValue('Version') } }
Ask 'one by its path' { (New-Object System.Management.ManagementObject("win32_logicaldisk.deviceid='c:'")).GetPropertyValue('DeviceID') }
Ask 'one by its path that is not there' { (New-Object System.Management.ManagementObject("Win32_LogicalDisk.DeviceID='Q:'")).GetPropertyValue('DeviceID') }
Ask 'one by its path in quotes' { (New-Object System.Management.ManagementObject('Win32_LogicalDisk.DeviceID="C:"')).Path.RelativePath }
Ask 'a class by its name' { (New-Object System.Management.ManagementClass('Win32_LogicalDisk')).GetInstances().Count -gt 0 }
Ask 'a class of none' { (New-Object System.Management.ManagementClass('Win32_Nothing')).GetInstances().Count }
Ask 'a moment written' { [bool]((New-Object System.Management.ManagementObjectSearcher('SELECT LastBootUpTime FROM Win32_OperatingSystem')).Get() | % { $_.LastBootUpTime -match '^\d{14}\.\d{6}[+-]\d{3}$' }) }
Ask "how much memory there is" { foreach ($o in (New-Object System.Management.ManagementObjectSearcher("SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem")).Get()) { return [bool]([uint64]$o.TotalVisibleMemorySize -gt 1000000 -and $o.FreePhysicalMemory -le $o.TotalVisibleMemorySize) } }
Ask "the memory in bytes" { foreach ($o in (New-Object System.Management.ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem")).Get()) { return [bool]([uint64]$o.TotalPhysicalMemory -gt 1000000000) } }
Ask "a processor's name and its load" { foreach ($o in (New-Object System.Management.ManagementObjectSearcher("SELECT * FROM Win32_Processor")).Get()) { return [bool]($o.Name.Length -gt 0 -and ($o.LoadPercentage -eq $null -or $o.LoadPercentage -le 100) -and $o.NumberOfLogicalProcessors -gt 0) } }
Ask "a drive's room" { foreach ($o in (New-Object System.Management.ManagementObjectSearcher("SELECT * FROM Win32_LogicalDisk WHERE DeviceID='C:'")).Get()) { return [bool]([uint64]$o.Size -gt 0 -and $o.FreeSpace -le $o.Size -and $o.FileSystem.Length -gt 0) } }
Ask "this program among all" { foreach ($o in (New-Object System.Management.ManagementObjectSearcher("SELECT * FROM Win32_Process WHERE ProcessId=$PID")).Get()) { return [bool]($o.Name.Length -gt 0 -and $o.ParentProcessId -gt 0 -and $o.WorkingSetSize -gt 0 -and [System.IO.File]::Exists($o.ExecutablePath)) } }
Ask "a connection's addresses" { foreach ($o in (New-Object System.Management.ManagementObjectSearcher("SELECT * FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=TRUE")).Get()) { return [bool]($o.IPAddress.Length -eq $o.IPSubnet.Length) } }
Ask "when it began" { foreach ($o in (New-Object System.Management.ManagementObjectSearcher("SELECT * FROM Win32_OperatingSystem")).Get()) { return [bool]([System.Management.ManagementDateTimeConverter]::ToDateTime($o.LastBootUpTime) -lt (Get-Date)) } }
Ask "all processors together" { foreach ($o in (New-Object System.Management.ManagementObjectSearcher("SELECT * FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'")).Get()) { return [bool]($o.PercentProcessorTime -le 100 -and $o.PercentIdleTime -le 100) } }
Ask "the machine's name" { foreach ($o in (New-Object System.Management.ManagementObjectSearcher("SELECT * FROM Win32_ComputerSystem")).Get()) { return [bool]($o.Name -eq [Environment]::MachineName) } }
$out | Out-File -Encoding utf8 $args[0]
