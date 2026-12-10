param([string]$Output = (Join-Path $PSScriptRoot 'Moss Desktop Pet.exe'))
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
}
$source = Join-Path $PSScriptRoot 'MossPet.cs'
$assets = Join-Path $PSScriptRoot 'assets'
$icon = Join-Path $assets 'moss.ico'
$poses = 0..13 | ForEach-Object { "/resource:$(Join-Path $assets "pose-$_.png"),moss.$_.png" }
& $compiler /nologo /optimize+ /target:winexe /platform:anycpu "/out:$Output" "/win32icon:$icon" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll "/resource:$icon,moss.ico" @poses $source
if ($LASTEXITCODE -ne 0) { throw "Moss build failed with exit code $LASTEXITCODE." }
