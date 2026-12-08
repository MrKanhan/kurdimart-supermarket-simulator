using System;
using UnityEngine;

namespace KurdiMart.Core
{
    /// <summary>
    /// A store logo: badge shape, emblem and two palette colors. Packs into one int so it travels
    /// over the network and into save files and leaderboards cheaply.
    /// </summary>
    [Serializable]
    public struct StoreLogo : IEquatable<StoreLogo>
    {
        public const int EmblemCount = 12;
        public const int ShapeCount = 4;

        /// <summary>Badge and emblem colors players can choose from.</summary>
        public static readonly Color[] Palette =
        {
            Hex(0x1E8C4E), Hex(0xF2B705), Hex(0xE03131), Hex(0x1C6FB8), Hex(0xF08C2E), Hex(0x7048E8),
            Hex(0x12B886), Hex(0xE64980), Hex(0x1F2A44), Hex(0xFFFFFF), Hex(0x1B1B1B), Hex(0x8A6A4A)
        };

        /// <summary>Localization keys of the emblems, in drawing order.</summary>
        public static readonly string[] EmblemKeys =
        {
            "logo.cart", "logo.mountains", "logo.sun", "logo.leaf", "logo.star", "logo.wheat",
            "logo.bag", "logo.crown", "logo.drop", "logo.heart", "logo.bolt", "logo.pomegranate"
        };

        public int Emblem;
        public int Shape;
        public int Background;
        public int Foreground;

        public static StoreLogo Default => new StoreLogo { Emblem = 0, Shape = 0, Background = 0, Foreground = 9 };

        public static Color ColorAt(int index) => Palette[Mod(index, Palette.Length)];

        public int Pack() =>
            (Mod(Emblem, EmblemCount) & 0xFF) | ((Mod(Shape, ShapeCount) & 0xFF) << 8) |
            ((Mod(Background, Palette.Length) & 0xFF) << 16) | ((Mod(Foreground, Palette.Length) & 0xFF) << 24);

        public static StoreLogo Unpack(int packed) => new StoreLogo
        {
            Emblem = Mod(packed & 0xFF, EmblemCount),
            Shape = Mod((packed >> 8) & 0xFF, ShapeCount),
            Background = Mod((packed >> 16) & 0xFF, Palette.Length),
            Foreground = Mod((packed >> 24) & 0xFF, Palette.Length)
        };

        public bool Equals(StoreLogo other) => Pack() == other.Pack();
        public override bool Equals(object obj) => obj is StoreLogo other && Equals(other);
        public override int GetHashCode() => Pack();

        static int Mod(int value, int count) => ((value % count) + count) % count;

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
    }
}
