$ErrorActionPreference='Stop'
$fx='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$cs=Join-Path (Split-Path -Parent (Get-Command dotnet.exe).Source) ('sdk\'+(dotnet --version)+'\Roslyn\bincore\csc.dll')
$refs=@('mscorlib','System','System.Core','Microsoft.CSharp','System.Drawing','System.Windows.Forms','System.Xml','System.Xaml','WPF\PresentationCore','WPF\PresentationFramework','WPF\WindowsBase')|ForEach-Object {"/r:$fx\$_.dll"}
Push-Location $PSScriptRoot
try{
& ..\tray\Bake.exe ..\tray\lee_seoyun.ttf Setup.xaml TextMasks.bin
if($LASTEXITCODE){throw 'setup labels'}
$flags=@('/resource:TextMasks.bin,TextMasks.bin','/nologo','/nostdlib','/codepage:65001','/langversion:latest','/optimize+','/platform:x64','/win32icon:..\tray\Tray.ico','/win32manifest:Setup.manifest','/resource:..\tray\Tray.ico,Tray.ico','/resource:Setup.xaml,Setup.xaml','/resource:..\addon\ReShade-LICENSE.md,ReShadeLicense','/resource:..\addon\MabiWarning.addon64,MabiWarning.addon64','/resource:..\addon\MabiWarning.fx,MabiWarning.fx','/resource:..\tray\MabiShade.exe,MabiShade.exe')
$files=@('..\tray\BitmapLabel.cs','..\tray\Masks.cs','Files.cs','Runtime.cs','Install.cs','Interface.cs')
& dotnet $cs @flags @refs /target:winexe /out:MabiShadeSetup.exe /resource:..\tray\AppFont.g.resources,MabiShadeSetup.g.resources @files
if($LASTEXITCODE){throw 'Installer compile'}
Get-FileHash -LiteralPath .\MabiShadeSetup.exe|Select-Object -ExpandProperty Hash
}finally{Pop-Location}
