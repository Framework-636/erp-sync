# Measures how long a change in the stand-in ERP takes to show up in the cloud copy.
# Needs the API and the bridge running. Run from the repo folder:
#   .\scripts\measure-latency.ps1            5 measurements
#   .\scripts\measure-latency.ps1 -Runs 10   10 measurements
param([int]$Runs = 5)

# The sa password, from the same .env file docker compose uses.
$line = Get-Content .env | Where-Object { $_ -like 'MSSQL_SA_PASSWORD=*' }
if (-not $line) { throw "MSSQL_SA_PASSWORD not found in .env. Run this from the repo folder." }
$password = $line.Substring('MSSQL_SA_PASSWORD='.Length)

# Runs one query inside the SQL Server container. -h -1 hides column headers, -W trims spaces,
# and SET NOCOUNT ON hides "(1 rows affected)", so the output is just the value.
function Invoke-Sql([string]$Database, [string]$Query) {
    docker exec erp-sync-sql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P $password -C -d $Database -h -1 -W -Q "SET NOCOUNT ON; $Query"
}

$results = @()
for ($i = 1; $i -le $Runs; $i++) {
    # Pick a random stock row, and a quantity no real row will have, so we know when it's ours.
    $row = (Invoke-Sql 'ErpStandIn' "SELECT TOP 1 ItemCode + '|' + WarehouseCode FROM ItemWarehouse ORDER BY NEWID()" | Select-Object -First 1).Trim()
    $item, $warehouse = $row.Split('|')
    $marker = Get-Random -Minimum 900000 -Maximum 999999

    # Change the ERP and start the clock.
    Invoke-Sql 'ErpStandIn' "UPDATE ItemWarehouse SET QuantityOnHand = $marker WHERE ItemCode = N'$item' AND WarehouseCode = N'$warehouse'" | Out-Null
    $clock = [Diagnostics.Stopwatch]::StartNew()

    # Check the cloud copy about twice a second until the new quantity is there (give up after 60 s).
    $found = $false
    while ($clock.Elapsed.TotalSeconds -lt 60) {
        $count = (Invoke-Sql 'ErpSyncCloud' "SELECT COUNT(*) FROM ItemWarehouse WHERE ItemCode = N'$item' AND WarehouseCode = N'$warehouse' AND QuantityOnHand = $marker" | Select-Object -First 1).Trim()
        if ($count -eq '1') { $found = $true; break }
        Start-Sleep -Milliseconds 300
    }
    $clock.Stop()

    $seconds = [math]::Round($clock.Elapsed.TotalSeconds, 1)
    if ($found) {
        Write-Host ("Run {0}: {1} {2} set to {3}, in the cloud after {4} s" -f $i, $item, $warehouse, $marker, $seconds)
        $results += $seconds
    } else {
        Write-Host ("Run {0}: {1} {2} NOT in the cloud after 60 s. Are the API and bridge running?" -f $i, $item, $warehouse) -ForegroundColor Red
    }

    # Wait a random 1-15 s, so each run lands at a different point in the bridge's 15-second cycle.
    if ($i -lt $Runs) { Start-Sleep -Seconds (Get-Random -Minimum 1 -Maximum 16) }
}

if ($results.Count -gt 0) {
    $stats = $results | Measure-Object -Minimum -Maximum -Average
    Write-Host ""
    Write-Host ("{0} of {1} runs arrived. Fastest {2} s, average {3} s, slowest {4} s." -f `
        $results.Count, $Runs, $stats.Minimum, [math]::Round($stats.Average, 1), $stats.Maximum)
    if ($results.Count -eq $Runs -and $stats.Maximum -lt 30) {
        Write-Host "PASS: every change reached the cloud in under 30 seconds." -ForegroundColor Green
    } else {
        Write-Host "FAIL: a change took 30 seconds or more, or never arrived." -ForegroundColor Red
    }
}
