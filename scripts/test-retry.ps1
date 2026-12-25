<#
.SYNOPSIS
  Builds and runs tests for a release; a failed test gets one more try.

.DESCRIPTION
  release.yml and tool-release.yml run it. A test that fails is run once more by itself: it passes the second time -> the
  release goes on and a warning names it ("Passed on retry"); it fails again -> the release stops and an error names it.
  Both show on GitHub without signing in, and Helm's Deploy tool reads them.

  Only failed tests get the second try. Anything else stops the release at once: a build error, a crash or an error outside
  a test (clean-up, a background thread), a test project without results, or more than 20 failed tests.
  ci.yml does not use it: a test that fails now and then must stay red there, or nobody mends it.

.EXAMPLE
  ./scripts/test-retry.ps1 Helm.sln
#>
param(
  [Parameter(Mandatory)] [string] $Target,
  [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$most = 20
$results = Join-Path ([IO.Path]::GetTempPath()) "helm-tests-$([Guid]::NewGuid().ToString('N'))"

function Write-Note([string] $kind, [string] $title, [string] $text) {
  if ($text.Length -gt 500) { $text = $text.Substring(0, 500) + '...' }
  $text = $text.Trim() -replace '%', '%25' -replace "`r", '%0D' -replace "`n", '%0A'
  # Not Write-Output: a function's output is its result.
  Write-Host "::$kind title=${title}::$text"
}

# A finished run's files: its failed tests, and what went wrong outside a test.
function Read-Results([string] $folder) {
  $failed = @(); $outside = @(); $passed = @(); $files = 0
  foreach ($trx in Get-ChildItem $folder -Filter *.trx -Recurse -ErrorAction SilentlyContinue) {
    $files++
    $doc = New-Object Xml.XmlDocument
    $doc.Load($trx.FullName)
    $tests = @{}
    foreach ($t in $doc.GetElementsByTagName('UnitTest')) { $tests[$t.id] = $t.TestMethod }
    foreach ($r in $doc.GetElementsByTagName('UnitTestResult')) {
      if ($r.outcome -eq 'Passed') { $passed += $r.testName }
      if ($r.outcome -ne 'Failed') { continue }
      $method = $tests[$r.testId]
      $message = $r.GetElementsByTagName('Message') | Select-Object -First 1
      $failed += [pscustomobject]@{
        Name = $r.testName; Method = "$($method.className).$($method.name)"; Dll = $method.codeBase
        Message = $(if ($message) { $message.InnerText } else { '' })
      }
    }
    # The runner's own lines: "... [FAIL]" repeats a failed test; any other error is not a test's.
    foreach ($info in $doc.GetElementsByTagName('RunInfo')) {
      if ($info.outcome -eq 'Error' -and $info.InnerText -notmatch '\[FAIL\]\s*$') { $outside += $info.InnerText.Trim() }
    }
  }
  [pscustomobject]@{ Files = $files; Failed = $failed; Passed = $passed; Outside = $outside }
}

function Stop-Release([string[]] $reasons) {
  foreach ($r in $reasons | Select-Object -First 5) { Write-Note error 'Tests' $r }
  exit 1
}

dotnet build $Target --configuration $Configuration
if ($LASTEXITCODE -ne 0) { exit 1 }   # the compiler wrote its errors

# Every test project must leave a result file: one that did not run is not one that passed.
$projects = if ($Target -like '*.*proj') { @(Get-Item $Target) } else {
  $folder = Split-Path (Resolve-Path $Target) -Parent
  @(dotnet sln $Target list | Where-Object { $_ -like '*.csproj' } | ForEach-Object { Get-Item (Join-Path $folder $_) })
}
$projects = @($projects | Where-Object { (Get-Content $_.FullName -Raw) -match 'Microsoft\.NET\.Test\.Sdk' })
if ($projects.Count -eq 0) { Stop-Release "No test project in $Target." }

dotnet test $Target --configuration $Configuration --no-build --logger trx --results-directory "$results/1"
$code = $LASTEXITCODE
$first = Read-Results "$results/1"
if ($first.Files -lt $projects.Count) { Stop-Release "$($projects.Count - $first.Files) of $($projects.Count) test projects left no results." }
if ($code -eq 0) { exit 0 }

$failed = $first.Failed
if ($first.Outside.Count -gt 0 -or $failed.Count -eq 0 -or $failed.Count -gt $most) {
  foreach ($f in $failed | Select-Object -First 5) { Write-Note error 'Failed test' "$($f.Name): $($f.Message)" }
  if ($first.Outside.Count -gt 0) { Stop-Release $first.Outside }
  if ($failed.Count -gt $most) { Stop-Release "$($failed.Count) tests failed: too many to be chance, none was run again." }
  Stop-Release "dotnet test failed ($code) without a failed test."
}

Write-Host "--- $($failed.Count) failed: once more, by themselves ---"
$n = 0; $again = $true
foreach ($group in $failed | Group-Object Dll) {
  $n++
  $filter = ($group.Group.Method | Sort-Object -Unique | ForEach-Object { "FullyQualifiedName=$_" }) -join '|'
  dotnet test $group.Name --filter $filter --logger trx --results-directory "$results/2-$n" | Out-Host
  if ($LASTEXITCODE -ne 0) { $again = $false }
}
$retried = Get-ChildItem $results -Directory -Filter '2-*' | ForEach-Object { Read-Results $_.FullName }
$passed = @($retried | ForEach-Object { $_.Passed })
$still = @($failed | Where-Object { $passed -cnotcontains $_.Name })
foreach ($f in $failed | Where-Object { $passed -ccontains $_.Name } | Select-Object -First 10) { Write-Note warning 'Passed on retry' "$($f.Name)`nThe first time: $($f.Message)" }
foreach ($f in $still | Select-Object -First 10) { Write-Note error 'Failed test' "$($f.Name): $($f.Message)" }
if ($still.Count -gt 0) { exit 1 }
$outside = @($retried | ForEach-Object { $_.Outside })
if (-not $again) { Stop-Release $(if ($outside.Count -gt 0) { $outside } else { 'The second run failed without a failed test.' }) }
Write-Host "--- all $($failed.Count) passed the second time ---"
exit 0
