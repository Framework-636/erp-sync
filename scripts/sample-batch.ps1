# Posts one hand-made batch to the running API. Change the numbers and run it again to see updates.
$body = @'
{
  "table": "ItemWarehouse",
  "revision": 2,
  "changes": [
    {
      "kind": "Delete",
      "key": { "ItemCode": "TEST-1", "WarehouseCode": "MAIN" },
      "values": null
    }
  ]
}
'@

Invoke-RestMethod -Method Post -Uri http://localhost:5147/api/ingest -ContentType 'application/json' -Body $body
