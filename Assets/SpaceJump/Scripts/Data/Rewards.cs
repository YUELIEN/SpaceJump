using UnityEngine;

namespace SpaceJump.Data
{
    /// <summary>
    /// What can be earned: suit colours and accessories (by total stars), and for the picture book
    /// the alien friends and the monsters, which belong to the place they are met at.
    /// </summary>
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

        /// <summary>What marks out the friends of one place: what they wear on their heads.</summary>
        public enum Look { Stalk, Horns, Ring, Star }

        public struct Alien
        {
            public string Id;
            public string Name;
            public Color Color;
            public int Eyes;
            /// <summary>The level it is met in.</summary>
            public string Level;
            public Look Look;
        }

        public struct Monster
        {
            public string Id;
            public string Name;
            /// <summary>The level it is met in.</summary>
            public string Level;
            public Color Color;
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

        // Two friends at each place, in the order they turn up there.
        public static readonly Alien[] Aliens =
        {
            new Alien { Id = "alien_01", Name = "橘寶", Color = Palette.Copper, Eyes = 2, Level = "moon", Look = Look.Stalk },
            new Alien { Id = "alien_02", Name = "綠豆", Color = Palette.TrimTeal, Eyes = 1, Level = "moon", Look = Look.Stalk },
            new Alien { Id = "alien_03", Name = "小藍", Color = Palette.TrimIndigo, Eyes = 2, Level = "mars", Look = Look.Horns },
            new Alien { Id = "alien_04", Name = "莓果", Color = Palette.TrimWine, Eyes = 3, Level = "mars", Look = Look.Horns },
            new Alien { Id = "alien_05", Name = "銀銀", Color = Palette.Chrome, Eyes = 1, Level = "saturn", Look = Look.Ring },
            new Alien { Id = "alien_06", Name = "阿灰", Color = Palette.StoneDark, Eyes = 3, Level = "saturn", Look = Look.Ring },
            new Alien { Id = "alien_07", Name = "小星", Color = Palette.LemonDark, Eyes = 2, Level = "blackhole", Look = Look.Star },
            new Alien { Id = "alien_08", Name = "紫晶", Color = Palette.LilacDark, Eyes = 1, Level = "blackhole", Look = Look.Star },
        };

        // The monster at the end of each place; the black hole has one halfway too, and its king last.
        public static readonly Monster[] Monsters =
        {
            new Monster { Id = "monster_moon", Name = "月球怪", Level = "moon", Color = Palette.Lemon },
            new Monster { Id = "monster_mars", Name = "沙塵怪", Level = "mars", Color = Palette.Rust },
            new Monster { Id = "monster_saturn", Name = "冰環怪", Level = "saturn", Color = Palette.Mint },
            new Monster { Id = "monster_blackhole", Name = "黑洞怪", Level = "blackhole", Color = Palette.Chrome },
            new Monster { Id = "monster_king", Name = "黑洞怪王", Level = "blackhole", Color = Palette.Chrome },
        };

        /// <summary>The friend that turns up in a level: its aliens in turn, by how many came before.</summary>
        public static Alien AlienOf(string level, int ordinal)
        {
            var mine = new System.Collections.Generic.List<Alien>();
            foreach (Alien a in Aliens) if (a.Level == level) mine.Add(a);
            return mine.Count == 0 ? Aliens[0] : mine[ordinal % mine.Count];
        }

        /// <summary>The monster that turns up in a level: the last of its monsters once they have all come.</summary>
        public static Monster MonsterOf(string level, int ordinal)
        {
            var mine = new System.Collections.Generic.List<Monster>();
            foreach (Monster m in Monsters) if (m.Level == level) mine.Add(m);
            return mine.Count == 0 ? Monsters[0] : mine[Mathf.Min(ordinal, mine.Count - 1)];
        }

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
