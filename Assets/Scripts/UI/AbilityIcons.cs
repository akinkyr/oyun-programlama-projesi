using System.Collections.Generic;
using UnityEngine;
using BombTag.Sim;

namespace BombTag.UI
{
    public enum AbilityIconStyle { Smooth = 0, Pixel = 1 }

    /// <summary>
    /// Ability icon lookup: <c>Resources/Abilities/&lt;Style&gt;/&lt;AbilityKind&gt;.png</c>
    /// (e.g. Smooth/Ghost.png, Pixel/Quake.png). To change an icon, replace its PNG.
    /// The style can be switched in game with F2; the choice is remembered.
    /// </summary>
    public static class AbilityIcons
    {
        const string Folder = "Abilities/";
        const string StylePrefKey = "BombTag.AbilityIconStyle";

        static readonly Dictionary<(AbilityIconStyle, AbilityKind), Sprite> cache =
            new Dictionary<(AbilityIconStyle, AbilityKind), Sprite>();
        static Sprite white;
        static AbilityIconStyle? style;

        public static AbilityIconStyle Style
        {
            get
            {
                if (style == null) style = (AbilityIconStyle)PlayerPrefs.GetInt(StylePrefKey, (int)AbilityIconStyle.Smooth);
                return style.Value;
            }
            set
            {
                style = value;
                PlayerPrefs.SetInt(StylePrefKey, (int)value);
            }
        }

        public static void ToggleStyle() =>
            Style = Style == AbilityIconStyle.Smooth ? AbilityIconStyle.Pixel : AbilityIconStyle.Smooth;

        public static Sprite Get(AbilityKind kind) => Get(kind, Style);

        public static Sprite Get(AbilityKind kind, AbilityIconStyle iconStyle)
        {
            var key = (iconStyle, kind);
            if (cache.TryGetValue(key, out var sprite)) return sprite;

            string path = Folder + iconStyle + "/" + kind;
            sprite = Resources.Load<Sprite>(path);
            if (sprite == null)
            {
                // Not imported as a Sprite (e.g. before the importer ran): build one from the texture.
                var tex = Resources.Load<Texture2D>(path);
                if (tex != null)
                {
                    if (iconStyle == AbilityIconStyle.Pixel) tex.filterMode = FilterMode.Point;
                    sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.height);
                }
                else
                {
                    Debug.LogWarning("[AbilityIcons] Resources/" + path + " not found.");
                }
            }
            cache[key] = sprite;
            return sprite;
        }

        /// <summary>A plain white sprite, needed for radial-filled Images.</summary>
        public static Sprite White
        {
            get
            {
                if (white == null)
                {
                    var tex = Texture2D.whiteTexture;
                    white = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                }
                return white;
            }
        }
    }
}
