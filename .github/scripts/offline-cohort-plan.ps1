# This planner is for hosted CI only. It reads syntax; it never executes workflow run blocks.
# Success emits exactly one JSON array string. Any unsupported test invocation terminates
# before emitting a partial plan. Specialized workflows are invoked by the caller separately.
[CmdletBinding()]
param(
    [string]$RepositoryRoot = (Join-Path $PSScriptRoot '../..')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$specializedWorkflows = @(
    'pooled-connection-lifetime.yml',
    'legacy-telematics-connection-mutations.yml',
    'legacy-telematics-registration-example.yml',
    'telematics-connections-list.yml',
    'v5-route-read-examples.yml',
    'public-route-contracts.yml',
    'fast-file-paths.yml'
)
$allowedProject = 'route4me-csharp-sdk/Route4MeSdkV5UnitTest/Route4MeSdkV5UnitTest.csproj'
$testTextPattern = '(?i)\bdotnet[ \t]+test\b'
$dotnetTextPattern = '(?i)\bdotnet\b'

function Get-ValueAst {
    param([System.Management.Automation.Language.Ast]$Node)
    while ($true) {
        if ($Node -is [System.Management.Automation.Language.StatementBlockAst] -and $Node.Statements.Count -eq 1) {
            $Node = $Node.Statements[0]
        } elseif ($Node -is [System.Management.Automation.Language.PipelineAst] -and $Node.PipelineElements.Count -eq 1) {
            $Node = $Node.PipelineElements[0]
        } elseif ($Node -is [System.Management.Automation.Language.CommandExpressionAst]) {
            $Node = $Node.Expression
        } else {
            return $Node
        }
    }
}

function Get-LexicalAssignment {
    param($ScriptAst, [string]$Name, [int]$Before)
    $assignments = @($ScriptAst.FindAll({
        param($node)
        $node -is [System.Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left -is [System.Management.Automation.Language.VariableExpressionAst] -and
        $node.Left.VariablePath.UserPath -ieq $Name -and $node.Extent.StartOffset -lt $Before
    }, $true) | Sort-Object { $_.Extent.StartOffset })
    if ($assignments.Count -eq 0) { throw "No lexical string assignment for variable $Name." }
    $assignment = $assignments[-1]
    if ($assignment.Parent -ne $ScriptAst.EndBlock -or $assignment.Operator -ne 'Equals') {
        throw "Variable $Name is not assigned by a simple top-level statement."
    }
    return $assignment
}

function Resolve-StaticString {
    param($Node, $ScriptAst, [int]$Before, [string]$Workflow, [int]$Depth = 0)
    if ($Depth -gt 12) { throw 'Static string reference depth exceeded.' }
    $Node = Get-ValueAst $Node
    if ($Node -is [System.Management.Automation.Language.StringConstantExpressionAst]) {
        return $Node.Value
    }
    if ($Node -is [System.Management.Automation.Language.ExpandableStringExpressionAst]) {
        # No subexpressions, escape processing, environment expansion or general evaluation.
        if ($Node.Extent.Text.Contains([string][char]96)) { throw 'Escaped expandable filters are unsupported.' }
        foreach ($nested in $Node.NestedExpressions) {
            if ($nested -isnot [System.Management.Automation.Language.VariableExpressionAst]) {
                throw 'Only lexical variables are permitted in expandable filters.'
            }
        }
        $value = $Node.Value
        $references = [regex]::Matches($value, '\$(?:\{(?<name>[A-Za-z_][A-Za-z0-9_]*)\}|(?<name>[A-Za-z_][A-Za-z0-9_]*))')
        for ($index = $references.Count - 1; $index -ge 0; $index--) {
            $reference = $references[$index]
            $assignment = Get-LexicalAssignment $ScriptAst $reference.Groups['name'].Value $Before
            $replacement = Resolve-StaticString $assignment.Right $ScriptAst $assignment.Extent.StartOffset $Workflow ($Depth + 1)
            $value = $value.Remove($reference.Index, $reference.Length).Insert($reference.Index, $replacement)
        }
        if ($value.Contains('$')) { throw 'Unresolved variable in filter.' }
        return $value
    }
    if ($Node -is [System.Management.Automation.Language.VariableExpressionAst]) {
        $name = $Node.VariablePath.UserPath
        if ($name -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$') { throw 'Only local lexical filter variables are supported.' }
        $assignment = Get-LexicalAssignment $ScriptAst $name $Before
        if ($Workflow -ceq 'device-license-verification.yml' -and $name -ceq 'filter') {
            $expression = $assignment.Right.Extent.Text.Trim()
            if ($expression -cnotmatch '^\(\$expected\.Keys\s*\|\s*ForEach-Object\s*\{\s*"FullyQualifiedName~\$_"\s*\}\s*\)\s*-join\s*''\|''$') {
                throw 'The device-license filter expression changed; review it explicitly.'
            }
            $expectedAssignment = Get-LexicalAssignment $ScriptAst 'expected' $assignment.Extent.StartOffset
            $table = Get-ValueAst $expectedAssignment.Right
            if ($table -isnot [System.Management.Automation.Language.HashtableAst] -or $table.KeyValuePairs.Count -ne 3) {
                throw 'Expected the three literal device-license suite declarations.'
            }
            $required = @(
                'Route4MeSdkV5UnitTest.DeviceLicenseVerificationTests',
                'Route4MeSdkV5UnitTest.LegacyAccountGeofenceTests',
                'Route4MeSdkV5UnitTest.PostCancellationLifetimeTests'
            )
            $keys = @()
            foreach ($pair in $table.KeyValuePairs) {
                if ($pair.Item1 -isnot [System.Management.Automation.Language.StringConstantExpressionAst]) {
                    throw 'Device-license suite keys must be literal strings.'
                }
                $key = $pair.Item1.Value
                $count = Get-ValueAst $pair.Item2
                if ($required -cnotcontains $key -or $keys -ccontains $key -or
                    $count -isnot [System.Management.Automation.Language.ConstantExpressionAst] -or
                    $count.Value -isnot [int] -or $count.Value -le 0) {
                    throw 'Unexpected device-license suite declaration.'
                }
                $keys += $key
            }
            return (($keys | ForEach-Object { 'FullyQualifiedName~' + $_ }) -join '|')
        }
        return Resolve-StaticString $assignment.Right $ScriptAst $assignment.Extent.StartOffset $Workflow ($Depth + 1)
    }
    throw 'Filter is not a supported lexical string expression.'
}

function Get-TestCommands {
    param([string]$Script, [string]$Workflow)
    $tokens = $null
    $parseErrors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseInput($Script, [ref]$tokens, [ref]$parseErrors)
    if ($parseErrors.Count -ne 0) { throw "Cannot inspect PowerShell syntax in $Workflow." }
    $dotnetCommands = @($ast.FindAll({
        param($node)
        $node -is [System.Management.Automation.Language.CommandAst] -and
        $node.GetCommandName() -imatch '(?:^|[\\/])dotnet(?:\.exe)?$'
    }, $true) | Sort-Object { $_.Extent.StartOffset })
    $commands = [System.Collections.Generic.List[object]]::new()
    $dotnetLines = [System.Collections.Generic.HashSet[int]]::new()
    foreach ($dotnetCommand in $dotnetCommands) {
        if ($dotnetCommand.CommandElements.Count -lt 2 -or
            $dotnetCommand.CommandElements[1] -isnot [System.Management.Automation.Language.StringConstantExpressionAst]) {
            throw "Dynamic dotnet verbs are unsupported in $Workflow."
        }
        for ($line = $dotnetCommand.Extent.StartLineNumber; $line -le $dotnetCommand.Extent.EndLineNumber; $line++) {
            [void]$dotnetLines.Add($line)
        }
        if ($dotnetCommand.CommandElements[1].Value -ieq 'test') { $commands.Add($dotnetCommand) }
    }
    $scriptLines = $Script -split '\r?\n'
    $candidateLines = @()
    for ($index = 0; $index -lt $scriptLines.Count; $index++) {
        if ($scriptLines[$index] -match '^\s*#') { continue }
        if ($scriptLines[$index] -match $dotnetTextPattern -and -not $dotnetLines.Contains($index + 1)) {
            throw "Unrecognized dotnet command text in $Workflow."
        }
        if ($scriptLines[$index] -match $testTextPattern) { $candidateLines += ($index + 1) }
    }
    if ($commands.Count -ne $candidateLines.Count) { throw "Unrecognized dotnet test syntax in $Workflow." }
    foreach ($command in $commands) {
        $pipeline = $command.Parent
        if ($command.InvocationOperator -ne 'Unknown' -or $command.Redirections.Count -ne 0 -or
            $pipeline -isnot [System.Management.Automation.Language.PipelineAst] -or
            $pipeline.PipelineElements.Count -ne 1 -or $pipeline.Parent -ne $ast.EndBlock -or
            $command.Extent.StartLineNumber -ne $command.Extent.EndLineNumber -or
            $candidateLines -notcontains $command.Extent.StartLineNumber -or
            $command.Extent.Text -cnotmatch '^dotnet[ \t]+test[ \t]+\$env:TEST_PROJECT(?:[ \t]|$)' -or
            $scriptLines[$command.Extent.StartLineNumber - 1].Trim() -cne $command.Extent.Text) {
            throw "Only standalone single-line dotnet test commands are supported in $Workflow."
        }
        $parts = $command.CommandElements
        if ($parts.Count -lt 3 -or $parts[2] -isnot [System.Management.Automation.Language.VariableExpressionAst] -or
            $parts[2].VariablePath.UserPath -cne 'env:TEST_PROJECT') {
            throw "Unexpected test project expression in $Workflow."
        }
        $framework = $null
        $filter = $null
        $seen = @{}
        for ($index = 3; $index -lt $parts.Count; $index++) {
            $option = $parts[$index].Extent.Text
            if ($seen.ContainsKey($option)) { throw "Duplicate test option in $Workflow." }
            $seen[$option] = $true
            if ($option -cin @('--no-restore', '--no-build')) { continue }
            if ($option -cnotin @('--configuration', '--framework', '--filter', '--results-directory', '--logger')) {
                throw "Unsupported test option in $Workflow."
            }
            $index++
            if ($index -ge $parts.Count) { throw "Missing test option value in $Workflow." }
            $argument = $parts[$index]
            switch -CaseSensitive ($option) {
                '--configuration' {
                    if ($argument -isnot [System.Management.Automation.Language.StringConstantExpressionAst] -or $argument.Value -cne 'Release') {
                        throw "Only Release test configuration is supported in $Workflow."
                    }
                }
                '--framework' {
                    if ($argument -isnot [System.Management.Automation.Language.StringConstantExpressionAst] -or $argument.Value -cne 'netcoreapp3.1') {
                        throw "Unsupported test framework in $Workflow."
                    }
                    $framework = $argument.Value
                }
                '--filter' {
                    $filter = Resolve-StaticString $argument $ast $command.Extent.StartOffset $Workflow
                }
                default {
                    if ($argument -isnot [System.Management.Automation.Language.StringConstantExpressionAst] -and
                        $argument -isnot [System.Management.Automation.Language.ExpandableStringExpressionAst] -and
                        $argument -isnot [System.Management.Automation.Language.VariableExpressionAst]) {
                        throw "Unsupported result-output argument in $Workflow."
                    }
                }
            }
        }
        if ($null -eq $framework -or [string]::IsNullOrEmpty($filter)) { throw "Unfiltered or incomplete test command in $Workflow." }
        $clauses = $filter.Split('|')
        foreach ($clause in $clauses) {
            if ($clause -cnotmatch '^FullyQualifiedName[~=](?:Route4MeSdkV5UnitTest\.[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*|ContactScheduleJsonTests)$') {
                throw "Unsupported fully qualified test filter in $Workflow."
            }
        }
        if (@($clauses | Select-Object -Unique).Count -ne $clauses.Count) { throw "Duplicate filter clause in $Workflow." }
        [pscustomobject]@{ framework = $framework; filter = $filter }
    }
}

$root = [System.IO.Path]::GetFullPath($RepositoryRoot)
$workflowDirectory = Join-Path $root '.github/workflows'
if (-not [System.IO.Directory]::Exists($workflowDirectory) -or -not [System.IO.File]::Exists((Join-Path $root $allowedProject))) {
    throw 'Expected the public C# checkout and its approved offline test project.'
}
$groups = [System.Collections.Generic.List[object]]::new()
$ids = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
$files = @(Get-ChildItem -LiteralPath $workflowDirectory -File | Where-Object { $_.Extension -cin @('.yml', '.yaml') } | Sort-Object Name)
foreach ($file in $files) {
    if ($specializedWorkflows -ccontains $file.Name) { continue }
    $lines = [System.IO.File]::ReadAllLines($file.FullName)
    $handled = [System.Collections.Generic.HashSet[int]]::new()
    $runs = [System.Collections.Generic.List[string]]::new()
    for ($index = 0; $index -lt $lines.Length; $index++) {
        if ($lines[$index] -cnotmatch '^(?<indent> *)(?:- +)?run:\s*(?<value>.*)$') { continue }
        $indent = $Matches['indent'].Length
        $value = $Matches['value']
        if ($value -match '^[|>]') {
            $end = $index + 1
            while ($end -lt $lines.Length -and
                ([string]::IsNullOrWhiteSpace($lines[$end]) -or ([regex]::Match($lines[$end], '^ *')).Length -gt $indent)) { $end++ }
            $block = @()
            $contentIndent = $null
            for ($line = $index + 1; $line -lt $end; $line++) {
                if (-not [string]::IsNullOrWhiteSpace($lines[$line])) {
                    $width = ([regex]::Match($lines[$line], '^ *')).Length
                    if ($null -eq $contentIndent -or $width -lt $contentIndent) { $contentIndent = $width }
                }
            }
            for ($line = $index + 1; $line -lt $end; $line++) {
                $block += $(if ([string]::IsNullOrWhiteSpace($lines[$line])) { '' } else { $lines[$line].Substring($contentIndent) })
                [void]$handled.Add($line)
            }
            $script = $block -join "`n"
            if ($value -cnotmatch '^\|[-+]?$' -and $script -match $dotnetTextPattern) {
                throw "Unsupported run-block scalar syntax in $($file.Name)."
            }
            $runs.Add($script)
            $index = $end - 1
        } elseif ($value -notmatch '^[>|]') {
            $runs.Add($value)
            [void]$handled.Add($index)
        }
    }
    for ($index = 0; $index -lt $lines.Length; $index++) {
        if ($lines[$index] -notmatch '^\s*#' -and $lines[$index] -match $testTextPattern -and -not $handled.Contains($index)) {
            throw "Test invocation outside a supported literal run block in $($file.Name)."
        }
    }
    $invocations = @()
    foreach ($run in $runs) {
        if ($run -match $dotnetTextPattern) { $invocations += @(Get-TestCommands $run $file.Name) }
    }
    if ($invocations.Count -eq 0) { continue }
    $projectDeclarations = @($lines | Where-Object { $_ -match '^\s*TEST_PROJECT:\s*' })
    if ($projectDeclarations.Count -eq 0) { throw "Missing TEST_PROJECT declaration in $($file.Name)." }
    foreach ($declaration in $projectDeclarations) {
        $project = ($declaration -replace '^\s*TEST_PROJECT:\s*', '').Trim()
        if ($project.Length -ge 2 -and (($project[0] -eq '"' -and $project[-1] -eq '"') -or ($project[0] -eq "'" -and $project[-1] -eq "'"))) {
            $project = $project.Substring(1, $project.Length - 2)
        }
        if ($project -cne $allowedProject) { throw "Unapproved TEST_PROJECT in $($file.Name)." }
    }
    if ($file.BaseName -cnotmatch '^[a-z0-9][a-z0-9-]*$') { throw 'Unsupported workflow basename.' }
    for ($index = 0; $index -lt $invocations.Count; $index++) {
        $id = '{0}-{1}' -f $file.BaseName, ($index + 1)
        if (-not $ids.Add($id)) { throw 'Duplicate cohort identifier.' }
        $groups.Add([pscustomobject][ordered]@{
            id = $id
            sourceWorkflow = '.github/workflows/' + $file.Name
            project = $allowedProject
            framework = $invocations[$index].framework
            filter = $invocations[$index].filter
        })
    }
}
if ($groups.Count -eq 0) { throw 'No supported offline cohorts were found.' }
ConvertTo-Json -InputObject $groups.ToArray() -Depth 5 -Compress
