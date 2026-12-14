using System;
using UnityEngine;

namespace BombTag.Game
{
    /// <summary>
    /// The 2D pixel-art bomb floating above the holder's head. It always faces the camera and flashes red
    /// periodically, faster as the fuse runs out. Each flash raises <see cref="Flashed"/> (BombAudio plays a bip on it).
    /// Driven by <see cref="Tick"/> from ArenaView with fuse progress 0 (just lit) .. 1 (explodes).
    /// </summary>
    public sealed class BombVisual : MonoBehaviour
    {
        /// <summary>Fired at the start of every red flash, with the current fuse progress (0..1).</summary>
        public event Action<float> Flashed;

        // Shape of one flash inside a cycle (fractions of the cycle): quick rise, smooth fade back, then rest.
        const float RiseEnd = 0.15f;
        const float FadeEnd = 0.75f;

        BombConfig config;
        SpriteRenderer body;
        SpriteRenderer flash;
        Transform art;

        float phase;          // 0..1 position inside the current flash cycle
        bool flashPending;    // next Tick starts a fresh flash immediately
        float punch;          // scale punch, decays after each flash

        public static BombVisual Create(Transform parent, Vector3 localPosition)
        {
            var go = new GameObject("Bomb");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var v = go.AddComponent<BombVisual>();
            v.Build(BombConfig.Load());
            v.ResetFuse();
            go.SetActive(false);
            return v;
        }

        void Build(BombConfig cfg)
        {
            config = cfg;

            art = new GameObject("Art").transform;
            art.SetParent(transform, false);

            body = new GameObject("Body").AddComponent<SpriteRenderer>();
            body.transform.SetParent(art, false);
            body.sprite = cfg.bombSprite;
            body.sortingOrder = 10;

            flash = new GameObject("Flash").AddComponent<SpriteRenderer>();
            flash.transform.SetParent(art, false);
            flash.sprite = cfg.flashSprite;
            flash.sortingOrder = 11;
            SetFlashAmount(0f);

            // Sprites are imported at 32 PPU => 1 world unit tall; scale to the configured size.
            float spriteHeight = cfg.bombSprite != null ? cfg.bombSprite.bounds.size.y : 1f;
            transform.localScale = Vector3.one * (cfg.worldSize / Mathf.Max(0.01f, spriteHeight));
        }

        /// <summary>Restart the flash rhythm so the next Tick flashes (and bips) right away.</summary>
        public void ResetFuse()
        {
            phase = 0f;
            flashPending = true;
            punch = 0f;
        }

        /// <param name="progress">Fuse progress: 0 = just lit, 1 = explodes.</param>
        public void Tick(float progress, float dt)
        {
            if (config == null) return;
            progress = Mathf.Clamp01(progress);

            float speed = Mathf.Clamp01(config.speedCurve.Evaluate(progress));
            float interval = Mathf.Max(0.02f, Mathf.Lerp(config.slowInterval, config.fastInterval, speed));

            if (flashPending)
            {
                flashPending = false;
                phase = 0f;
                StartFlash(progress);
            }
            else
            {
                phase += dt / interval;
                if (phase >= 1f)
                {
                    phase -= Mathf.Floor(phase);
                    StartFlash(progress);
                }
            }

            SetFlashAmount(FlashCurve(phase));
            punch = Mathf.MoveTowards(punch, 0f, dt * 6f);
        }

        void StartFlash(float progress)
        {
            punch = 1f;
            Flashed?.Invoke(progress);
        }

        static float FlashCurve(float p)
        {
            if (p < RiseEnd) return Mathf.SmoothStep(0f, 1f, p / RiseEnd);
            if (p < FadeEnd) return Mathf.SmoothStep(1f, 0f, (p - RiseEnd) / (FadeEnd - RiseEnd));
            return 0f;
        }

        void SetFlashAmount(float amount)
        {
            if (flash == null) return;
            var c = config != null ? config.flashColor : Color.red;
            c.a *= amount;
            flash.color = c;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;

            // Idle bob + squash, plus a little punch on each flash.
            float t = Time.time;
            float bob = Mathf.Sin(t * 4f) * 0.06f;
            float squash = Mathf.Sin(t * 8f) * 0.04f;
            float p = 1f + 0.18f * punch;
            art.localPosition = new Vector3(0f, bob, 0f);
            art.localScale = new Vector3(p * (1f + squash), p * (1f - squash), 1f);
        }
    }
}
