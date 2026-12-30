# Uygulamayı dist klasörüne derler.
$ErrorActionPreference = 'Stop'
$dist = "$PSScriptRoot\dist"
if (Get-Process WindowsScreenAdditions -ErrorAction SilentlyContinue | Where-Object Path -Like "$dist\*") {
    throw 'Uygulama açık. Sistem tepsisindeki simgesinden çıkıp yeniden dene.'
}
& "$PSScriptRoot\src\build-native.ps1"

# Windows'un menü süreci eski DLL'i açık tutuyor olabilir; açık dosya silinemez ama adı değiştirilebilir.
Get-ChildItem $dist -Filter 'ScreenAdditions.ShellHook.dll.eski-*' -ErrorAction SilentlyContinue | Remove-Item -ErrorAction SilentlyContinue
$hook = "$dist\ScreenAdditions.ShellHook.dll"
if (Test-Path $hook) { Rename-Item $hook "ScreenAdditions.ShellHook.dll.eski-$([DateTime]::Now.Ticks)" }

# Önceden derlenmiş kod (ReadyToRun) açılışı ve ilk sağ tıklamayı hızlandırır.
dotnet publish "$PSScriptRoot\src\ScreenAdditions.App" -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=true -o $dist --nologo
if ($LASTEXITCODE) { throw "Derleme başarısız: $LASTEXITCODE" }
Write-Host "Hazır: $dist\WindowsScreenAdditions.exe"
