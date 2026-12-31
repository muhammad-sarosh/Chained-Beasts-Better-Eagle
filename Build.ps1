param($Game='S:\Steam\steamapps\common\Chained Beasts',
      $Compiler="$PSScriptRoot\..\Chained Beasts Mod 2\tasks\netcore\bincore\csc.dll")
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$null=New-Item -ItemType Directory -Force work
$env:TEMP=$env:TMP=$env:DOTNET_CLI_HOME="$PSScriptRoot\work"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$libs=foreach($file in Get-ChildItem "$Game\dotnet\*.dll"){
    try {[void][Reflection.AssemblyName]::GetAssemblyName($file.FullName);$file.FullName} catch {}
}
$libs+='BepInEx.Core','BepInEx.Unity.IL2CPP','Il2CppInterop.Runtime','0Harmony' | ForEach-Object {"$Game\BepInEx\core\$_.dll"}
$libs+='Assembly-CSharp','Sonity.Public.Runtime','Sonity.Runtime','Unity.TextMeshPro','UnityEngine.UI','UnityEngine.UIModule','Unity.Netcode.Runtime','UnityEngine.CoreModule','UnityEngine.IMGUIModule','UnityEngine.TextRenderingModule','Il2Cppmscorlib','Il2CppSystem.Core','Unity.Collections','Unity.InputSystem','UnityEngine.PhysicsModule','UnityEngine.ParticleSystemModule' | ForEach-Object {"$Game\BepInEx\interop\$_.dll"}
$libs | ForEach-Object {'-r:"'+$_+'"'} | Set-Content work\refs.rsp
dotnet $Compiler -noconfig -nostdlib+ -target:library -langversion:latest -out:work/BetterEagle.dll '@work/refs.rsp' Plugin.cs Tune.cs Skills.cs Picker.cs Feedback.cs
if($LASTEXITCODE){throw 'Compilation failed'}
python -B Package.py
if($LASTEXITCODE){throw 'Package check failed'}
