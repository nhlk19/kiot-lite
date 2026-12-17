param(
  [Parameter(Mandatory = $true)]
  [string]$TargetPath
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $TargetPath)) {
  Write-Error "TargetPath not found: $TargetPath"
  exit 2
}

$sqlFiles = Get-ChildItem -Path $TargetPath -Filter "*.sql" -Recurse | Sort-Object FullName
if (-not $sqlFiles -or $sqlFiles.Count -eq 0) {
  Write-Error "No .sql files found in: $TargetPath"
  exit 2
}

$errors = New-Object System.Collections.Generic.List[string]
$warnings = New-Object System.Collections.Generic.List[string]

$allTextBuilder = New-Object System.Text.StringBuilder

foreach ($file in $sqlFiles) {
  $lines = Get-Content -LiteralPath $file.FullName -Encoding UTF8
  for ($i = 0; $i -lt $lines.Count; $i++) {
    $lineNo = $i + 1
    $line = $lines[$i]
    # Strip SQL single-line comments before checking types
    $codeOnly = ($line -replace '--.*$', '')
    [void]$allTextBuilder.AppendLine($codeOnly)

    if ($codeOnly -match '\b(FLOAT|FLOAT4|FLOAT8|REAL|DOUBLE\s+PRECISION)\b') {
      $errors.Add("$($file.Name):$lineNo - Disallowed floating-point type found ('$($Matches[0])'). Use NUMERIC/DECIMAL instead.")
    }
  }
}

$fullSql = $allTextBuilder.ToString()

$requiredTokens = @(
  @{ Pattern = 'CREATE\s+EXTENSION\s+IF\s+NOT\s+EXISTS\s+(?:"?unaccent"?|public\.unaccent)'; Label = 'Extension unaccent' },
  @{ Pattern = 'CREATE\s+EXTENSION\s+IF\s+NOT\s+EXISTS\s+(?:"?pg_trgm"?|public\.pg_trgm)'; Label = 'Extension pg_trgm' },
  @{ Pattern = 'gin_trgm_ops'; Label = 'GIN pg_trgm search index (gin_trgm_ops)' },
  @{ Pattern = 'document_sequences'; Label = 'Table document_sequences' },
  @{ Pattern = 'on_hand_qty\s*>=\s*reserved_qty'; Label = 'CHECK constraint on_hand_qty >= reserved_qty' },
  @{ Pattern = 'credit_balance\s*>=\s*0'; Label = 'CHECK constraint credit_balance >= 0' }
)

foreach ($req in $requiredTokens) {
  if ($fullSql -notmatch $req.Pattern) {
    $warnings.Add("Missing expected SDD construct across SQL files: $($req.Label)")
  }
}

Write-Host "Scanned $($sqlFiles.Count) SQL file(s) in $TargetPath"

if ($warnings.Count -gt 0) {
  Write-Host "`nWARNINGS ($($warnings.Count)):" -ForegroundColor Yellow
  foreach ($w in $warnings) { Write-Host "  [WARN] $w" -ForegroundColor Yellow }
}

if ($errors.Count -gt 0) {
  Write-Host "`nERRORS ($($errors.Count)):" -ForegroundColor Red
  foreach ($e in $errors) { Write-Host "  [ERR]  $e" -ForegroundColor Red }
  exit 1
}

Write-Host "`nPASS: No forbidden floating-point types found." -ForegroundColor Green
exit 0
