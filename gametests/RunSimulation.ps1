param([string]$CSSRoot = $env:CS2_CSSROOT)
$ErrorActionPreference='Stop'
if (!$CSSRoot){throw 'Supply -CSSRoot.'}
$name = 'Simulation-' + [Guid]::NewGuid().ToString('N')
$sources = @('server\Game.cs','server\Channel.cs','server\Actions.cs','server\Bridge.cs','gametests\Engine.sim','gametests\RosterQA.sim','gametests\Continuity.sim','gametests\RosterExtra.sim')
try {
    & "$PSScriptRoot\..\roslyn.ps1" -CSSRoot $CSSRoot -Sources $sources -OutputFile "gametests\$name.dll" -Program |
        Where-Object { $_ -notmatch ': warning CS0436:' }
    # Only this isolated test process reads the flag. No CS2 or Steam invocation.
    & "$CSSRoot\dotnet\dotnet.exe" "$PSScriptRoot\$name.dll" -insecure
    if ($LASTEXITCODE -ne 0) {throw "Simulation failed, exit code $LASTEXITCODE"}
} finally {
    Remove-Item -LiteralPath "$PSScriptRoot\$name.dll","$PSScriptRoot\$name.runtimeconfig.json" -ErrorAction SilentlyContinue
}
