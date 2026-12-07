param(
    [Parameter(Mandatory)] [int] $Shard,
    [Parameter(Mandatory)] [int] $ShardCount,
    [switch] $Propose
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$manifestFile = Join-Path $root '.github/offline-cohorts.json'
$expectedProject = 'route4me-csharp-sdk/Route4MeSdkV5UnitTest/Route4MeSdkV5UnitTest.csproj'

function Assert-CaseResult($Id, $Results, $ExpectedCount) {
    if ($Results.Count -eq 0) { throw "$Id selected zero cases." }
    if ($null -ne $ExpectedCount -and $Results.Count -ne $ExpectedCount) {
        throw "$Id selected $($Results.Count) cases. Expected $ExpectedCount."
    }
    $nonPassing = @($Results | Where-Object { $_.GetAttribute('outcome') -ne 'Passed' })
    if ($nonPassing.Count) { throw "$Id has $($nonPassing.Count) non-passing cases, including skips." }
}

function Get-ManifestMap($Rows) {
    $map = @{}
    foreach ($row in $Rows) {
        if ([string]::IsNullOrWhiteSpace($row.id) -or $map.ContainsKey($row.id)) {
            throw 'Every cohort must have a unique ID.'
        }
        $map[$row.id] = $row
    }
    return $map
}

if ($ShardCount -lt 1 -or $Shard -lt 0 -or $Shard -ge $ShardCount) { throw 'Invalid shard index.' }
if ([string]::IsNullOrWhiteSpace($env:RUNNER_TEMP)) { throw 'A hosted runner temporary directory is required.' }

$planOutput = & (Join-Path $PSScriptRoot 'offline-cohort-plan.ps1')
$plan = @($planOutput | ConvertFrom-Json | Sort-Object id)
if ($plan.Count -eq 0) { throw 'The workflow reconciliation found no offline test cohorts.' }
$planMap = Get-ManifestMap $plan

$baseline = @{}
if (-not $Propose) {
    if (-not (Test-Path -LiteralPath $manifestFile -PathType Leaf)) { throw 'The offline cohort manifest is missing.' }
    $manifest = Get-Content -LiteralPath $manifestFile -Raw | ConvertFrom-Json
    if ($manifest.version -ne 1) { throw 'Unsupported offline cohort manifest version.' }
    $baseline = Get-ManifestMap $manifest.cohorts
    if ($planMap.Count -ne $baseline.Count) { throw 'The manifest and focused workflow cohort counts differ.' }
    foreach ($cohort in $plan) {
        $entry = $baseline[$cohort.id]
        if ($null -eq $entry -or $entry.sourceWorkflow -cne $cohort.sourceWorkflow -or
            $entry.filter -cne $cohort.filter -or
            $entry.project -cne $cohort.project -or $entry.framework -cne $cohort.framework) {
            throw "The focused workflow changed for $($cohort.id). Update the reviewed cohort manifest."
        }
        if (($entry.expected -isnot [int] -and $entry.expected -isnot [long]) -or $entry.expected -lt 1) {
            throw "Missing positive expected test count for $($cohort.id)."
        }
    }
}

$resultsRoot = Join-Path $env:RUNNER_TEMP ('offline-cohorts-' + $Shard)
New-Item -ItemType Directory -Path $resultsRoot -ErrorAction Stop | Out-Null
$completed = [System.Collections.Generic.List[object]]::new()
$failed = [System.Collections.Generic.List[string]]::new()

# This runs after restore/build. The test processes can use local fixture servers.
$env:ROUTE4ME_API_KEY = ''
$env:ROUTE4ME_TELEMATICS_CONNECTION_TOKEN = ''
$env:HTTP_PROXY = 'http://127.0.0.1:9'
$env:HTTPS_PROXY = 'http://127.0.0.1:9'
$env:ALL_PROXY = 'http://127.0.0.1:9'
$env:NO_PROXY = 'localhost,127.0.0.1,::1'
$blockAddresses = @('0.0.0.1-126.255.255.255', '128.0.0.0-255.255.255.255',
                    '::2-ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff')
$programs = @((Get-Command dotnet -CommandType Application).Source)
foreach ($folder in @('Route4MeSDKTest/bin/Release', 'Route4MeSdkV5UnitTest/bin/Release')) {
    $bin = Join-Path $root ('route4me-csharp-sdk/' + $folder)
    if (Test-Path -LiteralPath $bin -PathType Container) {
        $programs += @(Get-ChildItem -LiteralPath $bin -Recurse -File -Filter '*.exe' | ForEach-Object FullName)
    }
}
$rules = [System.Collections.Generic.List[string]]::new()
$changedProfiles = [System.Collections.Generic.List[string]]::new()

Push-Location -LiteralPath $root
try {
    foreach ($profile in (Get-NetFirewallProfile | Where-Object Enabled -ne 'True')) {
        Set-NetFirewallProfile -Profile $profile.Name -Enabled True
        $changedProfiles.Add($profile.Name)
    }
    foreach ($program in ($programs | Sort-Object -Unique)) {
        $name = 'Route4MeOffline-' + [Guid]::NewGuid().ToString()
        New-NetFirewallRule -Name $name -DisplayName $name -Direction Outbound -Action Block -Program $program -RemoteAddress $blockAddresses -Profile Any | Out-Null
        $rules.Add($name)
    }
    for ($index = $Shard; $index -lt $plan.Count; $index += $ShardCount) {
        $cohort = $plan[$index]
        $selector = 'FullyQualifiedName[~=](?:Route4MeSdkV5UnitTest[.][A-Za-z0-9_.]+|ContactScheduleJsonTests)'
        if ($cohort.project -cne $expectedProject -or $cohort.framework -cne 'netcoreapp3.1' -or
            $cohort.id -cnotmatch '^[a-z0-9-]+$' -or $cohort.filter -cnotmatch "^$selector(?:[|]$selector)*$") {
            throw "Unexpected project, runtime or selector in $($cohort.id)."
        }
        $folder = Join-Path $resultsRoot $cohort.id
        New-Item -ItemType Directory -Path $folder | Out-Null
        $log = Join-Path $folder 'vstest.log'
        & dotnet test $cohort.project --configuration Release --framework $cohort.framework --no-restore --no-build --filter $cohort.filter --results-directory $folder --logger 'trx;LogFileName=results.trx' *> $log
        $testExit = $LASTEXITCODE
        try {
            if ($testExit -ne 0) { throw "$($cohort.id) test runner exited with code $testExit." }
            [xml]$report = Get-Content -LiteralPath (Join-Path $folder 'results.trx') -Raw
            $rows = @($report.SelectNodes("//*[local-name()='UnitTestResult']"))
            $expected = if ($Propose) { $null } else { $baseline[$cohort.id].expected }
            Assert-CaseResult $cohort.id $rows $expected
            $completed.Add([ordered]@{
                id = $cohort.id
                sourceWorkflow = $cohort.sourceWorkflow
                project = $cohort.project
                framework = $cohort.framework
                filter = $cohort.filter
                expected = $rows.Count
            })
            Write-Host "$($cohort.id) passed $($rows.Count) cases."
        }
        catch {
            Write-Warning $_.Exception.Message
            $failed.Add($cohort.id)
        }
    }
}
finally {
    foreach ($name in $rules) { Remove-NetFirewallRule -Name $name -ErrorAction Continue }
    foreach ($profile in $changedProfiles) { Set-NetFirewallProfile -Profile $profile -Enabled False -ErrorAction Continue }
    Pop-Location
}

$outputFile = Join-Path $resultsRoot 'cohorts.json'
ConvertTo-Json -InputObject @($completed.ToArray()) -Depth 6 | Set-Content -LiteralPath $outputFile
$summary = "Offline cohort shard $($Shard + 1)/$ShardCount passed $($completed.Count) cohorts and marked $($failed.Count) failed."
Write-Host $summary
if ($env:GITHUB_STEP_SUMMARY) {
    $table = @(
        $summary
        ''
        '| Cohort | Result | Cases |'
        '| --- | --- | ---: |'
        foreach ($cohort in $completed) { "| $($cohort.id) | Passed | $($cohort.expected) |" }
        foreach ($id in $failed) { "| $id | Failed | |" }
    )
    Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value $table
}
if ($failed.Count) { throw ('Failed offline cohorts: ' + ($failed -join ', ')) }
