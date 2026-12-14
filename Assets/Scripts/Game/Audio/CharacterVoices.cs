using System.Collections.Generic;
using UnityEngine;

namespace BombTag.Game
{
    /// <summary>Voice line categories; each maps to a folder <c>Resources/Voices/&lt;CharacterId&gt;/&lt;Category&gt;/</c>.</summary>
    public enum VoiceCategory
    {
        LastSecond,   // 0.5 s left: said by a fighter who doesn't hold the bomb
        BombPass,     // the passer, with a chance rising from 50% to 100% over the round
        Choose,       // character select: READY
        Unchoose,     // character select: unready
        Death,        // the bomb holder when the timer hits 0
        Ability,      // signature ability (Ghast: Lurch, Whelm: Vortex) in the last 25 s
    }

    /// <summary>
    /// Loads character voice lines from <c>Resources/Voices</c>. Drop more WAVs into a category folder and
    /// they join the random pool; a new character only needs a folder named after its <c>CharacterDef.Id</c>.
    /// </summary>
    public static class CharacterVoices
    {
        static readonly Dictionary<string, AudioClip[]> cache = new Dictionary<string, AudioClip[]>();
        static readonly Dictionary<string, AudioClip> lastPicked = new Dictionary<string, AudioClip>();

        public static AudioClip[] Get(string characterId, VoiceCategory category)
        {
            string key = characterId + "/" + category;
            if (!cache.TryGetValue(key, out var clips))
            {
                clips = Resources.LoadAll<AudioClip>("Voices/" + key);
                cache[key] = clips;
            }
            return clips;
        }

        /// <summary>A random line from the category, avoiding the previous pick when there's a choice.</summary>
        public static AudioClip Pick(string characterId, VoiceCategory category)
        {
            var clips = Get(characterId, category);
            if (clips.Length == 0) return null;
            string key = characterId + "/" + category;
            lastPicked.TryGetValue(key, out var last);
            AudioClip clip;
            do clip = clips[Random.Range(0, clips.Length)];
            while (clips.Length > 1 && clip == last);
            lastPicked[key] = clip;
            return clip;
        }
    }

    /// <summary>
    /// Plays fighters' voice lines: one source per fighter, so a fighter only ever says one line at a time
    /// (a new line cuts their previous one).
    /// </summary>
    public sealed class VoicePlayer : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] float masterVolume = 1f;
        readonly List<AudioSource> sources = new List<AudioSource>();

        public bool Say(int fighter, string characterId, VoiceCategory category, float pan, float volume)
        {
            var clip = CharacterVoices.Pick(characterId, category);
            if (clip == null || fighter < 0) return false;
            // Sources live on this GameObject (not children): ArenaView destroys its children on re-bind.
            while (sources.Count <= fighter)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                sources.Add(src);
            }
            var s = sources[fighter];
            s.Stop();
            s.clip = clip;
            s.panStereo = pan;
            s.volume = volume * masterVolume;
            s.pitch = 1f;
            s.Play();
            return true;
        }

        public void StopAll()
        {
            foreach (var s in sources) s.Stop();
        }
    }
}
