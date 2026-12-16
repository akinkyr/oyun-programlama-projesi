using UnityEngine;

namespace BombTag.Game
{
    /// <summary>
    /// Plays the bomb's fuse "bip" (pitch rises as the fuse runs out) and the final "BOOM".
    /// The sounds are plain <see cref="AudioClip"/>s: assign any clip in the Inspector, call
    /// <see cref="SetClips"/>, or put a BombConfig asset in Resources. Defaults come from <see cref="BombConfig"/>.
    /// </summary>
    public sealed class BombAudio : MonoBehaviour
    {
        [SerializeField] AudioClip bipClip;
        [SerializeField] AudioClip boomClip;
        [SerializeField, Range(0f, 1f)] float volume = 0.8f;
        [Tooltip("Bip pitch at the start of the fuse.")]
        [SerializeField] float minPitch = 1f;
        [Tooltip("Bip pitch right before the explosion.")]
        [SerializeField] float maxPitch = 2f;

        AudioSource bipSource;
        AudioSource boomSource;

        public AudioClip BipClip => bipClip;
        public AudioClip BoomClip => boomClip;

        void Awake()
        {
            var cfg = BombConfig.Load();
            if (bipClip == null) bipClip = cfg.bipClip;
            if (boomClip == null) boomClip = cfg.boomClip;
            volume = cfg.volume;
            minPitch = cfg.minPitch;
            maxPitch = cfg.maxPitch;

            bipSource = CreateSource();
            boomSource = CreateSource();
        }

        // Sources live on this GameObject (not children): ArenaView destroys its children on re-bind.
        AudioSource CreateSource()
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f; // 2D: the fuse is global information for the player
            return s;
        }

        /// <summary>Replace the sounds at runtime. Pass null to keep the current clip.</summary>
        public void SetClips(AudioClip bip, AudioClip boom)
        {
            if (bip != null) bipClip = bip;
            if (boom != null) boomClip = boom;
        }

        public void SetPitchRange(float min, float max)
        {
            minPitch = min;
            maxPitch = max;
        }

        /// <param name="progress">Fuse progress: 0 = just lit (minPitch), 1 = explodes (maxPitch).</param>
        public void PlayBip(float progress)
        {
            if (bipClip == null || bipSource == null) return;
            bipSource.pitch = Mathf.Lerp(minPitch, maxPitch, Mathf.Clamp01(progress));
            bipSource.PlayOneShot(bipClip, volume);
        }

        public void PlayBoom()
        {
            if (boomClip == null || boomSource == null) return;
            bipSource.Stop();
            boomSource.pitch = 1f;
            boomSource.PlayOneShot(boomClip, volume);
        }

        public void StopAll()
        {
            if (bipSource != null) bipSource.Stop();
            if (boomSource != null) boomSource.Stop();
        }
    }
}
