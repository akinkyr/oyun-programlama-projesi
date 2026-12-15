using System.Collections.Generic;
using UnityEngine;

namespace BombTag.Game
{
    /// <summary>
    /// Round music: a random track starts with every round and fades out when the round ends.
    /// Within a match no track repeats until all of them have been played (a shuffle bag);
    /// after that any track may come again, but never the one that just played. No menu music.
    /// Tracks: assign them in the Inspector, or drop audio files into <c>Resources/Music/</c>.
    /// </summary>
    public sealed class RoundMusic : MonoBehaviour
    {
        [SerializeField] AudioClip[] tracks;
        [SerializeField, Range(0f, 1f)] float volume = 0.50f;
        [Tooltip("Fade-out when the round ends, so the BOOM hits cleanly.")]
        [SerializeField] float fadeOutTime = 0.4f;

        MatchManager match;
        AudioSource source;
        readonly List<AudioClip> bag = new List<AudioClip>();
        AudioClip lastPlayed;
        float fadeSpeed;   // > 0 while fading out

        /// <summary>The track of the current (or last) round, for debugging.</summary>
        public AudioClip Current => source != null ? source.clip : null;
        public bool IsPlaying => source != null && source.isPlaying;

        public void Initialise(MatchManager manager)
        {
            match = manager;
            if (tracks == null || tracks.Length == 0) tracks = Resources.LoadAll<AudioClip>("Music");

            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.loop = true;   // tracks are longer than a round; this is just a safety net

            match.StateChanged += OnStateChanged;
        }

        void OnDestroy()
        {
            if (match != null) match.StateChanged -= OnStateChanged;
        }

        void OnStateChanged(MatchState state)
        {
            if (state == MatchState.Playing)
            {
                if (match.CurrentRound <= 1) bag.Clear();   // new match (or replay): every track is fresh again
                PlayNext();
            }
            else if (state == MatchState.RoundEnd || state == MatchState.MatchEnd || state == MatchState.Menu)
            {
                FadeOut();
            }
            else
            {
                source.Stop();   // training etc. stay silent
                fadeSpeed = 0f;
            }
        }

        void PlayNext()
        {
            if (tracks == null || tracks.Length == 0) return;
            if (bag.Count == 0) RefillBag();

            var clip = bag[bag.Count - 1];
            bag.RemoveAt(bag.Count - 1);
            lastPlayed = clip;

            fadeSpeed = 0f;
            source.Stop();
            source.clip = clip;
            source.volume = volume;
            source.time = 0f;
            source.Play();
        }

        void RefillBag()
        {
            bag.Clear();
            bag.AddRange(tracks);
            for (int i = bag.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (bag[i], bag[j]) = (bag[j], bag[i]);
            }
            // Picks come off the end: never start the new bag with the track that just played.
            if (bag.Count > 1 && bag[bag.Count - 1] == lastPlayed)
                (bag[0], bag[bag.Count - 1]) = (bag[bag.Count - 1], bag[0]);
        }

        void FadeOut()
        {
            if (!source.isPlaying) return;
            fadeSpeed = fadeOutTime > 0f ? source.volume / fadeOutTime : float.PositiveInfinity;
        }

        void Update()
        {
            if (fadeSpeed <= 0f) return;
            if (match != null && match.IsPaused) return;
            // Unscaled: time scale changes around the round end.
            source.volume = Mathf.MoveTowards(source.volume, 0f, fadeSpeed * Time.unscaledDeltaTime);
            if (source.volume <= 0f)
            {
                source.Stop();
                fadeSpeed = 0f;
            }
        }
    }
}
