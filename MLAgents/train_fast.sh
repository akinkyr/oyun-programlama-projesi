#!/usr/bin/env bash
# Fast pre-training script for BombTag on Linux (CUDA) and macOS (CPU).
# Usage:
#   ./MLAgents/train_fast.sh                  # Train all 3 personalities
#   ./MLAgents/train_fast.sh --only Evasive   # Retrain ONLY Evasive against frozen sparring models
#   ./MLAgents/train_fast.sh --resume         # Resume BombTagPretrained
#   ./MLAgents/train_fast.sh --editor         # Train against Unity Editor on port 5004
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PY_BIN="$ROOT_DIR/.venv/bin/python"
ML_BIN="${BOMB_TAG_MLAGENTS:-$ROOT_DIR/.venv/bin/mlagents-learn}"
CONFIG="$ROOT_DIR/MLAgents/bomb_tag.yaml"
RESULTS_DIR="$ROOT_DIR/MLAgents/results"
BASE_RUN_ID="BombTagPretrained"
OS_NAME="$(uname -s)"

if [ "$OS_NAME" = "Darwin" ]; then
    BUILD_ENV="$ROOT_DIR/Builds/BombTagHeadlessMac/BombTag.app"
    BUILD_BIN="$BUILD_ENV/Contents/MacOS/BombTag"
    BUILD_HINT="Tools -> Bomb Tag -> Build Headless macOS Trainer"
else
    BUILD_ENV="$ROOT_DIR/Builds/BombTagHeadless/BombTag.x86_64"
    BUILD_BIN="$BUILD_ENV"
    BUILD_HINT="Tools -> Bomb Tag -> Build Headless Linux Trainer"
fi

EDITOR_MODE=0
RESUME_FLAG="--force"
NUM_ENVS=4
ARENAS=16
ONLY_NAME=""

while [ $# -gt 0 ]; do
    case "$1" in
        --editor) EDITOR_MODE=1; shift ;;
        --resume) RESUME_FLAG="--resume"; shift ;;
        --only) ONLY_NAME="${2:-}"; shift 2 ;;
        --num-envs=*) NUM_ENVS="${1#*=}"; shift ;;
        --arenas=*) ARENAS="${1#*=}"; shift ;;
        *) shift ;;
    esac
done

if [ ! -x "$ML_BIN" ]; then
    echo "ERROR: mlagents-learn not found at $ML_BIN"
    echo "Run ./MLAgents/setup_venv.sh first (or set BOMB_TAG_MLAGENTS=/path/to/mlagents-learn)."
    exit 1
fi

RUN_ID="$BASE_RUN_ID"
ENV_EXTRA=(--arenas "$ARENAS")
if [ -n "$ONLY_NAME" ]; then
    RUN_ID="${BASE_RUN_ID}_${ONLY_NAME}"
    ENV_EXTRA+=(--train-only "$ONLY_NAME")
    echo "[BombTag] Selective training enabled: ONLY BombTag_${ONLY_NAME} will be updated!"
fi

post_process() {
    mkdir -p "$ROOT_DIR/Assets/Resources/Models"
    local behaviors=(BombTag_Aggressive BombTag_Evasive BombTag_Trickster)
    if [ -n "$ONLY_NAME" ]; then
        behaviors=("BombTag_${ONLY_NAME}")
    fi
    for b in "${behaviors[@]}"; do
        local src="$RESULTS_DIR/$RUN_ID/$b.onnx"
        if [ -f "$src" ]; then
            cp "$src" "$ROOT_DIR/Assets/Resources/Models/$b.onnx"
            echo "[BombTag] Copied $b.onnx to Assets/Resources/Models/"
        fi
        local ckpt="$RESULTS_DIR/$RUN_ID/$b/checkpoint.pt"
        if [ -f "$ckpt" ] && [ -x "$PY_BIN" ]; then
            "$PY_BIN" -c "import torch; d = torch.load(r'$ckpt', map_location='cpu'); torch.save(d, r'$ckpt'); print('[BombTag] Converted checkpoint.pt to CPU-portable format:', r'$ckpt')" || true
            if [ -n "$ONLY_NAME" ]; then
                mkdir -p "$RESULTS_DIR/$BASE_RUN_ID/$b"
                cp "$ckpt" "$RESULTS_DIR/$BASE_RUN_ID/$b/checkpoint.pt"
                echo "[BombTag] Updated ONLY $BASE_RUN_ID/$b/checkpoint.pt"
            fi
        fi
    done
}
trap post_process EXIT

mkdir -p "$RESULTS_DIR"

if [ "$EDITOR_MODE" -eq 1 ]; then
    echo "[BombTag] Starting Editor training on port 5004..."
    "$ML_BIN" "$CONFIG" --run-id="$RUN_ID" --results-dir="$RESULTS_DIR" $RESUME_FLAG
else
    if [ ! -x "$BUILD_BIN" ]; then
        echo "ERROR: Headless build not found at $BUILD_BIN"
        echo "In Unity Editor, click:  $BUILD_HINT"
        echo "Or run ./MLAgents/train_fast.sh --editor to train inside the Editor."
        exit 1
    fi
    echo "[BombTag] Starting fast headless training ($OS_NAME): $NUM_ENVS processes x $ARENAS duel + 4P arenas!"
    "$ML_BIN" "$CONFIG" \
        --run-id="$RUN_ID" \
        --results-dir="$RESULTS_DIR" \
        --env="$BUILD_ENV" \
        --no-graphics \
        --num-envs="$NUM_ENVS" \
        --time-scale=20 \
        $RESUME_FLAG \
        --env-args "${ENV_EXTRA[@]}"
fi
