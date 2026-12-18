param([string]$CSSRoot=$env:CS2_CSSROOT)
$ErrorActionPreference='Stop'
if ([string]::IsNullOrWhiteSpace($CSSRoot)) {
    $steam=Get-ItemPropertyValue -LiteralPath 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction SilentlyContinue
    if ($steam) {
        $libraries=@($steam)
        $manifest=Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $manifest -PathType Leaf) {
            foreach ($line in (Get-Content -LiteralPath $manifest)) {
                if ($line -match '^\s*"path"\s*"([A-Za-z]:[\\/][^"]*)"') {
                    $libraries += $Matches[1].Replace('\\','\')
                }
            }
        }
        foreach ($library in $libraries) {
            $candidate=Join-Path $library 'steamapps\common\Counter-Strike Global Offensive\game\csgo\addons\counterstrikesharp'
            if (Test-Path -LiteralPath "$candidate\dotnet\dotnet.exe" -PathType Leaf) { $CSSRoot=$candidate; break }
        }
    }
}
if (!$CSSRoot -or !(Test-Path -LiteralPath "$CSSRoot\dotnet\dotnet.exe" -PathType Leaf)) {
    throw 'Specify -CSSRoot pointing to the installed CounterStrikeSharp directory.'
}
$CSSRoot=(Resolve-Path -LiteralPath $CSSRoot).Path
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    & .\roslyn.ps1 -Sources @('server\Channel.cs','server\Actions.cs','ipctest\Host.cs') -OutputFile 'ipctest\Host.dll' -Program -CSSRoot $CSSRoot
    $fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    & "$fx\csc.exe" /nologo /langversion:5 /platform:x64 /optimize+ /target:exe /codepage:65001 /out:ipctest\Client.exe ipctest\Client.cs ipctest\DesktopChecks.cs Link.cs BotPlan.cs Party.cs
    if ($LASTEXITCODE -ne 0) { throw 'Client compile failed.' }
    & .\ipctest\Client.exe "$CSSRoot\dotnet\dotnet.exe"
    if ($LASTEXITCODE -ne 0) { throw 'IPC test failed.' }
} finally { Pop-Location }
