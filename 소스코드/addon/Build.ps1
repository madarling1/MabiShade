param([Parameter(Mandatory=$true)][string]$ReShadeInclude)
$ErrorActionPreference='Stop'
$ReShadeInclude=(Resolve-Path -LiteralPath $ReShadeInclude).Path
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$vc=Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
$lines=& cmd.exe /d /c "call ""$vc"" >nul && set"
foreach($line in $lines){ if($line -match '^([A-Za-z_][^=]*)=(.*)$'){[Environment]::SetEnvironmentVariable($Matches[1], $Matches[2], 'Process')} }
Push-Location $PSScriptRoot
try {
function Invoke-NativeBuildStep([string]$tool,[string[]]$flags){ & $tool @flags; if($LASTEXITCODE){throw "$tool $flags"} }
Invoke-NativeBuildStep 'fxc.exe' @('/nologo','/O3','/T','vs_5_0','/E','MainVS','/Fh','MW_vs.h','/Vn','MW_vs','Tint.hlsl')
foreach($i in 1,2,4,8){Invoke-NativeBuildStep 'fxc.exe' @('/nologo','/O3','/T','ps_5_0','/E','MainPS','/D',"N=$i",'/Fh',"MW_ps$i.h",'/Vn',"MW_ps$i",'Tint.hlsl')}
$cl=@('/nologo','/std:c++17','/O2','/EHsc','/MT','/DNDEBUG','/utf-8',"/I$ReShadeInclude")
Invoke-NativeBuildStep 'cl.exe' ($cl+@('/LD','MabiWarning.cpp','/link','/OUT:MabiWarning.addon64','user32.lib','d3d11.lib','uuid.lib'))
}finally{Pop-Location}
