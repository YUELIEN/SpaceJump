using UnityEngine;

namespace SpaceJump.Data
{
    /// <summary>What can be earned: suit colours and accessories (by total stars) and alien friends.</summary>
    public static class Rewards
    {
        public struct Item
        {
            public string Id;
            public string Name;
            /// <summary>Total stars needed to unlock it.</summary>
            public int Stars;
            /// <summary>For colours: the trim material's name.</summary>
            public string Material;
            public Color Color;
        }

        public struct Alien
        {
            public string Id;
            public string Name;
            public Color Color;
            public int Eyes;
        }

        public static readonly Item[] Colors =
        {
            new Item { Id = "color_a", Name = "銅橘", Stars = 0, Material = "TrimCopper", Color = Palette.TrimCopper },
            new Item { Id = "color_b", Name = "青綠", Stars = 0, Material = "TrimTeal", Color = Palette.TrimTeal },
            new Item { Id = "color_c", Name = "靛藍", Stars = 3, Material = "TrimIndigo", Color = Palette.TrimIndigo },
            new Item { Id = "color_d", Name = "酒紅", Stars = 10, Material = "TrimWine", Color = Palette.TrimWine },
        };

        public static readonly Item[] Accessories =
        {
            new Item { Id = "", Name = "不戴", Stars = 0 },
            new Item { Id = "antenna", Name = "天線", Stars = 6 },
            new Item { Id = "cape", Name = "披風", Stars = 15 },
            new Item { Id = "star_pack", Name = "星星背包", Stars = 21 },
        };

        public static readonly Alien[] Aliens =
        {
            new Alien { Id = "alien_01", Name = "橘寶", Color = Palette.Copper, Eyes = 2 },
            new Alien { Id = "alien_02", Name = "綠豆", Color = Palette.TrimTeal, Eyes = 1 },
            new Alien { Id = "alien_03", Name = "小藍", Color = Palette.TrimIndigo, Eyes = 2 },
            new Alien { Id = "alien_04", Name = "莓果", Color = Palette.TrimWine, Eyes = 3 },
            new Alien { Id = "alien_05", Name = "銀銀", Color = Palette.Chrome, Eyes = 1 },
            new Alien { Id = "alien_06", Name = "阿灰", Color = Palette.StoneDark, Eyes = 3 },
        };

        public static bool IsUnlocked(Item item, SaveData save)
        {
            return save.collection.total_stars_earned >= item.Stars;
        }

        public static Item Color(string id)
        {
            foreach (Item c in Colors)
                if (c.Id == id) return c;
            return Colors[0];
        }

        public static bool TryGetAlien(string id, out Alien alien)
        {
            foreach (Alien a in Aliens)
            {
                if (a.Id != id) continue;
                alien = a;
                return true;
            }
            alien = default;
            return false;
        }
    }
}
