#!/usr/bin/env bash
# Sets up a project-local Python 3.10 virtual environment (.venv) with PyTorch + mlagents 1.1.0.
# Works on both Linux (CUDA 12.1) and macOS (Apple Silicon / Intel via PyPI).
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VENV_DIR="$ROOT_DIR/.venv"
OS_NAME="$(uname -s)"

echo "[BombTag] Project root: $ROOT_DIR (OS: $OS_NAME)"

if command -v uv >/dev/null 2>&1; then
    echo "[BombTag] Creating Python 3.10.12 venv via uv..."
    uv venv --python 3.10.12 "$VENV_DIR"
    PYTHON_BIN="$VENV_DIR/bin/python"
    PIP_CMD=(uv pip install --python "$PYTHON_BIN")
else
    PY310=""
    for cand in \
        python3.10 \
        /opt/homebrew/bin/python3.10 \
        /opt/homebrew/opt/python@3.10/bin/python3.10 \
        /usr/local/bin/python3.10 \
        /usr/local/opt/python@3.10/bin/python3.10 \
        /usr/bin/python3.10 \
        "$HOME/.pyenv/versions/3.10.12/bin/python"; do
        if command -v "$cand" >/dev/null 2>&1; then
            PY310="$(command -v "$cand")"
            break
        elif [ -x "$cand" ]; then
            PY310="$cand"
            break
        fi
    done

    if [ -z "$PY310" ]; then
        echo "ERROR: Python 3.10 (3.10.1 - 3.10.12) is required by mlagents==1.1.0."
        if [ "$OS_NAME" = "Darwin" ]; then
            echo "On macOS, run either:"
            echo "  1) brew install uv && ./MLAgents/setup_venv.sh   (easiest)"
            echo "  2) brew install python@3.10 && ./MLAgents/setup_venv.sh"
        else
            echo "On Linux, either:"
            echo "  1) Install uv (curl -LsSf https://astral.sh/uv/install.sh | sh) and re-run this script, OR"
            echo "  2) Install Python 3.10 (e.g. pyenv install 3.10.12, or conda create -n mlagents python=3.10.12)."
        fi
        exit 1
    fi

    echo "[BombTag] Creating venv with $PY310..."
    "$PY310" -m venv "$VENV_DIR"
    PYTHON_BIN="$VENV_DIR/bin/python"
    "$PYTHON_BIN" -m pip install --upgrade pip wheel setuptools
    PIP_CMD=("$PYTHON_BIN" -m pip install)
fi

if [ "$OS_NAME" = "Darwin" ]; then
    echo "[BombTag] Installing PyTorch 2.2.2 for macOS..."
    "${PIP_CMD[@]}" torch==2.2.2
else
    echo "[BombTag] Installing PyTorch 2.2.2 with CUDA 12.1 support..."
    "${PIP_CMD[@]}" torch==2.2.2 --index-url https://download.pytorch.org/whl/cu121
fi

echo "[BombTag] Installing mlagents==1.1.0 (with setuptools<80 for pkg_resources)..."
"${PIP_CMD[@]}" "setuptools<80" mlagents==1.1.0

echo "[BombTag] Verifying PyTorch and mlagents-learn..."
"$PYTHON_BIN" -c "import torch, mlagents; mps = hasattr(torch.backends, 'mps') and torch.backends.mps.is_available(); print('PyTorch:', torch.__version__, '| CUDA:', torch.cuda.is_available(), '| MPS:', mps)"
"$VENV_DIR/bin/mlagents-learn" --help | head -n 5

echo ""
echo "[BombTag] Setup complete! Venv is at $VENV_DIR"
echo "Unity will automatically detect $VENV_DIR/bin/mlagents-learn when you press Play."
