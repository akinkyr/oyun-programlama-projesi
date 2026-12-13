@echo off
REM Fast GPU pre-training script for BombTag on Windows + NVIDIA CUDA.
REM Produces:
REM   - MLAgents\results\BombTagPretrained\BombTag_<Personality>\checkpoint.pt
REM   - Assets\Resources\Models\BombTag_<Personality>.onnx
REM
REM Usage:
REM   MLAgents\train_fast_windows.bat                    (train all 3 personalities, 256 parallel agents)
REM   MLAgents\train_fast_windows.bat --only Evasive     (retrain ONLY Evasive against frozen Aggressive/Trickster)
REM   MLAgents\train_fast_windows.bat --resume           (resume BombTagPretrained)
REM   MLAgents\train_fast_windows.bat --editor           (train against Unity Editor on port 5004)
setlocal enabledelayedexpansion

set "ROOT_DIR=%~dp0.."
for %%I in ("%ROOT_DIR%") do set "ROOT_DIR=%%~fI"
set "PY_BIN=%ROOT_DIR%\.venv-win\Scripts\python.exe"
set "ML_BIN=%ROOT_DIR%\.venv-win\Scripts\mlagents-learn.exe"
set "CONFIG=%ROOT_DIR%\MLAgents\bomb_tag.yaml"
set "RESULTS_DIR=%ROOT_DIR%\MLAgents\results"
set "BASE_RUN_ID=BombTagPretrained"
set "BUILD_BIN=%ROOT_DIR%\Builds\BombTagHeadlessWin\BombTag.exe"

set "EDITOR_MODE=0"
set "RESUME_FLAG=--force"
set "NUM_ENVS=4"
set "ARENAS=16"
set "ONLY_NAME="

:parse_args
if "%~1"=="" goto :args_done
if /I "%~1"=="--editor" set "EDITOR_MODE=1" & shift & goto :parse_args
if /I "%~1"=="--resume" set "RESUME_FLAG=--resume" & shift & goto :parse_args
if /I "%~1"=="--only" set "ONLY_NAME=%~2" & shift & shift & goto :parse_args
shift
goto :parse_args
:args_done

if not exist "%ML_BIN%" (
    echo ERROR: mlagents-learn.exe not found at %ML_BIN%
    echo Run MLAgents\setup_venv_windows.bat first.
    pause
    exit /b 1
)

if not exist "%RESULTS_DIR%" mkdir "%RESULTS_DIR%"

set "RUN_ID=%BASE_RUN_ID%"
set "ENV_EXTRA=--arenas %ARENAS%"
if not "%ONLY_NAME%"=="" (
    set "RUN_ID=%BASE_RUN_ID%_%ONLY_NAME%"
    set "ENV_EXTRA=--arenas %ARENAS% --train-only %ONLY_NAME%"
    echo [BombTag] Selective training enabled: ONLY BombTag_%ONLY_NAME% will be trained/updated!
)

if "%EDITOR_MODE%"=="1" (
    echo [BombTag] Starting Editor training on port 5004...
    "%ML_BIN%" "%CONFIG%" --run-id=%RUN_ID% --results-dir="%RESULTS_DIR%" %RESUME_FLAG%
) else (
    if not exist "%BUILD_BIN%" (
        echo ERROR: Headless Windows build not found at %BUILD_BIN%
        echo In Unity Editor, click:  Tools -^> Bomb Tag -^> Build Headless Windows Trainer
        echo Or run MLAgents\train_fast_windows.bat --editor to train inside the Editor.
        pause
        exit /b 1
    )
    echo [BombTag] Starting fast headless GPU training: %NUM_ENVS% procs x %ARENAS% duel + 4P arenas!
    "%ML_BIN%" "%CONFIG%" --run-id=%RUN_ID% --results-dir="%RESULTS_DIR%" --env="%BUILD_BIN%" --no-graphics --num-envs=%NUM_ENVS% --time-scale=20 %RESUME_FLAG% --env-args %ENV_EXTRA%
)

if not exist "%ROOT_DIR%\Assets\Resources\Models" mkdir "%ROOT_DIR%\Assets\Resources\Models"

if not "%ONLY_NAME%"=="" (
    set "BEHAVIORS=BombTag_%ONLY_NAME%"
) else (
    set "BEHAVIORS=BombTag_Aggressive BombTag_Evasive BombTag_Trickster"
)

for %%B in (%BEHAVIORS%) do (
    if exist "%RESULTS_DIR%\%RUN_ID%\%%B.onnx" (
        copy /Y "%RESULTS_DIR%\%RUN_ID%\%%B.onnx" "%ROOT_DIR%\Assets\Resources\Models\%%B.onnx" >nul
        echo [BombTag] Copied %%B.onnx to Assets\Resources\Models\
    )
    if exist "%RESULTS_DIR%\%RUN_ID%\%%B\checkpoint.pt" (
        "%PY_BIN%" -c "import torch; p = r'%RESULTS_DIR%\%RUN_ID%\%%B\checkpoint.pt'; torch.save(torch.load(p, map_location='cpu'), p); print('[BombTag] Saved portable checkpoint:', p)"
        if not "%ONLY_NAME%"=="" (
            if not exist "%RESULTS_DIR%\%BASE_RUN_ID%\%%B" mkdir "%RESULTS_DIR%\%BASE_RUN_ID%\%%B"
            copy /Y "%RESULTS_DIR%\%RUN_ID%\%%B\checkpoint.pt" "%RESULTS_DIR%\%BASE_RUN_ID%\%%B\checkpoint.pt" >nul
            echo [BombTag] Updated ONLY %BASE_RUN_ID%\%%B\checkpoint.pt ^(other personalities untouched^)
        )
    )
)
echo [BombTag] Done!
pause
