# Bomb Tag

**Bomb Tag** is a fast-paced top-down 3D arena game built in **Unity 6** with **Unity ML-Agents (`com.unity.ml-agents` 4.2.0)**. Set inside a neon stadium arena, fighters compete in multi-round **1v1 Duels** or **4-Player Free-For-All** matches with one simple rule: **don't be holding the ticking bomb when the clock hits zero**.

## Links

- **Playable Game on itch.io**: [Play on itch.io](https://mastersacid.itch.io/bomb-tag)
- **Playable Game Files**: [Latest Playable Build (WebGL / GitHub Releases)](https://github.com/akinkyr/oyun-programlama-projesi/releases/latest)
- **Gameplay Video**: [Watch Gameplay Video](https://www.youtube.com/watch?v=OP_aaoH8Ol8 )

---

## Gameplay

Each round begins with one contestant carrying a lit bomb. Touching another fighter passes the bomb (with a brief tag cooldown so they can't immediately tag back). When the round timer expires, whoever is holding the bomb is eliminated while survivors score a point.

To outmaneuver opponents around the arena obstacles, each fighter brings **3 unique tactical abilities**:
- **Ghast** *(Elusive Phantom)*: **Ghost** (`Q` — untaggable, halves enemy vision, phases through walls), **Haunt** (`E` — blinding projectile), **Lurch** (`R` — unstoppable dash with a short recovery stun).
- **Whelm** *(Zone Controller)*: **Wall** (`Q` — projectile that deploys a solid barrier), **Slow** (`E` — AoE movement slow), **Vortex** (`R` — pull aura that drags nearby rivals inward).

Every AI opponent is controlled **100% by an independent PPO neural network** (60 tactical observations, zero rule-based decision logic) across three distinct playstyles — **Aggressive**, **Evasive**, and **Trickster** — supporting both **6M-step pre-trained models** and **live in-game reinforcement learning** (`Play vs Trained AI` / `Play vs Untrained AI`).

---

## Screenshots

### Character & AI Personality Select
![Character Select Screen](docs/screenshots/character-select.png)

### In-Game Arena Gameplay
![In-Game Arena Gameplay](docs/screenshots/arena-gameplay.png)

---

## Controls

| Input | Action |
| :--- | :--- |
| `WASD` / Arrow Keys | Move |
| Mouse Cursor | Aim abilities |
| `Q` / `E` / `R` *(or `1` / `2` / `3`)* | Cast Abilities 1–3 |
| `ESC` or `P` | Pause Menu |
| `F2` | Toggle Ability Icons (Smooth / Pixel) |
| `F3` | Toggle FPS Counter |
| `F11` / `Alt + Enter` | Toggle Fullscreen |

---

## Running & Live Training Locally (Optional)

1. **Set up the local Python 3.10 virtual environment** *(enables live in-match ML-Agents learning)*:
   - **Linux / macOS**: `./MLAgents/setup_venv.sh`
   - **Windows**: `MLAgents\setup_venv_windows.bat`
2. **Open in Unity 6 (`6000.3.27f1`)**:
   - Open `Assets/Scenes/Empty.unity` and press **Play** *(if Python is not installed, Trained AI automatically falls back to the bundled ONNX models via Unity Inference Engine)*.
3. **Headless Fast Training** *(optional)*:
   - Build via **Tools → Bomb Tag → Build Headless [Windows/Linux/macOS] Trainer**, then run `./MLAgents/train_fast.sh` or `MLAgents\train_fast_windows.bat`.
