using UnityEngine;

namespace BombTag.UI
{
    /// <summary>
    /// Menu sound effects. The clips are serialized so they can be swapped in the Inspector (or via
    /// <see cref="SetClips"/>); empty slots fall back to the generated ones in Resources/MenuSounds/.
    /// </summary>
    public sealed class MenuAudio : MonoBehaviour
    {
        [SerializeField] AudioClip confirm;
        [SerializeField] AudioClip cancel;
        [SerializeField] AudioClip swoosh;
        [SerializeField] AudioClip tick;
        [SerializeField] AudioClip fight;
        [SerializeField] AudioClip click;
        [Range(0f, 1f)] [SerializeField] float volume = 0.8f;

        AudioSource source;

        void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.ignoreListenerPause = true;
            confirm = confirm != null ? confirm : Load("ui_confirm");
            cancel = cancel != null ? cancel : Load("ui_cancel");
            swoosh = swoosh != null ? swoosh : Load("ui_swoosh");
            tick = tick != null ? tick : Load("ui_tick");
            fight = fight != null ? fight : Load("ui_fight");
            click = click != null ? click : Load("ui_click");
        }

        static AudioClip Load(string name) => Resources.Load<AudioClip>("MenuSounds/" + name);

        public void SetClips(AudioClip confirmClip, AudioClip cancelClip, AudioClip swooshClip = null,
            AudioClip tickClip = null, AudioClip fightClip = null, AudioClip clickClip = null)
        {
            if (confirmClip != null) confirm = confirmClip;
            if (cancelClip != null) cancel = cancelClip;
            if (swooshClip != null) swoosh = swooshClip;
            if (tickClip != null) tick = tickClip;
            if (fightClip != null) fight = fightClip;
            if (clickClip != null) click = clickClip;
        }

        public void PlayConfirm(float pan = 0f) => Play(confirm, pan);
        public void PlayCancel(float pan = 0f) => Play(cancel, pan);
        public void PlaySwoosh(float pan = 0f) => Play(swoosh, pan, 0.8f);
        public void PlayTick(float pitch = 1f) => Play(tick, 0f, 1f, pitch);
        public void PlayFight() => Play(fight, 0f, 1f);
        public void PlayClick() => Play(click, 0f, 0.7f);

        readonly AudioSource[] voiceSources = new AudioSource[2];

        /// <summary>A character's voice line, layered over the UI sounds. Each side (pan &lt; 0 = player,
        /// otherwise enemy) has its own source: a new line cuts that side's previous one, never the other side's.</summary>
        public void PlayVoice(AudioClip clip, float pan = 0f)
        {
            if (clip == null) return;
            int side = pan < 0f ? 0 : 1;
            var src = voiceSources[side];
            if (src == null)
            {
                src = voiceSources[side] = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
            }
            src.Stop();
            src.clip = clip;
            src.panStereo = pan;
            src.volume = volume;
            src.Play();
        }

        void Play(AudioClip clip, float pan, float scale = 1f, float pitch = 1f)
        {
            if (clip == null || source == null) return;
            source.panStereo = pan;
            source.pitch = pitch;
            source.PlayOneShot(clip, volume * scale);
        }
    }
}
