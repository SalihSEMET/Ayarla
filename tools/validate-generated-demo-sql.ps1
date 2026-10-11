param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference = 'Stop'
# Syntax/model check only. No SQL connections or executable application host.
$taskRoot = Split-Path $PSScriptRoot -Parent
$taskTarget = [IO.Path]::GetFullPath($Path)
$taskAllowed = [IO.Path]::GetFullPath((Join-Path $taskRoot 'artifacts/demo-schema')) + [IO.Path]::DirectorySeparatorChar
if (-not $taskTarget.StartsWith($taskAllowed, [StringComparison]::OrdinalIgnoreCase) -or -not (Test-Path -LiteralPath $taskTarget -PathType Leaf)) {
    throw 'Select an existing generated SQL file under artifacts/demo-schema.'
}
$taskParserDll = Join-Path $taskRoot 'artifacts/tools/sqlpackage/.store/microsoft.sqlpackage/170.5.96/microsoft.sqlpackage/170.5.96/tools/net10.0/any/Microsoft.SqlServer.TransactSql.ScriptDom.dll'
if (-not (Test-Path -LiteralPath $taskParserDll)) { throw 'Install the documented private SqlPackage 170.5.96 tool first.' }
[void][Reflection.Assembly]::LoadFrom($taskParserDll)
$taskParser = [Microsoft.SqlServer.TransactSql.ScriptDom.TSql170Parser]::new($true)
$taskQueue = [Collections.Generic.Queue[string]]::new()
$taskQueue.Enqueue([IO.File]::ReadAllText($taskTarget))
$taskCount = 0
while ($taskQueue.Count -gt 0) {
    $taskScript = $taskQueue.Dequeue()
    $taskErrors = $null
    $taskReader = [IO.StringReader]::new($taskScript)
    try { $taskFragment = $taskParser.Parse($taskReader, [ref]$taskErrors) } finally { $taskReader.Dispose() }
    if ($taskErrors.Count -gt 0) {
        throw ('Generated SQL syntax errors: ' + (($taskErrors | ForEach-Object { "line $($_.Line): $($_.Message)" }) -join '; '))
    }
    $taskCount++
    # Validate nested batches and DDL templates, not just their outer strings.
    foreach ($taskToken in $taskFragment.ScriptTokenStream) {
        $taskText = $taskToken.Text
        if ($taskText -notmatch "^N?'" -or $taskToken.TokenType.ToString() -notmatch 'StringLiteral$') { continue }
        $taskLiteral = $taskText -replace "^N?'", '' -replace "'$", ''
        $taskLiteral = $taskLiteral.Replace("''", "'").Replace('__ROW_LIMIT__', '500')
        if ($taskLiteral -match '^\s*(?:--[^\r\n]*[\r\n]\s*)*(EXEC\s*\(|IF\s+|CREATE\s+|DROP\s+)') { $taskQueue.Enqueue($taskLiteral) }
    }
}
Write-Output "SQL syntax compilation succeeded for $taskCount outer/nested fragments. No database access was performed."
