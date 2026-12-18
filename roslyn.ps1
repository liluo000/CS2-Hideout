param([string[]]$Sources, [string]$OutputFile='server\test.dll', [switch]$Program,
    [string]$CSSRoot=$env:CS2_CSSROOT)
$ErrorActionPreference='Stop'
if(!$CSSRoot){throw 'Supply -CSSRoot or set CS2_CSSROOT to the counterstrikesharp directory.'}
Push-Location -LiteralPath $PSScriptRoot
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $runtime=(Get-ChildItem -LiteralPath "$CSSRoot\dotnet\shared\Microsoft.NETCore.App" -Directory | Where-Object Name -like '10.*' | Sort-Object Name -Descending | Select-Object -First 1).FullName
    $files=@(Get-ChildItem "$runtime\*.dll";Get-Item "$CSSRoot\api\CounterStrikeSharp.API.dll";Get-ChildItem "$CSSRoot\api\Microsoft.Extensions.*.dll"; Get-ChildItem "$CSSRoot\shared\*\*.dll")
    $refs=[System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($file in $files) {
        try { [void][System.Reflection.AssemblyName]::GetAssemblyName($file.FullName) } catch { continue }
        $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file.FullName))
    }
    $trees=[System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Threading; global using System.Threading.Tasks; global using System.Net.Http;"))
    foreach ($source in $Sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-Content -LiteralPath $source -Raw),$null,$source))
    }
    $kind=if($Program){[Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication}else{[Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary}
    $opt=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new($kind).WithNullableContextOptions([Microsoft.CodeAnalysis.NullableContextOptions]::Enable).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithDeterministic($true).WithAllowUnsafe($true)
    $c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create([System.IO.Path]::GetFileNameWithoutExtension($OutputFile),$trees,$refs,$opt)
    $stream=[System.IO.MemoryStream]::new()
    $r=$c.Emit($stream)
    $r.Diagnostics | Where-Object Severity -in 'Warning','Error' | ForEach-Object { $_.ToString() }
    if (!$r.Success) {throw 'Compile failed'}
    $full=Join-Path $PSScriptRoot $OutputFile
    [IO.File]::WriteAllBytes($full,$stream.ToArray())
    if ($Program) {
        [IO.File]::WriteAllText([IO.Path]::ChangeExtension($full,'runtimeconfig.json'),'{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    }
    "Compiled $OutputFile ($($stream.Length))"
} finally {Pop-Location}

