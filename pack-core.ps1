param([string]$Archive = "$env:USERPROFILE\Downloads\CS2BotImprover.zip",[switch]$FromCore)
$ErrorActionPreference = 'Stop'
$Archive = [IO.Path]::GetFullPath($Archive)
$expected = '8f6013be680236e47ff984e85ca9f6d06224e9f6cde2a293df7296639028b515'
if($FromCore) {
    $Archive=Join-Path $PSScriptRoot 'Core.zip'
    $expected=(Get-Content (Join-Path $PSScriptRoot 'Core.sha256') -Raw).Trim()
}
if (!(Test-Path -LiteralPath $Archive -PathType Leaf) -or (Get-FileHash -LiteralPath $Archive).Hash -ne $expected) {
    throw 'Supply -Archive <path> for the original CS2BotImprover.zip from https://github.com/ed0ard/CS2-Bot-Improver/releases/tag/v1.4.10 (Windows).'
}
Push-Location $PSScriptRoot
try {
    if (!(Test-Path -LiteralPath 'upstream' -PathType Container)) {
        if (!(Test-Path -LiteralPath 'upstream-sources.zip' -PathType Leaf)) {throw 'Missing module sources.'}
        [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $PSScriptRoot 'upstream-sources.zip'),(Join-Path $PSScriptRoot 'upstream'))
    }
    $inputZip=[IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        $modules='BotState','BotAimImprover','BotBuy','NadeSystem','BotRandomizer','RoundDamageRecap'
        $build='out-core'
        $cache=Join-Path $PSScriptRoot "$build\css"
        [void](New-Item -Path $cache -ItemType Directory -Force)
        $refs='addons/counterstrikesharp/'
        foreach($entry in $inputZip.Entries) {
            if ($entry.FullName -notmatch '^addons/counterstrikesharp/(api|dotnet|shared)/.+[^/]$') {continue}
            $dest=Join-Path $cache $entry.FullName.Substring($refs.Length)
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$dest,$true)
        }
        $replace=@{}
        foreach($mod in $modules) {
            $sources=@(Get-ChildItem "upstream\$mod" -Filter *.cs -Recurse -File | Where-Object FullName -NotMatch '\\(obj|bin|tools|dist)\\' | Resolve-Path -Relative | Sort-Object)
            & .\roslyn.ps1 -Sources $sources -OutputFile "$build\$mod.dll" -CSSRoot $cache
            $replace["$($refs)plugins/$mod/$mod.dll"]=Join-Path $PSScriptRoot "$build\$mod.dll"
        }
        $target=Join-Path $PSScriptRoot "out-core\core-$([guid]::NewGuid().ToString('N')).zip"
        $zip=[IO.Compression.ZipFile]::Open($target,[IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach($entry in $inputZip.Entries) {
                $name=$entry.FullName
                if ($name.EndsWith('/') -or $name -notmatch '^(addons/.+|overrides/((Low|Medium|High)/)?botprofile\.vpk)$' -or
                    $name -match '(\.pdb$|(^|/)Panel(\.exe)?$|(^|/)\.\./)') {continue}
                $item=$zip.CreateEntry($name,[IO.Compression.CompressionLevel]::Optimal)
                $item.LastWriteTime=$entry.LastWriteTime
                if($replace.ContainsKey($name)) {
                    $src=[IO.File]::OpenRead($replace[$name])
                    $replace.Remove($name)
                } else { $src=$entry.Open() }
                $dst=$item.Open()
                try { $src.CopyTo($dst) } finally { $dst.Dispose(); $src.Dispose() }
            }
            if($replace.Count){throw 'Incomplete plugin package.'}
        } finally { $zip.Dispose() }
    } finally { $inputZip.Dispose() }
    [IO.File]::Move($target,(Join-Path $PSScriptRoot 'Core.zip'),$true)
    (Get-FileHash Core.zip).Hash | Set-Content Core.sha256 -Encoding ascii
    Get-FileHash Core.zip
} finally { Pop-Location }
