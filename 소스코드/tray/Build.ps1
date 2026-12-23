$ErrorActionPreference='Stop'
$fx='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$cs=Join-Path (Split-Path -Parent (Get-Command dotnet.exe).Source) ('sdk\'+(dotnet --version)+'\Roslyn\bincore\csc.dll')
$refs=@('mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Xml','System.Xaml','WPF\PresentationCore','WPF\PresentationFramework','WPF\WindowsBase')|ForEach-Object {"/r:$fx\$_.dll"}; Push-Location $PSScriptRoot
try {
& dotnet $cs /nologo /nostdlib /target:exe /optimize+ /platform:x64 /out:MakeIcon.exe @refs IconBuilder.cs; if($LASTEXITCODE){throw 'icon compile'}; & .\MakeIcon.exe; if($LASTEXITCODE){throw 'icon build'}; 
$writer=[System.Resources.ResourceWriter]::new((Join-Path $PWD 'AppFont.g.resources'))
$fontStream=[IO.File]::OpenRead((Join-Path $PWD 'lee_seoyun.ttf'))
try {
    $writer.AddResource('fonts/lee_seoyun.ttf',$fontStream,$false)
    $writer.Generate()
} finally {
    $writer.Dispose()
    $fontStream.Dispose()
}
& dotnet $cs /nologo /nostdlib /codepage:65001 /langversion:latest /optimize+ /platform:x64 /target:exe /define:BAKE /out:Bake.exe @refs Bake.cs Masks.cs
if($LASTEXITCODE){throw 'font bake compile'}
& .\Bake.exe lee_seoyun.ttf Panel.xaml TextMasks.bin
if($LASTEXITCODE){throw 'font bake'}
$sources=@('App.cs','Masks.cs','BitmapLabel.cs','Panel.cs','Settings.cs','Sample.cs','Wheel.cs')
$flags=@('/nologo','/nostdlib','/codepage:65001','/langversion:latest','/optimize+','/platform:x64','/win32icon:Tray.ico','/win32manifest:Tray.manifest','/resource:TextMasks.bin,TextMasks.bin','/resource:Tray.ico,Tray.ico','/resource:Panel.xaml,Panel.xaml')
& dotnet $cs @flags @refs /target:winexe /resource:AppFont.g.resources,MabiShade.g.resources /out:MabiShade.exe @sources
if($LASTEXITCODE){throw 'App compilation'}

} finally { Pop-Location }

