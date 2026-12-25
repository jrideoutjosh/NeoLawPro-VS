# Run in PowerShell only against an isolated _test database, with test posting enabled.
# Commits one synthetic receipt; never run against a production listener.
param(
    [Parameter(Mandatory=$true)][long]$ClientId,
    [Parameter(Mandatory=$true)][long]$AttorneyId,
    [switch]$ConfirmTestPosting
)
$ErrorActionPreference = 'Stop'
if (-not $ConfirmTestPosting) { throw 'Explicit -ConfirmTestPosting is required.' }
if ($ClientId -le 0 -or $AttorneyId -le 0) { throw 'Positive test directory IDs required.' }
$base = 'http://127.0.0.1:8765'
$health = Invoke-RestMethod "$base/health/posting"
if ($health.status -ne 'ready' -or $health.testOnly -ne $true) { throw 'Test posting is not ready.' }
$key = [guid]::NewGuid().ToString()
$owner = 'POSTING-API-SYNTHETIC-TEST'
$snapshot = @{
    clientId=$ClientId; clientName='SYNTHETIC API TEST'; matterId=$null; matterText=''
    attorneyId=$AttorneyId; account='Trust'; purpose='Synthetic test advance'; allocationAmount=''
    method='Credit Card'; amount='$500.00'; reference='SYNTHETIC-AUTH-NOT-REAL'; thirdPartyName='SYNTHETIC PAYER'
    memo='TEST COPY ONLY'; allocations=@(); instruments=@()
}
$draft = @{key=$key; owner=$owner; status='in_progress'; snapshot=$snapshot} | ConvertTo-Json -Depth 30 -Compress
$saved = Invoke-RestMethod "$base/pos/drafts" -Method Put -ContentType 'application/json' -Body $draft
$post = @{key=$key; owner=$owner; expectedSnapshot=$snapshot} | ConvertTo-Json -Depth 30 -Compress
Write-Host "Test draft: $key / D-$($saved.number). If interrupted, look up this same key; do not run again blindly."
try {
    $first = Invoke-RestMethod "$base/pos/receipts/post" -Method Post -ContentType 'application/json' -Body $post
    $retry = Invoke-RestMethod "$base/pos/receipts/post" -Method Post -ContentType 'application/json' -Body $post
    $scope = [uri]::EscapeDataString($owner)
    $status = Invoke-RestMethod "$base/pos/receipts/by-draft/${key}?owner=$scope"
    if ($first.replayed -ne $false -or $retry.replayed -ne $true -or $first.receiptId -ne $retry.receiptId -or $first.receiptNumber -ne $retry.receiptNumber -or $status.status -ne 'posted' -or $status.receiptId -ne $first.receiptId) { throw 'Idempotency or lookup assertion failed.' }
    [pscustomobject]@{ DraftKey=$key; DraftNumber=$saved.number; ReceiptId=$first.receiptId; ReceiptNumber=$first.receiptNumber; RetrySameReceipt=$true; Status=$status.status; TestOnly=$true }
} catch {
    Write-Warning "Posting outcome may be uncertain. Query $base/pos/receipts/by-draft/${key}?owner=$owner before any new posting."
    throw
}
