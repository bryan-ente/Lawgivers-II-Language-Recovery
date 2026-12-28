# SPDX-License-Identifier: MIT
param([Parameter(Mandatory=$true)][string]$Game)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Game).Path
$sdk=dotnet --version
$line=dotnet --list-sdks | Where-Object { $_.StartsWith("$sdk [") } | Select-Object -First 1
if(!$line){throw 'Install a .NET SDK (tested with 9.0.321).'}
$base=$line.Substring($line.IndexOf('[')+1).TrimEnd(']')
$compiler=Join-Path $base "$sdk\Roslyn\bincore\csc.dll"
$refs=@('System.Private.CoreLib','System.Runtime','System.IO.FileSystem','System.Console','netstandard','System.Text.Json','System.Collections','System.Linq','System.Xml.XmlDocument','System.Xml.ReaderWriter','System.Private.Xml','System.Text.Encoding.Extensions','System.Memory','System.Reflection','System.Runtime.InteropServices') | ForEach-Object {"-r:$root\dotnet\$_.dll"}
$refs+=@('BepInEx.Core','BepInEx.Unity.IL2CPP','BepInEx.Unity.Common','Il2CppInterop.Runtime','0Harmony') | ForEach-Object {"-r:$root\BepInEx\core\$_.dll"}
$refs+=@('Lawgivers','UnityEngine.CoreModule','UnityEngine.IMGUIModule','UnityEngine.TextRenderingModule','UnityEngine.ImageConversionModule','Il2Cppmscorlib','Il2CppSystem.Xml') | ForEach-Object {"-r:$root\BepInEx\interop\$_.dll"}
dotnet $compiler -nologo -nostdlib -target:library "-out:$PSScriptRoot\LanguageRecovery.dll" @refs "$PSScriptRoot\LanguageRecovery.cs" "$PSScriptRoot\ScenarioCompatibility.cs"
if($LASTEXITCODE){throw 'Compilation failed.'}
Write-Output 'Built Source\LanguageRecovery.dll. Copy it to BepInEx\plugins to install.'

