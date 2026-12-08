$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Push-Location $taskRoot
try {
    & 'F:/VisualStudio/Enterprise/VC/Tools/MSVC/14.51.36231/bin/Hostx64/x64/cl.exe' /nologo /EHsc /std:c++17 /I'artifacts/dbgeng/build/native/inc' /I'F:/VisualStudio/Enterprise/VC/Tools/MSVC/14.51.36231/include' /I'F:/Windows Kits/10/Include/10.0.22621.0/ucrt' /I'F:/Windows Kits/10/Include/10.0.22621.0/shared' /I'F:/Windows Kits/10/Include/10.0.22621.0/um' docs/ui-update-workflow/NativeCrashProbe.cpp /Foartifacts/NativeCrashProbe.obj /Feartifacts/dbgeng/content/amd64/NativeCrashProbe.exe /link /LIBPATH:artifacts/dbgeng/build/native/lib/amd64 /LIBPATH:'F:/VisualStudio/Enterprise/VC/Tools/MSVC/14.51.36231/lib/x64' /LIBPATH:'F:/Windows Kits/10/Lib/10.0.22621.0/um/x64' /LIBPATH:'F:/Windows Kits/10/Lib/10.0.22621.0/ucrt/x64' dbgeng.lib
    if ($LASTEXITCODE -ne 0) { throw 'Native debugger build failed.' }
} finally { Pop-Location }
