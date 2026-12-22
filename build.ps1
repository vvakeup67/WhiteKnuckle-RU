param([Parameter(Mandatory=$true)][string]$Zip,[Parameter(Mandatory=$true)][string]$Out)
$ErrorActionPreference='Stop'
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$payload=(Resolve-Path -LiteralPath $Zip).Path
$digest=(Get-FileHash -LiteralPath $payload -Algorithm SHA256).Hash
$temp=[System.IO.Path]::GetTempFileName()
try {
    Set-Content -LiteralPath $temp -Encoding ASCII -Value ('static class Payload { public const string Digest="'+$digest+'"; }')
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /r:System.IO.Compression.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/resource:$payload,Payload.zip" "/out:$Out" "$PSScriptRoot\src\Setup.cs" $temp
    if($LASTEXITCODE -ne 0){throw 'Build failed'}
} finally {
    Remove-Item -LiteralPath $temp
}
