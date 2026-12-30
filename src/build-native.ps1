# C++ parçalarını derler. Visual Studio C++ araçları ve Windows SDK gerekir.
$ErrorActionPreference = 'Stop'
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Visual Studio C++ araçları bulunamadı.' }
$env:PATH += ";$(Split-Path $vswhere)"
$common = '/nologo /utf-8 /std:c++20 /EHsc /MT /O2 /W4 /WX /external:anglebrackets /external:W0 /wd4702 /DUNICODE'

function Build-Native([string]$Project, [string]$Source, [string]$Output, [string]$Compile, [string]$Link) {
    $dir = "$PSScriptRoot\$Project"
    New-Item -ItemType Directory -Force "$dir\obj", "$dir\bin" | Out-Null
    $cl = "cl $common $Compile `"$dir\$Source`" /Fo`"$dir\obj\\`" /Fe`"$dir\bin\$Output`" /link /guard:cf $Link"
    cmd /d /s /c "`"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul && $cl"
    if ($LASTEXITCODE) { throw "$Project derlenemedi: $LASTEXITCODE" }
}

$hook = "$PSScriptRoot\ScreenAdditions.ShellHook"
Build-Native ScreenAdditions.ShellHook hook.cpp ScreenAdditions.ShellHook.dll '/LD' "/DEF:`"$hook\hook.def`" /IMPLIB:`"$hook\obj\hook.lib`" windowsapp.lib ole32.lib oleaut32.lib uuid.lib user32.lib"
# Yetkili çalışacağı için sistem DLL'leri yalnızca System32'den yüklenir.
Build-Native ScreenAdditions.Mover mover.cpp ScreenAdditions.Mover.exe '' '/SUBSYSTEM:WINDOWS /DEPENDENTLOADFLAG:0x800 user32.lib dwmapi.lib shcore.lib shell32.lib ole32.lib oleaut32.lib advapi32.lib taskschd.lib comsuppw.lib'
