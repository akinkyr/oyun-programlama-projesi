using UnityEngine;

namespace BombTag.Game
{
    /// <summary>
    /// All tunable / swappable bomb settings: sprites, sounds, flash timing and bip pitch.
    /// Create one via Assets ▸ Create ▸ BombTag ▸ Bomb Config and save it as
    /// <c>Assets/Resources/BombConfig.asset</c> to override the defaults. Without that asset the
    /// defaults below are used with the files in <c>Resources/Bomb/</c>.
    /// </summary>
    [CreateAssetMenu(menuName = "BombTag/Bomb Config", fileName = "BombConfig")]
    public sealed class BombConfig : ScriptableObject
    {
        const string ConfigResource = "BombConfig";
        const string DefaultFolder = "Bomb/";

        [Header("Visuals")]
        public Sprite bombSprite;
        [Tooltip("White silhouette of the bomb body, drawn on top and tinted with Flash Color.")]
        public Sprite flashSprite;
        public Color flashColor = new Color(1f, 0.12f, 0.08f, 1f);
        [Tooltip("Height of the bomb sprite in world units.")]
        public float worldSize = 0.9f;

        [Header("Sounds")]
        public AudioClip bipClip;
        public AudioClip boomClip;
        [Range(0f, 1f)] public float volume = 0.8f;
        [Tooltip("Bip pitch at the start of the fuse.")]
        public float minPitch = 1f;
        [Tooltip("Bip pitch right before the explosion.")]
        public float maxPitch = 2f;

        [Header("Flash timing")]
        [Tooltip("Seconds between red flashes at the start of the fuse.")]
        public float slowInterval = 1.0f;
        [Tooltip("Seconds between red flashes right before the explosion.")]
        public float fastInterval = 0.12f;
        [Tooltip("Maps fuse progress (0 = just started, 1 = explode) to speed-up amount (0 = slow, 1 = fast).")]
        public AnimationCurve speedCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0.3f),
            new Keyframe(0.7f, 0.35f, 1f, 1f),
            new Keyframe(1f, 1f, 3.5f, 0f));

        static BombConfig cached;

        public static BombConfig Load()
        {
            if (cached != null) return cached;

            cached = Resources.Load<BombConfig>(ConfigResource);
            if (cached == null)
            {
                cached = CreateInstance<BombConfig>();
                cached.name = "DefaultBombConfig";
            }

            if (cached.bombSprite == null) cached.bombSprite = LoadSprite(DefaultFolder + "bomb");
            if (cached.flashSprite == null) cached.flashSprite = LoadSprite(DefaultFolder + "bomb_flash");
            if (cached.bipClip == null) cached.bipClip = Resources.Load<AudioClip>(DefaultFolder + "bomb_bip");
            if (cached.boomClip == null) cached.boomClip = Resources.Load<AudioClip>(DefaultFolder + "bomb_boom");
            return cached;
        }

        /// <summary>Loads a sprite; falls back to building one from the texture if it wasn't imported as a Sprite.</summary>
        static Sprite LoadSprite(string path)
        {
            var sprite = Resources.Load<Sprite>(path);
            if (sprite != null) return sprite;

            var tex = Resources.Load<Texture2D>(path);
            if (tex == null)
            {
                Debug.LogWarning("[BombConfig] Resources/" + path + " not found.");
                return null;
            }
            tex.filterMode = FilterMode.Point;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.height);
        }
    }
}
