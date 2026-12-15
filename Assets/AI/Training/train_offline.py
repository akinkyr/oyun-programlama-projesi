"""Offline PyTorch -> ONNX training for Bomb Tag bots.

Install: pip install torch numpy
Run:     python Assets/AI/Training/train_offline.py --character Ghast --epochs 30 --device cuda

Reads Assets/AI/Models/<character>/episodes.jsonl written by EpisodeRecorder and exports
Assets/AI/Models/<character>/policy.onnx with the schema in MLAgentsBridge.cs.
"""
import argparse
import json
from pathlib import Path

import numpy as np
import torch
from torch import nn


class Policy(nn.Module):
    def __init__(self, obs_size=41, hidden=128):
        super().__init__()
        self.body = nn.Sequential(
            nn.Linear(obs_size, hidden), nn.ReLU(),
            nn.Linear(hidden, hidden), nn.ReLU(),
        )
        self.actor = nn.Linear(hidden, 9)   # 3 means, 3 log-stds, 3 ability logits
        self.critic = nn.Linear(hidden, 1)

    def forward(self, x):
        h = self.body(x)
        return self.actor(h), self.critic(h)


def load_episodes(path, gamma=0.99):
    rows = []
    skipped = 0
    with open(path, "r", encoding="utf-8", errors="replace") as handle:
        for i, line in enumerate(handle, 1):
            line = line.strip()
            if not line:
                continue
            try:
                row = json.loads(line)
            except json.JSONDecodeError as e:
                skipped += 1
                if skipped <= 5:
                    print(f"Warning: skipping malformed JSON at line {i}: {e}")
                continue
            if row.get("obs") is not None and row.get("action") is not None:
                rows.append(row)
    if skipped:
        print(f"Skipped {skipped} malformed line(s) in {path}")
    if not rows:
        raise SystemExit("No usable transitions in " + str(path))

    # Monte-Carlo returns with episode boundaries.
    running = 0.0
    returns = []
    for row in reversed(rows):
        reward = float(row.get("reward", 0.0))
        next_value = float(row.get("next_value", 0.0))
        done = bool(row.get("done", False))
        running = reward + (0.0 if done else gamma * (next_value + running))
        returns.append(running)
    returns.reverse()

    obs = [row["obs"] for row in rows]
    actions = [row["action"] for row in rows]
    return (torch.tensor(obs, dtype=torch.float32),
            torch.tensor(actions, dtype=torch.float32),
            torch.tensor(returns, dtype=torch.float32).unsqueeze(1))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--character", default="Ghast")
    parser.add_argument("--epochs", type=int, default=30)
    parser.add_argument("--batch", type=int, default=128)
    parser.add_argument("--lr", type=float, default=3e-4)
    parser.add_argument("--device", default="cuda" if torch.cuda.is_available() else "cpu")
    args = parser.parse_args()

    project = Path(__file__).resolve().parents[3]
    model_dir = project / "Assets" / "AI" / "Models" / args.character
    data = model_dir / "episodes.jsonl"
    if not data.exists():
        raise SystemExit("Missing " + str(data) + " -- run a match with episode recording first.")

    observations, actions, returns = load_episodes(data)
    device = torch.device(args.device)
    observations, actions, returns = observations.to(device), actions.to(device), returns.to(device)

    policy = Policy(obs_size=observations.shape[1]).to(device)
    optimizer = torch.optim.Adam(policy.parameters(), lr=args.lr)
    mse = nn.MSELoss()

    for epoch in range(args.epochs):
        permutation = torch.randperm(observations.shape[0], device=device)
        total = 0.0
        for start in range(0, len(permutation), args.batch):
            idx = permutation[start:start + args.batch]
            x, a, target = observations[idx], actions[idx], returns[idx]
            logits, value = policy(x)
            mean, log_std, ability_logits = logits[:, :3], logits[:, 3:6], logits[:, 6:9]
            std = torch.nn.functional.softplus(log_std) + 0.05
            advantage = target - value.detach()
            gaussian = -0.5 * (((a[:, :3] - mean) / std) ** 2).sum(dim=1) - log_std.sum(dim=1)
            bernoulli = torch.nn.functional.binary_cross_entropy_with_logits(
                ability_logits, a[:, 3:6], reduction="none").sum(dim=1)
            policy_loss = (-gaussian + bernoulli) * advantage.squeeze(1)
            loss = policy_loss.mean() + 0.5 * mse(value, target)
            optimizer.zero_grad()
            loss.backward()
            optimizer.step()
            total += float(loss.item())
        print(f"epoch {epoch + 1}/{args.epochs}  loss={total:.4f}")

    policy.eval()
    dummy = torch.zeros(1, observations.shape[1], device=device)
    output = str(model_dir / "policy.onnx")
    torch.onnx.export(policy, dummy, output, input_names=["observation"],
                      output_names=["logits", "value"], dynamic_axes={
                          "observation": {0: "batch"}, "logits": {0: "batch"}, "value": {0: "batch"}},
                      opset_version=17)
    print("Exported", output)


if __name__ == "__main__":
    main()
