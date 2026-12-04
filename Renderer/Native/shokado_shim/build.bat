@echo off
rem Builds shokado_shim.dll and std.sbc into Renderer\Native\bin\win-x64.
rem Usage: build.bat <shokado source directory>   (or set SHOKADO_SRC)
setlocal

if not "%~1"=="" set SHOKADO_SRC=%~1
if "%SHOKADO_SRC%"=="" (
	echo usage: build.bat ^<shokado source directory^>
	exit /b 2
)

call "C:\Program Files\Microsoft Visual Studio\18\Community\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1

set SRC=%SHOKADO_SRC%
set HERE=%~dp0
set OUT=%HERE%..\bin\win-x64
set OBJ=%HERE%obj
set FLAGS=/nologo /std:c11 /O2 /utf-8 /DNDEBUG /D_CRT_SECURE_NO_WARNINGS /w /I"%SRC%\src\lib\shokado" /I"%SRC%\src\lib\bento" /I"%SRC%\src\bin" /I"%HERE%."

if not exist "%OUT%" mkdir "%OUT%"
if not exist "%OBJ%\lib" mkdir "%OBJ%\lib"
if not exist "%OBJ%\shim" mkdir "%OBJ%\shim"
if not exist "%OBJ%\tool" mkdir "%OBJ%\tool"

pushd "%OBJ%\lib"
cl %FLAGS% /MP /c "%SRC%\src\lib\shokado\*.c" "%SRC%\src\lib\bento\*.c" || exit /b 1
popd

pushd "%OBJ%\shim"
cl %FLAGS% /c "%HERE%shokado_shim.c" || exit /b 1
popd

link /nologo /DLL /OUT:"%OUT%\shokado_shim.dll" /IMPLIB:"%OBJ%\shokado_shim.lib" "%OBJ%\lib\*.obj" "%OBJ%\shim\*.obj" || exit /b 1

rem std.sbc comes from the shokado compiler
pushd "%OBJ%\tool"
cl %FLAGS% /c "%SRC%\src\bin\bto_c.c" "%SRC%\src\bin\bto_host.c" "%SRC%\src\bin\skd_host.c" || exit /b 1
popd

link /nologo /OUT:"%OBJ%\bto_c.exe" "%OBJ%\lib\*.obj" "%OBJ%\tool\*.obj" || exit /b 1
"%OBJ%\bto_c.exe" -o "%OUT%\std.sbc" "%SRC%\std\std.bento" || exit /b 1

echo built %OUT%
