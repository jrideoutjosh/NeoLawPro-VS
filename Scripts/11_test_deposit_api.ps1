# Explicitly groups two EXISTING synthetic instruments in the isolated test copy.
# Save RequestKey and use the identical inputs on any retry.
param(
    [Parameter(Mandatory=$true)][guid]$RequestKey,
    [Parameter(Mandatory=$true)][long]$CashReceiptId,
    [Parameter(Mandatory=$true)][long]$CheckReceiptId,
    [int]$CashLineNo=1,
    [int]$CheckLineNo=1,
    [Parameter(Mandatory=$true)][string]$DepositDate,
    [switch]$ConfirmTestGrouping
)
$ErrorActionPreference='Stop'
if (-not $ConfirmTestGrouping -or $RequestKey -eq [guid]::Empty) { throw 'Explicit confirmation and nonempty request key required.' }
if ($CashReceiptId -le 0 -or $CheckReceiptId -le 0 -or $CashLineNo -le 0 -or $CheckLineNo -le 0) { throw 'Invalid instrument IDs.' }
$null=[datetime]::ParseExact($DepositDate,'yyyy-MM-dd',[Globalization.CultureInfo]::InvariantCulture)
$base='http://127.0.0.1:8765'
$health=Invoke-RestMethod "$base/health/posting"
if ($health.status -ne 'ready' -or $health.testOnly -ne $true) { throw 'Test service not ready.' }
$key=$RequestKey.ToString()
$body=@{requestKey=$key;fund='Trust';depositDate=$DepositDate;reference='API SMOKE TEST';workstationUser='DEPOSIT-API-SYNTHETIC-TEST';selection=@(@{receiptId=$CashReceiptId;lineNo=$CashLineNo},@{receiptId=$CheckReceiptId;lineNo=$CheckLineNo})} | ConvertTo-Json -Depth 10 -Compress
Write-Host "Deposit request key: $key. Keep the same key and body on retry."
try {
    $first=Invoke-RestMethod "$base/pos/deposits/finalize" -Method Post -ContentType 'application/json' -Body $body
    $retry=Invoke-RestMethod "$base/pos/deposits/finalize" -Method Post -ContentType 'application/json' -Body $body
    $doc=Invoke-RestMethod "$base/pos/deposits/by-key/$key"
    if ($first.testOnly -ne $true -or $retry.testOnly -ne $true -or $doc.testOnly -ne $true -or $first.status -ne 'prepared' -or $retry.replayed -ne $true -or $first.groupId -ne $retry.groupId -or $doc.groupId -ne $first.groupId -or $doc.fund -ne 'Trust' -or $doc.instrumentCount -ne 2) { throw 'Group confirmation failed.' }
    $cash=@($doc.items | Where-Object { $_.receiptId -eq $CashReceiptId -and $_.lineNo -eq $CashLineNo -and $_.method -eq 'Cash' })
    $check=@($doc.items | Where-Object { $_.receiptId -eq $CheckReceiptId -and $_.lineNo -eq $CheckLineNo -and $_.method -eq 'Check' })
    if ($cash.Count -ne 1 -or $check.Count -ne 1 -or [decimal]$doc.total -ne ([decimal]$cash[0].amount + [decimal]$check[0].amount)) { throw 'Itemization does not match expected test instruments.' }
    [pscustomobject]@{RequestKey=$key;GroupId=$doc.groupId;Status=$doc.status;CashTotal=$doc.cashTotal;CheckTotal=$doc.checkTotal;Total=$doc.total;InstrumentCount=$doc.instrumentCount;RetrySameGroup=$true;TestOnly=$true}
} catch {
    Write-Warning "Outcome may be uncertain. Look up $base/pos/deposits/by-key/$key or retry the identical request; do not generate a new key blindly."
    throw
}
