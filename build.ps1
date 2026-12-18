param([switch]$Test, [string]$OutDir = 'bin', [string]$CSSRoot='')
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $fx 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw "Requires Windows x64 and .NET Framework 4.8" }
[void](New-Item -Path $OutDir -ItemType Directory -Force)
if (!(Test-Path -LiteralPath 'Core.zip' -PathType Leaf)) { & .\pack-core.ps1 }
if ($Test -and !$CSSRoot) { & .\pack-core.ps1 -FromCore }
if ((Get-FileHash Core.zip).Hash -ne (Get-Content Core.sha256 -Raw).Trim()) {throw 'Invalid embedded payload'}
if (!$CSSRoot -and $PSVersionTable.PSVersion.Major -ge 7 -and (Test-Path 'out-core\css\dotnet\dotnet.exe')) {$CSSRoot=(Resolve-Path 'out-core\css').Path}
$options = @('/r:System.Security.dll,System.IO.Compression.dll,System.IO.Compression.FileSystem.dll','/nologo','/optimize+','/langversion:5','/codepage:65001','/platform:x64',"/lib:$fx\WPF",'/r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll,System.Core.dll','/resource:Main.xaml,Main.xaml')
if($CSSRoot) {
    & .\roslyn.ps1 -Sources @('server\Game.cs','server\Bridge.cs','server\Channel.cs','server\Actions.cs') -OutputFile 'server\HideoutRoom.dll' -CSSRoot $CSSRoot
}
$options += '/resource:server\HideoutRoom.dll,HideoutRoom.dll'
$sources = @('Program.cs','Dialogs.cs','SteamScan.cs','Art.cs','Party.cs','BotArt.cs','BotView.cs','BotEngine.cs','BotPlan.cs','BotSession.cs','Stage.cs','Hud.cs','Link.cs','Live.cs','Bundle.cs','CommandBook.cs','Control.cs','server\Actions.cs')
$resources=@('/resource:Core.zip,Core.zip','/resource:Commands.txt,Commands.txt','/resource:Core.sha256,Core.sha256','/resource:LICENSE,LICENSE')
if ($Test) {
    if ($CSSRoot) {
        & .\roslyn.ps1 -Sources @('server\Game.cs','server\Bridge.cs','server\Channel.cs','server\Actions.cs','gametests\Tests.cs') -OutputFile 'gametests\Tests.dll' -CSSRoot $CSSRoot -Program
        & "$CSSRoot\dotnet\dotnet.exe" .\gametests\Tests.dll
        if ($LASTEXITCODE -ne 0) { throw 'Game rules validation failed.' }
        & .\gametests\RunSimulation.ps1 -CSSRoot $CSSRoot
        & .\ipctest\Test.ps1 -CSSRoot $CSSRoot
    }
    & $compiler @options /t:exe "/out:$OutDir\HudTests.exe" Hud.cs hudtest\Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'HUD compile failed.' }
    [void](New-Item -Path screens -ItemType Directory -Force)
    $hudExe=(Resolve-Path -LiteralPath "$OutDir\HudTests.exe").Path
    Push-Location -LiteralPath screens
    try {
        & $hudExe
        if ($LASTEXITCODE -ne 0) { throw 'HUD validation failed.' }
    } finally { Pop-Location }
    & $compiler @options /t:exe "/out:$OutDir\StageTests.exe" Bundle.cs Stage.cs stagetest\Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Stage compile failed.' }
    & "$OutDir\StageTests.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Stage validation failed.' }
    & $compiler @options /t:exe "/out:$OutDir\PlanTests.exe" Party.cs BotPlan.cs botplantest\Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Bot plan compile failed.' }
    & "$OutDir\PlanTests.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Bot plan validation failed.' }
    & $compiler @options /t:exe "/out:$OutDir\SessionTests.exe" Bundle.cs BotSession.cs sessiontest\Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Session compile failed.' }
    & "$OutDir\SessionTests.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Session validation failed.' }
    & $compiler @options /t:exe "/out:$OutDir\PartyTests.exe" Party.cs partytest\Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Party test compile failed.' }
    & "$OutDir\PartyTests.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Party validation failed.' }
    & $compiler @options /t:exe "/out:$OutDir\ScanTests.exe" SteamScan.cs scantest\Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Scan test compile failed.' }
    & "$OutDir\ScanTests.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Scanner validation failed.' }
    & $compiler @options /resource:Core.zip,Core.zip /t:exe "/out:$OutDir\BundleTests.exe" Bundle.cs bundletest\Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Deployment test compile failed.' }
    & "$OutDir\BundleTests.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Deployment validation failed.' }
    & $compiler @options @resources /t:exe /main:Hideout.Verify "/out:$OutDir\Tests.exe" @sources Verify.cs commandtest\Tests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Test compile failed.' }
    & "$OutDir\Tests.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Validation failed.' }
    & $compiler @options @resources /t:exe /main:Hideout.Fake "/out:$OutDir\Regression.exe" @sources regression\Desktop.cs
    if ($LASTEXITCODE -ne 0) {throw 'Regression compile failed.'}
    $checks=& "$OutDir\Regression.exe"
    $checks
    if ($LASTEXITCODE -ne 0 -or ($checks -match '^FAIL ') -or !($checks -match '^PASS watcher restored')) {throw 'Desktop regression failed.'}
    & $compiler @options @resources /t:exe /main:Hideout.Probe "/out:$OutDir\PathProbe.exe" regression\Paths.cs BotEngine.cs BotPlan.cs BotSession.cs Stage.cs Bundle.cs server\Actions.cs Party.cs
    if ($LASTEXITCODE -ne 0) {throw 'Path probe compile failed.'}
    & "$OutDir\PathProbe.exe"
    if ($LASTEXITCODE -ne 0) {throw 'Path regression failed.'}
}
if (Test-Path -LiteralPath 'Hideout.ico') { $options += '/win32icon:Hideout.ico' }
& $compiler @options @resources /t:winexe "/out:$OutDir\Hideout.exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Get-Item -LiteralPath "$OutDir\Hideout.exe" | Select-Object FullName,Length
} finally {
    Pop-Location
}
