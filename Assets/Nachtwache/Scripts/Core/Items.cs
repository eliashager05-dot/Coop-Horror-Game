using System.Collections.Generic;

namespace Nachtwache.Core
{
    public enum ItemKind : byte { Key, Fuse, Fragment, Battery, Salt }

    public sealed class ItemInfo
    {
        public string Type;
        public ItemKind Kind;
        public string Name;
        public string Color;
        public bool Usable;
    }

    /// <summary>
    /// Item catalogue. Adding an item = add an entry here (+ handling in
    /// GameSession if it is usable).
    /// </summary>
    public static class Items
    {
        public const string KeyLibrary = "key_library";
        public const string KeyCellar = "key_cellar";
        public const string KeyAttic = "key_attic";
        public const string Fuse = "fuse";
        public const string FragmentA = "fragment_a";
        public const string FragmentB = "fragment_b";
        public const string FragmentC = "fragment_c";
        public const string Battery = "battery";
        public const string Salt = "salt";

        public static readonly string[] Fragments = { FragmentA, FragmentB, FragmentC };

        public static readonly Dictionary<string, ItemInfo> All = new Dictionary<string, ItemInfo>
        {
            [KeyLibrary] = new ItemInfo { Type = KeyLibrary, Kind = ItemKind.Key, Name = "Bibliotheksschlüssel", Color = "#c9a44a" },
            [KeyCellar] = new ItemInfo { Type = KeyCellar, Kind = ItemKind.Key, Name = "Kellerschlüssel", Color = "#8f8f86" },
            [KeyAttic] = new ItemInfo { Type = KeyAttic, Kind = ItemKind.Key, Name = "Dachbodenschlüssel", Color = "#a0643c" },
            [Fuse] = new ItemInfo { Type = Fuse, Kind = ItemKind.Fuse, Name = "Alte Sicherung", Color = "#c8c8c8" },
            [FragmentA] = new ItemInfo { Type = FragmentA, Kind = ItemKind.Fragment, Name = "Siegelfragment (Mond)", Color = "#9fd0ff" },
            [FragmentB] = new ItemInfo { Type = FragmentB, Kind = ItemKind.Fragment, Name = "Siegelfragment (Dorn)", Color = "#ff9f9f" },
            [FragmentC] = new ItemInfo { Type = FragmentC, Kind = ItemKind.Fragment, Name = "Siegelfragment (Asche)", Color = "#d7ff9f" },
            [Battery] = new ItemInfo { Type = Battery, Kind = ItemKind.Battery, Name = "Batterie", Color = "#e3d25b", Usable = true },
            [Salt] = new ItemInfo { Type = Salt, Kind = ItemKind.Salt, Name = "Geweihtes Salz", Color = "#f2f2f2", Usable = true },
        };

        public static string Name(string type) => type != null && All.TryGetValue(type, out var i) ? i.Name : type;
        public static ItemInfo Get(string type) => type != null && All.TryGetValue(type, out var i) ? i : null;
        public static bool IsFragment(string type) => System.Array.IndexOf(Fragments, type) >= 0;
    }

    /// <summary>Occult symbols for the library combination lock.</summary>
    public static class Symbols
    {
        public static readonly string[] All = { "mond", "auge", "sonne", "spirale", "dreieck", "schlange" };

        public static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            ["mond"] = "Mond", ["auge"] = "Auge", ["sonne"] = "Sonne",
            ["spirale"] = "Spirale", ["dreieck"] = "Dreieck", ["schlange"] = "Schlange",
        };

        public static readonly Dictionary<string, string> Articles = new Dictionary<string, string>
        {
            ["mond"] = "der", ["auge"] = "das", ["sonne"] = "die",
            ["spirale"] = "die", ["dreieck"] = "das", ["schlange"] = "die",
        };

        public static readonly string[] Ordinals = { "erste", "zweite", "dritte" };
    }
}
