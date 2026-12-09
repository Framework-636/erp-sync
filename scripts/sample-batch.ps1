# Posts one hand-made batch to the running API. Change the numbers and run it again to see updates.
$body = @'
{
  "table": "ItemWarehouse",
  "revision": 4,
  "changes": [
    {
      "kind": "Update",
      "key": { "ItemCode": "TEST-1", "WarehouseCode": "MAIN" },
      "values": {
        "ItemCode": "TEST-1",
        "WarehouseCode": "MAIN",
        "QuantityOnHand": 7,
        "QuantityOnSalesOrder": 0,
        "QuantityOnPurchaseOrder": 0,
        "QuantityBackordered": 0,
        "ReorderPoint": 5
      }
    }
  ]
}
'@

Invoke-RestMethod -Method Post -Uri http://localhost:5147/api/ingest -ContentType 'application/json' -Body $body
