using UnityEngine;

namespace SpaceJump
{
    /// <summary>
    /// The art bible's palette. Every colour in the game comes from here.
    ///
    /// Style: an isometric hand-drawn concept sheet - a half-realistic mechanical model sitting on
    /// drawing paper, with pencil outlines and hatching.
    /// Mood: one soft warm key light from above, like a desk lamp over a drawing board;
    /// shadows are warm gray on the paper, never black.
    /// </summary>
    public static class Palette
    {
        /// <summary>The drawing paper: background and ground.</summary>
        public static readonly Color Paper = Hex("F5F3EE");
        /// <summary>Stone: platform, pillars, bases.</summary>
        public static readonly Color Stone = Hex("9A9CA0");
        public static readonly Color StoneDark = Hex("63666B");
        /// <summary>Copper: tracks, gears, energy, and everything the player has to react to.</summary>
        public static readonly Color Copper = Hex("C9743A");
        public static readonly Color CopperDark = Hex("8A4B22");
        /// <summary>Mirror silver: the helmet and the black hole monster.</summary>
        public static readonly Color Chrome = Hex("D3D7DD");
        /// <summary>The astronaut's suit.</summary>
        public static readonly Color Suit = Hex("E9E7E1");
        /// <summary>Pencil line and the darkest value. Used instead of black.</summary>
        public static readonly Color Pencil = Hex("3A3D42");
        /// <summary>Accent: white light for energy, the rope, gates and success.</summary>
        public static readonly Color Glow = Hex("FFFFFF");

        // Suit trims the player can pick. Low saturation so they sit inside the palette.
        public static readonly Color TrimCopper = Hex("C9743A");
        public static readonly Color TrimTeal = Hex("3F8F8A");
        public static readonly Color TrimIndigo = Hex("4A5A9A");
        public static readonly Color TrimWine = Hex("8E3B4A");

        // Space: the planets and rocks the ship flies past. Earth is a pale wash of the two cool trim
        // colours, light enough that the pencil hatching leaves it alone.
        public static readonly Color MeteorRock = Hex("8A5A3A");
        public static readonly Color MoonRock = Hex("C6C6C3");
        public static readonly Color MoonDark = Hex("ABADB0");
        public static readonly Color EarthOcean = Hex("8494C8");
        public static readonly Color EarthLand = Hex("86C2B0");

        // The sky the trip passes through, washed over the paper: day, high air, then deep space in
        // three colours, and the Moon's silver at the end.
        public static readonly Color SkyDay = Hex("BFE3F7");
        public static readonly Color SkyHigh = Hex("6F9BE0");
        public static readonly Color SpaceDeep = Hex("252B66");
        public static readonly Color SpaceViolet = Hex("4A2572");
        public static readonly Color SpaceTeal = Hex("15425F");
        public static readonly Color MoonSky = Hex("E3E6EC");
        public static readonly Color StarGold = Hex("FFE38A");
        public static readonly Color StarBlue = Hex("9FD4FF");
        public static readonly Color StarPink = Hex("FFB0D0");
        public static readonly Color WashPink = Hex("E0559A");
        public static readonly Color WashTeal = Hex("2FB5B0");
        public static readonly Color WashBlue = Hex("4B7BE8");
        public static readonly Color WashGold = Hex("F0A040");

        // Bright friends: the planets passed on the way and the aliens who join the escort.
        public static readonly Color Mint = Hex("8FE0C4");
        public static readonly Color MintDark = Hex("4FA98C");
        public static readonly Color Rose = Hex("F6A3B6");
        public static readonly Color RoseDark = Hex("C0607A");
        public static readonly Color Lemon = Hex("F7DC7A");
        public static readonly Color LemonDark = Hex("D0A040");
        public static readonly Color Lilac = Hex("C9B2F2");
        public static readonly Color LilacDark = Hex("7E62C0");

        // Light story.
        public static readonly Color KeyLight = Hex("FFF2DC");
        public static readonly Color AmbientSky = Hex("DCE3EA");
        public static readonly Color AmbientEquator = Hex("B9B7B2");
        public static readonly Color AmbientGround = Hex("6B6258");

        public static Color WithAlpha(Color c, float a)
        {
            c.a = a;
            return c;
        }

        static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color c);
            return c;
        }
    }
}
