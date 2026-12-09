# Posts one hand-made, signed batch to the running API. Change the numbers and run it again to see updates.
#   .\scripts\sample-batch.ps1             signed: should be accepted
#   .\scripts\sample-batch.ps1 -Unsigned   no signature headers: should get 401
#   .\scripts\sample-batch.ps1 -Tamper     signed, then the body is changed: should get 401
param(
    [switch]$Unsigned,
    [switch]$Tamper
)

$body = @'
{
  "table": "ItemWarehouse",
  "revision": 5,
  "changes": [
    {
      "kind": "Update",
      "key": { "ItemCode": "TEST-1", "WarehouseCode": "MAIN" },
      "values": {
        "ItemCode": "TEST-1",
        "WarehouseCode": "MAIN",
        "QuantityOnHand": 8,
        "QuantityOnSalesOrder": 0,
        "QuantityOnPurchaseOrder": 0,
        "QuantityBackordered": 0,
        "ReorderPoint": 5
      }
    }
  ]
}
'@

# Read the same secret the API uses, from the API's user secrets.
$line = dotnet user-secrets list --project src/ErpSync.Api | Where-Object { $_ -like 'Signing:Secret = *' }
if (-not $line) { throw "Signing:Secret isn't set for src/ErpSync.Api. See the #34 guide." }
$secret = $line.Substring('Signing:Secret = '.Length)

# Sign exactly like RequestSigner.cs: HMAC-SHA512 of "<timestamp>\n<body bytes>", as uppercase hex.
$timestamp = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
$bodyBytes = [Text.Encoding]::UTF8.GetBytes($body)
$message = [byte[]]([Text.Encoding]::UTF8.GetBytes("$timestamp`n") + $bodyBytes)
$hmac = [System.Security.Cryptography.HMACSHA512]::new([Text.Encoding]::UTF8.GetBytes($secret))
$signature = ($hmac.ComputeHash($message) | ForEach-Object { $_.ToString('X2') }) -join ''

if ($Tamper) {
    # Change the quantity after signing, like someone editing the request on the way.
    $bodyBytes = [Text.Encoding]::UTF8.GetBytes($body.Replace('"QuantityOnHand": 8', '"QuantityOnHand": 9999'))
}

$headers = @{}
if (-not $Unsigned) {
    $headers['X-ErpSync-Timestamp'] = "$timestamp"
    $headers['X-ErpSync-Signature'] = $signature
}

Invoke-RestMethod -Method Post -Uri http://localhost:5147/api/ingest -ContentType 'application/json' -Headers $headers -Body $bodyBytes
