# Gera ..\Dito.exe com o compilador C# que já vem no Windows e cria o atalho na área de trabalho.
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$exe = Join-Path (Split-Path $PSScriptRoot) 'Dito.exe'
& "$PSScriptRoot\icone.ps1"
$refs = "System.Windows.Forms.dll", "System.Drawing.dll", "Accessibility.dll", "System.Web.Extensions.dll", "$fw\WPF\UIAutomationClient.dll", "$fw\WPF\UIAutomationTypes.dll", "$fw\WPF\WindowsBase.dll" | ForEach-Object { "/r:$_" }
& "$fw\csc.exe" /nologo /codepage:65001 /target:winexe /out:$exe /win32icon:"$PSScriptRoot\dito.ico" /resource:"$PSScriptRoot\dito.ico,dito.ico" /resource:"$PSScriptRoot\dito.png,dito.png" /resource:"$PSScriptRoot\gravando.ico,gravando.ico" $refs "$PSScriptRoot\Dito.cs" "$PSScriptRoot\Audio.cs" "$PSScriptRoot\Tela.cs" "$PSScriptRoot\AoVivo.cs" "$PSScriptRoot\Janela.cs"
if ($LASTEXITCODE) { throw 'falha ao compilar' }
$p = Start-Process $exe -ArgumentList '--teste' -Wait -PassThru
if ($p.ExitCode) { throw "teste do app falhou: $($p.ExitCode)" }
$atalho = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'Dito.lnk'))
$atalho.TargetPath = $exe
$atalho.IconLocation = "$exe,0"
$atalho.WorkingDirectory = Split-Path $exe
$atalho.Save()
"ok: $exe"
