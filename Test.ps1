param([switch]$RosterTest,[switch]$Lobby,[switch]$Mace,[switch]$MountCheck,[switch]$Barca,[switch]$Grab,[switch]$Credit,[switch]$Archery,[switch]$Bodies,[switch]$Cadence,[switch]$Special,[switch]$Crossbow,[switch]$Damage,[switch]$Swap,[switch]$Execution,[switch]$Probe,[switch]$Batch,[switch]$Loop,[ValidateRange(0,2)][int]$Variant=2)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$root=$PSScriptRoot
.\Build.ps1
$env:TMP=$env:TEMP=$env:DOTNET_CLI_HOME="$root\work";dotnet '..\Chained Beasts Mod 2\tasks\netcore\bincore\csc.dll' -noconfig -nostdlib+ -target:library -langversion:latest -out:work/Quick.dll -r:work/BetterEagle.dll -r:Smoke/BepInEx/interop/UnityEngine.ScreenCaptureModule.dll '@work/refs.rsp' Quick.cs;if($LASTEXITCODE){throw 'quick compile'}
$ErrorActionPreference='Stop';Get-Process ChainedBeasts -ErrorAction Ignore | Where-Object Path -eq "$root\Smoke\ChainedBeasts.exe" | ForEach-Object { if(!$_.CloseMainWindow() -or !$_.WaitForExit(9000)){Stop-Process -Id $_.Id; $_.WaitForExit()} }
python -B Package.py --deploy-test
if($LASTEXITCODE){throw 'deployment failed'}

Copy-Item work\Quick.dll Smoke\BepInEx\plugins\Quick.dll -Force
if($MountCheck){Set-Content Smoke\batch.flag 30} elseif($Grab){Set-Content Smoke\batch.flag 29} elseif($Credit){Set-Content Smoke\batch.flag 28} elseif($Archery){Set-Content Smoke\batch.flag 27} elseif($Bodies){Set-Content Smoke\batch.flag 26} elseif($Cadence){Set-Content Smoke\batch.flag 25} elseif($Special){Set-Content Smoke\batch.flag 24} elseif($Damage){Set-Content Smoke\batch.flag 23} elseif($Swap){Set-Content Smoke\batch.flag 22} elseif($Execution){Set-Content Smoke\batch.flag 21} elseif($Probe){Set-Content Smoke\batch.flag 20} elseif($Loop){Set-Content Smoke\batch.flag ($Variant+10)} elseif($Batch){Set-Content Smoke\batch.flag $Variant} elseif(Test-Path Smoke\batch.flag){Remove-Item -LiteralPath Smoke\batch.flag}
Set-Content Smoke\quick-test.flag 'Isolated testing'
$env:SteamAppId=$env:SteamGameId='3569420'
$options='-monitor 2 -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -logFile player.log'
if($MountCheck -or $Grab -or $Credit -or $Archery -or $Bodies -or $Cadence -or $Special -or $Damage -or $Batch -or $Loop -or $Probe -or $Execution -or $Swap){$options="-batchmode -noaudio $options"}
if($RosterTest){$options+=" -rosterTest"} elseif($Lobby){$options+=" -eagleLobby"}
if($Barca -or $MountCheck){$options+=" -eagleBarca"}
if($Mace){$options+=" -eagleMace"} elseif($Crossbow -or $Barca){$options+=" -eagleCrossbow"}
$proc=Start-Process -FilePath "$root\Smoke\ChainedBeasts.exe" -WorkingDirectory "$root\Smoke" -WindowStyle Hidden -ArgumentList $options -PassThru
Write-Output "Isolated game PID $($proc.Id)"
