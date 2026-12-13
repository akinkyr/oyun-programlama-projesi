@echo off
REM Sets up a Windows-local Python 3.10 venv (.venv-win) with PyTorch CUDA + mlagents 1.1.0.
setlocal enabledelayedexpansion

set "ROOT_DIR=%~dp0.."
for %%I in ("%ROOT_DIR%") do set "ROOT_DIR=%%~fI"
set "VENV_DIR=%ROOT_DIR%\.venv-win"

echo [BombTag] Project root: %ROOT_DIR%

where uv >nul 2>&1
if %errorlevel%==0 (
    echo [BombTag] Creating Python 3.10.12 venv via uv...
    uv venv --python 3.10.12 "%VENV_DIR%"
    if errorlevel 1 goto :fail
    echo [BombTag] Installing PyTorch ^(CUDA 12.1^) + mlagents==1.1.0...
    uv pip install --python "%VENV_DIR%\Scripts\python.exe" torch==2.2.2 --index-url https://download.pytorch.org/whl/cu121
    if errorlevel 1 goto :fail
    uv pip install --python "%VENV_DIR%\Scripts\python.exe" "setuptools<80" mlagents==1.1.0
    if errorlevel 1 goto :fail
    goto :verify
)

set "PY310="
py -3.10 --version >nul 2>&1
if %errorlevel%==0 set "PY310=py -3.10"

if "%PY310%"=="" (
    for /f "tokens=2 delims= " %%V in ('python --version 2^>nul') do (
        echo %%V | findstr /B "3.10." >nul && set "PY310=python"
    )
)

if "%PY310%"=="" (
    echo.
    echo ERROR: Python 3.10 ^(3.10.1 - 3.10.12^) is required by mlagents==1.1.0.
    echo Install either:
    echo   1^) uv ^(easiest - auto-downloads Python 3.10.12^):
    echo      powershell -ExecutionPolicy ByPass -c "irm https://astral.sh/uv/install.ps1 | iex"
    echo   2^) Python 3.10.11 from https://www.python.org/downloads/release/python-31011/
    echo Then close/reopen your terminal and re-run this script.
    goto :fail
)

echo [BombTag] Creating venv with %PY310%...
%PY310% -m venv "%VENV_DIR%"
if errorlevel 1 goto :fail

"%VENV_DIR%\Scripts\python.exe" -m pip install --upgrade pip wheel
"%VENV_DIR%\Scripts\python.exe" -m pip install torch==2.2.2 --index-url https://download.pytorch.org/whl/cu121
if errorlevel 1 goto :fail
"%VENV_DIR%\Scripts\python.exe" -m pip install "setuptools<80" mlagents==1.1.0
if errorlevel 1 goto :fail

:verify
echo [BombTag] Verifying CUDA and mlagents-learn...
"%VENV_DIR%\Scripts\python.exe" -c "import torch, mlagents; print('PyTorch:', torch.__version__, 'CUDA:', torch.cuda.is_available(), 'Device:', torch.cuda.get_device_name(0) if torch.cuda.is_available() else 'CPU')"
if errorlevel 1 goto :fail
echo.
echo [BombTag] Windows setup complete! Venv is at %VENV_DIR%
echo Unity will automatically detect %VENV_DIR%\Scripts\mlagents-learn.exe when you press Play.
pause
exit /b 0

:fail
echo.
echo [BombTag] Setup FAILED. See the error above.
pause
exit /b 1
