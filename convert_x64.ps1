$ErrorActionPreference = 'Stop'
$root = 'C:\Program Files (x86)\The Sims Resource\'
$documents = [Environment]::GetFolderPath("MyDocuments")
$origDir = Join-Path $root 'TSR Workshop'
$outDir = Join-Path $documents '\TSR Workshop x64'
$de4dotExe = 'Z:\TS3OW\tools\de4dot\de4dot.exe'
$dnlibDll = 'Z:\TS3OW\tools\de4dot\dnlib.dll'
$squishSource = 'C:\Program Files\s3pe\squishinterface_x64.dll'

$tempClean = Join-Path $env:TEMP 'tsrw_de4dot_tmp'
if (Test-Path $tempClean) { Remove-Item -Path $tempClean -Recurse -Force }
New-Item -ItemType Directory -Path $tempClean -Force | Out-Null

$prevEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
$null = ' ' | & $de4dotExe -f (Join-Path $origDir 'TSRWorkshop.exe') -o (Join-Path $tempClean 'TSRWorkshop.exe') 2>$null
$ErrorActionPreference = $prevEap

if (-not (Test-Path $squishSource) -and (Test-Path (Join-Path $outDir 'squishdll_x64.dll'))) {
    $squishBackup = Join-Path $tempClean 'squishdll_x64.dll'
    Copy-Item -Path (Join-Path $outDir 'squishdll_x64.dll') -Destination $squishBackup -Force
    $squishSource = $squishBackup
}

if (Test-Path $outDir) { Remove-Item -Path $outDir -Recurse -Force }
Copy-Item -Path $origDir -Destination $outDir -Recurse -Force
Copy-Item -Path (Join-Path $tempClean 'TSRWorkshop.exe') -Destination (Join-Path $outDir 'TSRWorkshop.exe') -Force
Copy-Item -Path (Join-Path $tempClean 'SmartPropertyGrid.dll') -Destination (Join-Path $outDir 'SmartPropertyGrid.dll') -Force
Copy-Item -Path (Join-Path $outDir 'Be.Windows.Forms.HexBox.dll') -Destination (Join-Path $outDir 'plugins\Be.Windows.Forms.HexBox.dll') -Force
if (Test-Path $squishSource) {
    Copy-Item -Path $squishSource -Destination (Join-Path $outDir 'squishdll_x64.dll') -Force
}

function Clear-32BitReq([string]$path) {
    $bytes = [System.IO.File]::ReadAllBytes($path)
    $peOffset = [BitConverter]::ToInt32($bytes, 0x3C)
    if ([BitConverter]::ToUInt16($bytes, $peOffset + 24) -ne 0x10b) { return }
    $ddOffset = $peOffset + 24 + 96
    $clrRva = [BitConverter]::ToUInt32($bytes, $ddOffset + 14 * 8)
    $clrSize = [BitConverter]::ToUInt32($bytes, $ddOffset + 14 * 8 + 4)
    if ($clrRva -eq 0 -or $clrSize -eq 0) { return }

    $numSections = [BitConverter]::ToUInt16($bytes, $peOffset + 6)
    $optHeaderSize = [BitConverter]::ToUInt16($bytes, $peOffset + 20)
    $secOffset = $peOffset + 24 + $optHeaderSize
    $clrFileOffset = 0
    for ($i = 0; $i -lt $numSections; $i++) {
        $s = $secOffset + $i * 40
        $vSize = [BitConverter]::ToUInt32($bytes, $s + 8)
        $vAddr = [BitConverter]::ToUInt32($bytes, $s + 12)
        $rawPtr = [BitConverter]::ToUInt32($bytes, $s + 20)
        $rawSize = [BitConverter]::ToUInt32($bytes, $s + 16)
        if ($clrRva -ge $vAddr -and $clrRva -lt ($vAddr + [Math]::Max($vSize, $rawSize))) {
            $clrFileOffset = $rawPtr + ($clrRva - $vAddr)
            break
        }
    }
    if ($clrFileOffset -eq 0) { return }
    $flags = [BitConverter]::ToUInt32($bytes, $clrFileOffset + 16)
    if ((($flags -band 0x2) -eq 0) -or (($flags -band 0x8) -ne 0)) { return }

    $newFlags = $flags -band (-bnot 0x2)
    [Array]::Copy([BitConverter]::GetBytes([uint32]$newFlags), 0, $bytes, $clrFileOffset + 16, 4)
    for ($k = 0; $k -lt 4; $k++) { $bytes[$peOffset + 24 + 64 + $k] = 0 }
    [System.IO.File]::WriteAllBytes($path, $bytes)
}

Get-ChildItem -Path $outDir -Recurse -File | Where-Object { $_.Extension -in '.exe', '.dll' } | ForEach-Object {
    Clear-32BitReq $_.FullName
}

$null = [System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes($dnlibDll))
$exePath = Join-Path $outDir 'TSRWorkshop.exe'
$tmpExe = Join-Path $outDir 'TSRWorkshop.tmp.exe'

$mod = [dnlib.DotNet.ModuleDefMD]::Load($exePath)
$mod.Cor20HeaderFlags = [dnlib.DotNet.MD.ComImageFlags]::ILOnly
$importer = New-Object dnlib.DotNet.Importer($mod)
$toInt64Ref = $importer.Import([System.IntPtr].GetMethod('ToInt64'))
$strConcatRef = $importer.Import([System.String].GetMethod('Concat', [Type[]]@([string], [string])))

$toInt32Patched = 0
$splashPatched = $false

foreach ($t in $mod.GetTypes()) {
    foreach ($m in $t.Methods) {
        if (-not $m.HasBody) { continue }
        $modified = $false
        $instrs = $m.Body.Instructions

        for ($i = 0; $i -lt $instrs.Count; $i++) {
            $ins = $instrs[$i]
            if ($ins.OpCode -eq [dnlib.DotNet.Emit.OpCodes]::Call -and $ins.Operand -ne $null) {
                if ($ins.Operand.FullName -eq 'System.Int32 System.IntPtr::ToInt32()') {
                    if (-not $modified) { $m.Body.SimplifyBranches(); $modified = $true }
                    $ins.Operand = $toInt64Ref
                    $instrs.Insert($i + 1, [dnlib.DotNet.Emit.Instruction]::Create([dnlib.DotNet.Emit.OpCodes]::Conv_I4))
                    $i++
                    $toInt32Patched++
                }
            }
        }

        if ($t.FullName -eq 'Sims3Workshop.Dialogs.Splash' -and $m.Name -eq '.ctor') {
            for ($i = 0; $i -lt $instrs.Count; $i++) {
                $ins = $instrs[$i]
                if ($ins.OpCode -eq [dnlib.DotNet.Emit.OpCodes]::Call -and $ins.Operand -ne $null -and $ins.Operand.FullName -eq 'System.String System.Windows.Forms.Application::get_ProductVersion()') {
                    if (-not $modified) { $m.Body.SimplifyBranches(); $modified = $true }
                    $instrs.Insert($i + 1, [dnlib.DotNet.Emit.Instruction]::Create([dnlib.DotNet.Emit.OpCodes]::Ldstr, ' (x64)'))
                    $instrs.Insert($i + 2, [dnlib.DotNet.Emit.Instruction]::Create([dnlib.DotNet.Emit.OpCodes]::Call, $strConcatRef))
                    $splashPatched = $true
                    break
                }
            }
        }
        if ($t.FullName -eq 'Sims3Workshop.Dialogs.Splash' -and $m.Name -eq 'InitializeComponent') {
            for ($i = 0; $i -lt $instrs.Count; $i++) {
                $ins = $instrs[$i]
                if ($ins.OpCode -eq [dnlib.DotNet.Emit.OpCodes]::Ldc_I4 -and $ins.Operand -eq 509) {
                    $ins.Operand = 440
                    $modified = $true
                }
                elseif ($ins.OpCode -eq [dnlib.DotNet.Emit.OpCodes]::Ldc_I4_S -and [int]$ins.Operand -eq 81) {
                    $ins.OpCode = [dnlib.DotNet.Emit.OpCodes]::Ldc_I4
                    $ins.Operand = 150
                    $modified = $true
                }
            }
        }

        if ($modified) { $m.Body.OptimizeBranches() }
    }
}

$mod.Write($tmpExe)
$mod.Dispose()
Move-Item -Path $tmpExe -Destination $exePath -Force

$cfgPath = Join-Path $outDir 'TSRWorkshop.exe.config'
$cfg = Get-Content -Path $cfgPath -Raw
$cfg = $cfg -replace '(?s)(<setting name="AskAllowInternet" serializeAs="String">\s*<value>)True(</value>)', '${1}False${2}'
$cfg = $cfg -replace '(?s)(<setting name="width" serializeAs="String">\s*<value>)0(</value>)', '${1}1280${2}'
$cfg = $cfg -replace '(?s)(<setting name="height" serializeAs="String">\s*<value>)0(</value>)', '${1}800${2}'
$cfg = $cfg -replace '(?s)(<setting name="ismaximized" serializeAs="String">\s*<value>)0(</value>)', '${1}1${2}'
$runtimeBlock = @"
 <runtime>
  <loadFromRemoteSources enabled="true"/>
  <assemblyBinding xmlns="urn:schemas-microsoft-com:asm.v1">
   <dependentAssembly>
    <assemblyIdentity name="Be.Windows.Forms.HexBox" culture="neutral" />
    <bindingRedirect oldVersion="0.0.0.0-1.3.0.65535" newVersion="1.3.0.16392" />
   </dependentAssembly>
  </assemblyBinding>
 </runtime>
 <startup useLegacyV2RuntimeActivationPolicy="true">
  <supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.0"/>
 </startup>
"@
$cfg = $cfg -replace '<startup\s*/>', $runtimeBlock
Set-Content -Path $cfgPath -Value $cfg -NoNewline

Remove-Item -Path $tempClean -Recurse -Force -ErrorAction SilentlyContinue
